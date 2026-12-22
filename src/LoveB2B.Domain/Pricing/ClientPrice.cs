namespace LoveB2B.Domain.Pricing;

public enum PriceSource { Manual, Import, Sync }

/// <summary>
/// A price for one client and one product. Stored as an exception: products without a
/// row resolve from the client's price list or the base price (spec section 7.1).
/// </summary>
public class ClientPrice
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public Guid ProductId { get; set; }

    public int MinQuantity { get; set; } = 1;
    public decimal Price { get; set; }

    public DateOnly? ValidFrom { get; set; }
    public DateOnly? ValidTo { get; set; }

    public PriceSource Source { get; set; } = PriceSource.Manual;
}
