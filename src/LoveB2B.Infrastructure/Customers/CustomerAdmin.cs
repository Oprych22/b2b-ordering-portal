using LoveB2B.Domain.Customers;
using LoveB2B.Domain.Pricing;
using LoveB2B.Infrastructure.Audit;
using LoveB2B.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace LoveB2B.Infrastructure.Customers;

/// <summary>One client price row as staff see it, with the product and what the customer would pay without it.</summary>
public sealed record ClientPriceRow(
    Guid Id, Guid ProductId, string Sku, string Name, int MinQuantity, decimal Price,
    DateOnly? ValidFrom, DateOnly? ValidTo, PriceSource Source, decimal Fallback);

public sealed record ClientPriceInput(string Sku, int MinQuantity, decimal Price, DateOnly? ValidFrom, DateOnly? ValidTo);

/// <summary>
/// Staff editing of one customer's terms and client-private prices. Every change is written
/// to the audit log in the same save, under the staff member's email.
/// </summary>
public class CustomerAdmin(LoveB2BDbContext db, AuditLog audit)
{
    public Task<BuyerCompany?> GetAsync(Guid companyId, CancellationToken ct = default) =>
        db.BuyerCompanies.AsNoTracking().Include(c => c.PriceList).Include(c => c.Users.OrderBy(u => u.Email))
            .SingleOrDefaultAsync(c => c.Id == companyId, ct);

    /// <summary>
    /// The customer's client prices, each with the price they would pay at that quantity without it
    /// (their price list, or the base price), so staff can see the size of the deal.
    /// </summary>
    public async Task<List<ClientPriceRow>> PricesAsync(Guid companyId, string? search = null, CancellationToken ct = default)
    {
        var company = await db.BuyerCompanies.AsNoTracking().SingleAsync(c => c.Id == companyId, ct);
        var query = from cp in db.ClientPrices.AsNoTracking()
                    join p in db.Products.AsNoTracking() on cp.ProductId equals p.Id
                    where cp.CompanyId == companyId
                    select new { cp, p.Sku, p.Name, p.BasePrice };
        if (!string.IsNullOrWhiteSpace(search))
        {
            var pattern = $"%{search.Trim()}%";
            query = query.Where(x => EF.Functions.ILike(x.Sku, pattern) || EF.Functions.ILike(x.Name, pattern));
        }
        var rows = await query.OrderBy(x => x.Sku).ThenBy(x => x.cp.MinQuantity).ToListAsync(ct);

        var ids = rows.Select(r => r.cp.ProductId).Distinct().ToList();
        var list = company.PriceListId is { } listId
            ? await db.PriceListEntries.AsNoTracking().Where(e => e.PriceListId == listId && ids.Contains(e.ProductId)).ToListAsync(ct)
            : [];

        return rows.Select(r => new ClientPriceRow(
            r.cp.Id, r.cp.ProductId, r.Sku, r.Name, r.cp.MinQuantity, r.cp.Price, r.cp.ValidFrom, r.cp.ValidTo, r.cp.Source,
            PriceResolver.Resolve(r.BasePrice, [], list.Where(e => e.ProductId == r.cp.ProductId), r.cp.MinQuantity, DateOnly.MinValue).Price))
            .ToList();
    }

    /// <summary>Adds a client price, or changes the price of the row with the same product, quantity and dates.</summary>
    public async Task<string?> SetPriceAsync(Guid companyId, ClientPriceInput input, string actor, CancellationToken ct = default)
    {
        if (Validate(input) is { } problem) return problem;
        var sku = input.Sku.Trim();
        var product = await db.Products.Where(p => p.Sku.ToUpper() == sku.ToUpper())
            .OrderBy(p => p.Sku == sku ? 0 : 1).FirstOrDefaultAsync(ct); // an exact match wins if two codes differ only by case
        if (product is null) return $"There is no product with the code {sku}.";

        var existing = await db.ClientPrices.SingleOrDefaultAsync(c => c.CompanyId == companyId && c.ProductId == product.Id
            && c.MinQuantity == input.MinQuantity && c.ValidFrom == input.ValidFrom && c.ValidTo == input.ValidTo, ct);
        if (existing is null)
        {
            db.ClientPrices.Add(new ClientPrice
            {
                CompanyId = companyId, ProductId = product.Id, MinQuantity = input.MinQuantity, Price = input.Price,
                ValidFrom = input.ValidFrom, ValidTo = input.ValidTo, Source = PriceSource.Manual,
            });
            audit.Add(actor, "Added client price", companyId, $"{product.Sku} {Describe(input.MinQuantity, input.ValidFrom, input.ValidTo)}: {input.Price:C2}");
        }
        else if (existing.Price != input.Price)
        {
            audit.Add(actor, "Changed client price", companyId, $"{product.Sku} {Describe(existing.MinQuantity, existing.ValidFrom, existing.ValidTo)}: {existing.Price:C2} → {input.Price:C2}");
            existing.Price = input.Price;
            existing.Source = PriceSource.Manual;
        }
        await db.SaveChangesAsync(ct);
        return null;
    }

