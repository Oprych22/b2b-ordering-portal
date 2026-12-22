using System.Security.Cryptography;
using System.Text;
using LoveB2B.Domain.Customers;
using LoveB2B.Domain.Staff;
using LoveB2B.Infrastructure.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace LoveB2B.Infrastructure.Accounts;

public sealed record Invite(BuyerUser User, string Token);

/// <summary>Buyer invitations, password setting and staff accounts.</summary>
public class AccountService(LoveB2BDbContext db, TimeProvider clock)
{
    public const int MinPasswordLength = 10;
    public static readonly TimeSpan InviteLifetime = TimeSpan.FromDays(7);
    public static readonly TimeSpan ResetLifetime = TimeSpan.FromHours(1);

    private static readonly PasswordHasher<BuyerUser> BuyerHasher = new();
    private static readonly PasswordHasher<StaffUser> StaffHasher = new();

    public static string Normalise(string email) => email.Trim().ToLowerInvariant();

    /// <summary>
    /// Creates the buyer user if needed and issues a fresh invite token, replacing any earlier one.
    /// Returns null if the email already belongs to a different company.
    /// </summary>
    public async Task<Invite?> InviteBuyerAsync(Guid companyId, string email, bool canSeePrices = true, CancellationToken ct = default)
    {
        email = Normalise(email);
        var user = await db.BuyerUsers.SingleOrDefaultAsync(u => u.Email == email, ct);
        if (user is null)
        {
            user = new BuyerUser { CompanyId = companyId, Email = email, CanSeePrices = canSeePrices };
            db.BuyerUsers.Add(user);
        }
        else if (user.CompanyId != companyId)
            return null;

        return await IssueTokenAsync(user, InviteLifetime, ct);
    }

    /// <summary>
    /// Issues a one-hour link for a buyer who has forgotten their password, replacing any earlier link.
    /// Returns null when nobody has that email; callers must not reveal which happened.
    /// </summary>
    public async Task<Invite?> IssuePasswordResetAsync(string email, CancellationToken ct = default)
    {
        email = Normalise(email);
        var user = await db.BuyerUsers.SingleOrDefaultAsync(u => u.Email == email, ct);
        if (user is null) return null;
        // A buyer who never accepted their invite keeps the longer invite lifetime.
        return await IssueTokenAsync(user, user.PasswordHash == "" ? InviteLifetime : ResetLifetime, ct);
    }

    private async Task<Invite> IssueTokenAsync(BuyerUser user, TimeSpan lifetime, CancellationToken ct)
    {
        var token = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        user.InviteTokenHash = Hash(token);
        user.InviteExpiresAt = clock.GetUtcNow() + lifetime;
        await db.SaveChangesAsync(ct);
        return new Invite(user, token);
    }

    /// <summary>Finds the buyer an unexpired invite token belongs to.</summary>
    public async Task<BuyerUser?> FindInviteAsync(string? token, CancellationToken ct = default)
    {
        if (string.IsNullOrEmpty(token)) return null;
        var hash = Hash(token);
        var user = await db.BuyerUsers.SingleOrDefaultAsync(u => u.InviteTokenHash == hash, ct);
        return user?.InviteExpiresAt > clock.GetUtcNow() ? user : null;
    }

    /// <summary>Sets the buyer's password from an invite or reset link and uses up the token.</summary>
    public async Task<BuyerUser?> AcceptInviteAsync(string token, string password, CancellationToken ct = default)
    {
        if (password.Length < MinPasswordLength) return null;
        var user = await FindInviteAsync(token, ct);
        if (user is null) return null;
        user.PasswordHash = BuyerHasher.HashPassword(user, password);
        user.InviteTokenHash = null;
        user.InviteExpiresAt = null;
        await db.SaveChangesAsync(ct);
        return user;
    }

    public async Task<BuyerUser?> VerifyBuyerAsync(string email, string password, CancellationToken ct = default)
    {
        email = Normalise(email);
        var user = await db.BuyerUsers.Include(u => u.Company).SingleOrDefaultAsync(u => u.Email == email, ct);
        if (user?.Company is null || user.PasswordHash == "") return null;
        return BuyerHasher.VerifyHashedPassword(user, user.PasswordHash, password) == PasswordVerificationResult.Failed ? null : user;
    }

    public async Task<StaffUser?> VerifyStaffAsync(string email, string password, CancellationToken ct = default)
    {
        email = Normalise(email);
        var user = await db.StaffUsers.SingleOrDefaultAsync(u => u.Email == email, ct);
        if (user is null || user.PasswordHash == "") return null;
        return StaffHasher.VerifyHashedPassword(user, user.PasswordHash, password) == PasswordVerificationResult.Failed ? null : user;
    }

    /// <summary>Creates a staff user, or resets the password of an existing one.</summary>
    public async Task<StaffUser> SetStaffAsync(string email, string password, CancellationToken ct = default)
    {
        if (password.Length < MinPasswordLength)
            throw new ArgumentException($"Passwords need at least {MinPasswordLength} characters.");
        email = Normalise(email);
        var user = await db.StaffUsers.SingleOrDefaultAsync(u => u.Email == email, ct);
        if (user is null)
        {
            user = new StaffUser { Email = email };
            db.StaffUsers.Add(user);
        }
        user.PasswordHash = StaffHasher.HashPassword(user, password);
        await db.SaveChangesAsync(ct);
        return user;
    }

    private static string Hash(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}
