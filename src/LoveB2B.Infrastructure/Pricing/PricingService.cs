using LoveB2B.Domain.Pricing;
using LoveB2B.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace LoveB2B.Infrastructure.Pricing;

public sealed record PriceRequest(Guid ProductId, decimal BasePrice, int Quantity);

/// <summary>
/// Resolves prices for one signed-in buyer. Only that buyer's client prices and price list
/// are loaded, so another client's price never enters memory for this request.
/// </summary>
public sealed record PriceBreak(int MinQuantity, decimal Price);

public class PricingService(LoveB2BDbContext db, TimeProvider clock)
{
    private DateOnly Today => DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);

    /// <summary>
    /// The buyer's own price at each quantity where it changes, e.g. 1+ £1.75, 36+ £1.55.
    /// Built only from this buyer's client prices and price list.
    /// </summary>
    public async Task<IReadOnlyList<PriceBreak>> BreaksAsync(BuyerContext buyer, Guid productId, decimal basePrice, CancellationToken ct = default)
    {
        var clientPrices = await db.ClientPrices.AsNoTracking()
            .Where(c => c.CompanyId == buyer.CompanyId && c.ProductId == productId).ToListAsync(ct);
        var listEntries = buyer.PriceListId is { } listId
            ? await db.PriceListEntries.AsNoTracking().Where(e => e.PriceListId == listId && e.ProductId == productId).ToListAsync(ct)
            : [];

        var thresholds = clientPrices.Select(c => c.MinQuantity).Concat(listEntries.Select(e => e.MinQuantity))
            .Append(1).Distinct().Order();
        var breaks = new List<PriceBreak>();
        foreach (var qty in thresholds)
        {
            var price = PriceResolver.Resolve(basePrice, clientPrices, listEntries, qty, Today).Price;
            if (breaks.Count == 0 || breaks[^1].Price != price)
                breaks.Add(new PriceBreak(qty, price));
        }
        return breaks;
    }

    public async Task<Dictionary<Guid, ResolvedPrice>> ResolveAsync(
        BuyerContext buyer, IReadOnlyCollection<PriceRequest> requests, CancellationToken ct = default)
    {
        var ids = requests.Select(r => r.ProductId).Distinct().ToList();
        var clientPrices = await db.ClientPrices.AsNoTracking()
            .Where(c => c.CompanyId == buyer.CompanyId && ids.Contains(c.ProductId))
            .ToListAsync(ct);
        var listEntries = buyer.PriceListId is { } listId
            ? await db.PriceListEntries.AsNoTracking()
                .Where(e => e.PriceListId == listId && ids.Contains(e.ProductId))
                .ToListAsync(ct)
            : [];

        var today = Today;
        return requests.ToDictionary(r => r.ProductId, r => PriceResolver.Resolve(
            r.BasePrice,
            clientPrices.Where(c => c.ProductId == r.ProductId),
            listEntries.Where(e => e.ProductId == r.ProductId),
            r.Quantity,
            today));
    }
}