    /// <summary>Changes an existing row's price, quantity or dates.</summary>
    public async Task<string?> UpdatePriceAsync(Guid companyId, Guid priceId, ClientPriceInput input, string actor, CancellationToken ct = default)
    {
        if (Validate(input) is { } problem) return problem;
        var row = await db.ClientPrices.SingleOrDefaultAsync(c => c.Id == priceId && c.CompanyId == companyId, ct);
        if (row is null) return "That price has already been removed.";
        var sku = await db.Products.Where(p => p.Id == row.ProductId).Select(p => p.Sku).SingleAsync(ct);

        var before = $"{Describe(row.MinQuantity, row.ValidFrom, row.ValidTo)}: {row.Price:C2}";
        var after = $"{Describe(input.MinQuantity, input.ValidFrom, input.ValidTo)}: {input.Price:C2}";
        if (before == after) return null;

        row.MinQuantity = input.MinQuantity;
        row.Price = input.Price;
        row.ValidFrom = input.ValidFrom;
        row.ValidTo = input.ValidTo;
        row.Source = PriceSource.Manual;
        audit.Add(actor, "Changed client price", companyId, $"{sku} {before} → {after}");
        await db.SaveChangesAsync(ct);
        return null;
    }

    public async Task<bool> RemovePriceAsync(Guid companyId, Guid priceId, string actor, CancellationToken ct = default)
    {
        var row = await db.ClientPrices.SingleOrDefaultAsync(c => c.Id == priceId && c.CompanyId == companyId, ct);
        if (row is null) return false;
        var sku = await db.Products.Where(p => p.Id == row.ProductId).Select(p => p.Sku).SingleAsync(ct);
        db.ClientPrices.Remove(row);
        audit.Add(actor, "Removed client price", companyId, $"{sku} {Describe(row.MinQuantity, row.ValidFrom, row.ValidTo)}: {row.Price:C2}");
        await db.SaveChangesAsync(ct);
        return true;
    }

    /// <summary>Sets the customer's price list and credit limit.</summary>
    public async Task<bool> SetTermsAsync(Guid companyId, Guid? priceListId, decimal? creditLimit, string actor, CancellationToken ct = default)
    {
        var company = await db.BuyerCompanies.Include(c => c.PriceList).SingleOrDefaultAsync(c => c.Id == companyId, ct);
        if (company is null || creditLimit < 0) return false;
        if (priceListId is { } id && !await db.PriceLists.AnyAsync(l => l.Id == id, ct)) return false;

        if (company.PriceListId != priceListId)
        {
            var newName = priceListId is null ? "base prices" : await db.PriceLists.Where(l => l.Id == priceListId).Select(l => l.Name).SingleAsync(ct);
            audit.Add(actor, "Changed price list", companyId, $"{company.PriceList?.Name ?? "base prices"} → {newName}");
            company.PriceListId = priceListId;
        }
        if (company.CreditLimit != creditLimit)
        {
            audit.Add(actor, "Changed credit limit", companyId, $"{company.CreditLimit?.ToString("C0") ?? "none"} → {creditLimit?.ToString("C0") ?? "none"}");
            company.CreditLimit = creditLimit;
        }
        await db.SaveChangesAsync(ct);
        return true;
    }

    private static string? Validate(ClientPriceInput input) =>
        string.IsNullOrWhiteSpace(input.Sku) ? "Enter a product code."
        : input.MinQuantity < 1 ? "The quantity must be 1 or more."
        : input.Price < 0 ? "The price can't be negative."
        : input.ValidFrom > input.ValidTo ? "The end date is before the start date."
        : null;

    private static string Describe(int minQuantity, DateOnly? from, DateOnly? to) =>
        $"from {minQuantity}" + (from is null && to is null ? "" : $" ({from?.ToString("d MMM yyyy") ?? "now"} to {to?.ToString("d MMM yyyy") ?? "open"})");
}
