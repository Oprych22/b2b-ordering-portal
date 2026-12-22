namespace LoveB2B.Domain.Customers;

public class BuyerUser
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CompanyId { get; set; }
    public BuyerCompany? Company { get; set; }

    public required string Email { get; set; }

    /// <summary>Empty until the buyer accepts their invite and sets a password.</summary>
    public string PasswordHash { get; set; } = "";

    /// <summary>SHA-256 of the current invite token; the raw token is only ever emailed.</summary>
    public string? InviteTokenHash { get; set; }
    public DateTimeOffset? InviteExpiresAt { get; set; }

    /// <summary>A company can hide prices from some of its users, for example pickers.</summary>
    public bool CanSeePrices { get; set; } = true;
}
