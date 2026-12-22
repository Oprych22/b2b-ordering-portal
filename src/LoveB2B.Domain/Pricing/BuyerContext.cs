namespace LoveB2B.Domain.Pricing;

/// <summary>
/// The authenticated buyer a price is being resolved for. Pricing code takes this
/// instead of a bare company id, so a price cannot be resolved without a signed-in client.
/// </summary>
public sealed record BuyerContext(Guid CompanyId, Guid? PriceListId, bool CanSeePrices);
