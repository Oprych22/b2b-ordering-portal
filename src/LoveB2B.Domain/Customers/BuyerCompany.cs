using LoveB2B.Domain.Pricing;

namespace LoveB2B.Domain.Customers;

/// <summary>A trade customer of the wholesaler, with its own prices, terms and users.</summary>
public class BuyerCompany
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public required string AccountNumber { get; set; }
    public required string Name { get; set; }

    public Guid? PriceListId { get; set; }
    public PriceList? PriceList { get; set; }

    /// <summary>Credit limit from the accounting system; null means no limit is enforced.</summary>
    public decimal? CreditLimit { get; set; }

    /// <summary>Outstanding balance from the accounting system, read-only in the portal.</summary>
    public decimal AccountBalance { get; set; }

    public string? DeliveryAddress { get; set; }

    public List<BuyerUser> Users { get; set; } = [];
}
