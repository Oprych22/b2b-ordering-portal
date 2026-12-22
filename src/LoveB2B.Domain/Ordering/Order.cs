namespace LoveB2B.Domain.Ordering;

public enum OrderStatus { Placed, Acknowledged, Dispatched, Cancelled }

public class Order
{
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>Sequential per deployment, assigned by the database.</summary>
    public long Number { get; set; }
    public string Reference => $"SO-{Number:D6}";

    public Guid CompanyId { get; set; }
    public Guid PlacedByUserId { get; set; }
    public DateTimeOffset PlacedAt { get; set; }
    public OrderStatus Status { get; set; } = OrderStatus.Placed;

    public string? PoReference { get; set; }
    public required string DeliveryAddress { get; set; }
    public string? Notes { get; set; }

    public decimal Net { get; set; }
    public decimal Vat { get; set; }
    public decimal Gross { get; set; }

    /// <summary>When the order was last sent to accounting; null means not yet exported.</summary>
    public DateTimeOffset? ExportedAt { get; set; }

    public List<OrderLine> Lines { get; set; } = [];
}

/// <summary>An order line keeps a snapshot of the product and price at the time of ordering.</summary>
public class OrderLine
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid OrderId { get; set; }
    public Guid ProductId { get; set; }
    public required string Sku { get; set; }
    public required string Name { get; set; }
    public int Quantity { get; set; }
    public decimal UnitPrice { get; set; }
    public decimal LineNet { get; set; }
}
