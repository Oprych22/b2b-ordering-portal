namespace LoveB2B.Domain.Ordering;

/// <summary>A line in a buyer user's cart. Prices are never stored here; they are resolved on every view.</summary>
public class CartItem
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid BuyerUserId { get; set; }
    public Guid ProductId { get; set; }
    public int Quantity { get; set; }
}
