using System.Globalization;
using LoveB2B.Domain.Ordering;
using LoveB2B.Domain.Pricing;
using LoveB2B.Infrastructure.Data;
using LoveB2B.Infrastructure.Pricing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace LoveB2B.Infrastructure.Ordering;

public sealed record CartLine(Guid ProductId, string Sku, string Name, string Unit, int Quantity, ResolvedPrice Price)
{
    public decimal LineNet => decimal.Round(Price.Price * Quantity, 2, MidpointRounding.AwayFromZero);
}

public sealed record CartView(IReadOnlyList<CartLine> Lines, decimal Net, decimal Vat, decimal Gross)
{
    public bool IsEmpty => Lines.Count == 0;
    public int ItemCount => Lines.Sum(l => l.Quantity);
}

/// <summary>A parsed line from the quick-order pad, with its resolved price or the reason it was rejected.</summary>
public sealed record QuickOrderLine(int LineNumber, string Text, string? Sku, string? Name, int Quantity, ResolvedPrice? Price, string? Error)
{
    public decimal? LineNet => Price is null ? null : decimal.Round(Price.Price * Quantity, 2, MidpointRounding.AwayFromZero);
}

public class CartService(LoveB2BDbContext db, PricingService pricing, IOptions<StoreSettings> settings)
{
    public const int MaxQuantity = 100_000;

    public async Task<CartView> GetAsync(BuyerContext buyer, Guid userId, CancellationToken ct = default)
    {
        var items = await (from c in db.CartItems
                           join p in db.Products on c.ProductId equals p.Id
                           where c.BuyerUserId == userId
                           orderby p.Name
                           select new { p.Id, p.Sku, p.Name, p.Unit, p.BasePrice, c.Quantity }).ToListAsync(ct);

        var prices = await pricing.ResolveAsync(buyer, items.Select(i => new PriceRequest(i.Id, i.BasePrice, i.Quantity)).ToList(), ct);
        var lines = items.Select(i => new CartLine(i.Id, i.Sku, i.Name, i.Unit, i.Quantity, prices[i.Id])).ToList();
        return Totals(lines);
    }

    public CartView Totals(IReadOnlyList<CartLine> lines)
    {
        var net = lines.Sum(l => l.LineNet);
        var vat = decimal.Round(net * settings.Value.VatRate, 2, MidpointRounding.AwayFromZero);
        return new CartView(lines, net, vat, net + vat);
    }

    /// <summary>Adds to the quantity already in the cart.</summary>
    public async Task AddAsync(Guid userId, Guid productId, int quantity, CancellationToken ct = default)
    {
        if (quantity < 1) return;
        var item = await db.CartItems.SingleOrDefaultAsync(c => c.BuyerUserId == userId && c.ProductId == productId, ct);
        if (item is null)
            db.CartItems.Add(new CartItem { BuyerUserId = userId, ProductId = productId, Quantity = Math.Min(quantity, MaxQuantity) });
        else
            item.Quantity = Math.Min(item.Quantity + quantity, MaxQuantity);
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Sets a line's quantity; zero removes it.</summary>
    public async Task SetQuantityAsync(Guid userId, Guid productId, int quantity, CancellationToken ct = default)
    {
        var item = await db.CartItems.SingleOrDefaultAsync(c => c.BuyerUserId == userId && c.ProductId == productId, ct);
        if (item is null) return;
        if (quantity < 1) db.CartItems.Remove(item);
        else item.Quantity = Math.Min(quantity, MaxQuantity);
        await db.SaveChangesAsync(ct);
    }

    public Task ClearAsync(Guid userId, CancellationToken ct = default) =>
        db.CartItems.Where(c => c.BuyerUserId == userId).ExecuteDeleteAsync(ct);

    /// <summary>
    /// Parses quick-order text: one line per product, "SKU quantity" separated by a comma, tab
    /// (pasted from a spreadsheet) or spaces. Quantity defaults to 1.
    /// </summary>
    public async Task<IReadOnlyList<QuickOrderLine>> ParseQuickOrderAsync(BuyerContext buyer, string text, CancellationToken ct = default)
    {
        var parsed = new List<(int Line, string Text, string Sku, int? Qty, string? Error)>();
        var lines = (text ?? "").Replace("\r", "").Split('\n');
        for (var i = 0; i < lines.Length && parsed.Count < 500; i++)
        {
            var raw = lines[i].Trim();
            if (raw == "") continue;
            var parts = raw.Split([',', '\t', ';', ' '], StringSplitOptions.RemoveEmptyEntries);
            var sku = parts[0];
            if (parts.Length == 1) { parsed.Add((i + 1, raw, sku, 1, null)); continue; }
            var qtyText = parts[^1];
            parsed.Add(int.TryParse(qtyText, NumberStyles.None, CultureInfo.InvariantCulture, out var q) && q is >= 1 and <= MaxQuantity
                ? (i + 1, raw, sku, q, null)
                : (i + 1, raw, sku, null, $"'{qtyText}' is not a quantity."));
        }

        var skus = parsed.Select(p => p.Sku.ToUpperInvariant()).Distinct().ToList();
        var products = await db.Products.AsNoTracking()
            .Where(p => p.IsActive && skus.Contains(p.Sku.ToUpper()))
            .ToDictionaryAsync(p => p.Sku, StringComparer.OrdinalIgnoreCase, ct);

        var priceable = parsed.Where(p => p.Error is null && products.ContainsKey(p.Sku))
            .GroupBy(p => products[p.Sku].Id)
            .Select(g => new PriceRequest(g.Key, products[g.First().Sku].BasePrice, g.Sum(p => p.Qty!.Value)))
            .ToList();
        var prices = buyer.CanSeePrices ? await pricing.ResolveAsync(buyer, priceable, ct) : [];

        return parsed.Select(p =>
        {
            if (!products.TryGetValue(p.Sku, out var product))
                return new QuickOrderLine(p.Line, p.Text, p.Sku, null, 0, null, $"No product with SKU '{p.Sku}'.");
            if (p.Error is not null)
                return new QuickOrderLine(p.Line, p.Text, product.Sku, product.Name, 0, null, p.Error);
            return new QuickOrderLine(p.Line, p.Text, product.Sku, product.Name, p.Qty!.Value,
                prices.GetValueOrDefault(product.Id), null);
        }).ToList();
    }

    /// <summary>Adds every valid quick-order line to the cart; returns the lines that were rejected.</summary>
    public async Task<IReadOnlyList<QuickOrderLine>> AddQuickOrderAsync(BuyerContext buyer, Guid userId, string text, CancellationToken ct = default)
    {
        var lines = await ParseQuickOrderAsync(buyer, text, ct);
        var skus = lines.Where(l => l.Error is null).Select(l => l.Sku!).ToList();
        var ids = await db.Products.Where(p => skus.Contains(p.Sku)).ToDictionaryAsync(p => p.Sku, p => p.Id, StringComparer.OrdinalIgnoreCase, ct);
        foreach (var line in lines.Where(l => l.Error is null))
            await AddAsync(userId, ids[line.Sku!], line.Quantity, ct);
        return lines.Where(l => l.Error is not null).ToList();
    }
}
