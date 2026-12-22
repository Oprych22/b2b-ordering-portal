namespace LoveB2B.Domain.Pricing;

public class PriceList
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public required string Name { get; set; }
    public List<PriceListEntry> Entries { get; set; } = [];
}

public class PriceListEntry
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid PriceListId { get; set; }
    public Guid ProductId { get; set; }

    /// <summary>Quantity break: the entry applies from this quantity upwards.</summary>
    public int MinQuantity { get; set; } = 1;
    public decimal Price { get; set; }
}
