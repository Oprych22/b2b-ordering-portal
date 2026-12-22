namespace LoveB2B.Domain.Pricing;

public enum PriceOrigin { ClientPrice, PriceList, Base }

public sealed record ResolvedPrice(decimal Price, PriceOrigin Origin);

/// <summary>
/// Picks a unit price for one product and quantity, first match wins:
/// client price, then price list, then base price. Promotions and tax come later.
/// </summary>
public static class PriceResolver
{
    public static ResolvedPrice Resolve(
        decimal basePrice,
        IEnumerable<ClientPrice> clientPrices,
        IEnumerable<PriceListEntry> priceListEntries,
        int quantity,
        DateOnly today)
    {
        var client = clientPrices
            .Where(p => p.MinQuantity <= quantity)
            .Where(p => (p.ValidFrom is null || p.ValidFrom <= today) && (p.ValidTo is null || p.ValidTo >= today))
            .MaxBy(p => p.MinQuantity);
        if (client is not null)
            return new ResolvedPrice(client.Price, PriceOrigin.ClientPrice);

        var listed = priceListEntries
            .Where(e => e.MinQuantity <= quantity)
            .MaxBy(e => e.MinQuantity);
        if (listed is not null)
            return new ResolvedPrice(listed.Price, PriceOrigin.PriceList);

        return new ResolvedPrice(basePrice, PriceOrigin.Base);
    }
}
