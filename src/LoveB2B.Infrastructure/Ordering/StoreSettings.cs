namespace LoveB2B.Infrastructure.Ordering;

/// <summary>Per-deployment trading rules, bound from the "Store" configuration section.</summary>
public class StoreSettings
{
    /// <summary>Minimum net order value; 0 means no minimum.</summary>
    public decimal MinimumOrderValue { get; set; }

    public decimal VatRate { get; set; } = 0.20m;
}
