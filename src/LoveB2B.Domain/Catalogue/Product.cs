namespace LoveB2B.Domain.Catalogue;

public class Product
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public required string Sku { get; set; }
    public required string Name { get; set; }
    public string Unit { get; set; } = "each";

    /// <summary>How the unit is packed, e.g. "Box of 36 rolls". Shown next to the price.</summary>
    public string? PackSize { get; set; }

    public string? Brand { get; set; }
    public string? Description { get; set; }
    public Guid? CategoryId { get; set; }
    public Category? Category { get; set; }

    /// <summary>Absolute URL or site path of a product photo; when empty, the category's drawing is shown.</summary>
    public string? ImageUrl { get; set; }

    /// <summary>Units in stock from the accounting system; null means stock is not tracked.</summary>
    public int? StockQuantity { get; set; }

    /// <summary>Base trade price, the last step of price resolution.</summary>
    public decimal BasePrice { get; set; }

    public bool IsActive { get; set; } = true;
}
