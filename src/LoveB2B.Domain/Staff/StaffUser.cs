namespace LoveB2B.Domain.Staff;

/// <summary>A member of the wholesaler's own team, signing in to the admin area.</summary>
public class StaffUser
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public required string Email { get; set; }
    public string PasswordHash { get; set; } = "";
}
