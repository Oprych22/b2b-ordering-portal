using System.ComponentModel.DataAnnotations;
using LoveB2B.Domain.Customers;
using LoveB2B.Infrastructure.Accounts;
using LoveB2B.Infrastructure.Audit;
using LoveB2B.Infrastructure.Data;
using LoveB2B.Infrastructure.Email;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace LoveB2B.Web.Pages.Admin;

public class CustomersModel(LoveB2BDbContext db, AccountService accounts, IEmailSender email, IConfiguration config, AuditLog audit) : PageModel
{
    public List<BuyerCompany> Companies { get; private set; } = [];
    public Dictionary<Guid, string> PriceLists { get; private set; } = [];

    [BindProperty] public Guid CompanyId { get; set; }
    [BindProperty, Required, EmailAddress] public string InviteEmail { get; set; } = "";
    [BindProperty] public bool CanSeePrices { get; set; } = true;

    public async Task OnGetAsync(CancellationToken ct)
    {
        Companies = await db.BuyerCompanies.AsNoTracking().Include(c => c.Users.OrderBy(u => u.Email))
            .OrderBy(c => c.Name).ToListAsync(ct);
        PriceLists = await db.PriceLists.ToDictionaryAsync(l => l.Id, l => l.Name, ct);
    }

    /// <summary>Invites a buyer (or re-sends an invite) and shows the link so staff can pass it on if email fails.</summary>
    public async Task<IActionResult> OnPostInviteAsync(CancellationToken ct)
    {
        if (!ModelState.IsValid || !await db.BuyerCompanies.AnyAsync(c => c.Id == CompanyId, ct))
        {
            TempData["Error"] = "Enter a valid email address.";
            return RedirectToPage();
        }

        var invite = await accounts.InviteBuyerAsync(CompanyId, InviteEmail, CanSeePrices, ct);
        if (invite is null)
        {
            TempData["Error"] = $"{InviteEmail} is already a user at another customer.";
            return RedirectToPage();
        }

        var link = $"{Request.Scheme}://{Request.Host}/Account/SetPassword?token={invite.Token}";
        await email.SendAsync(invite.User.Email, $"Your trade account with {config["Client:Name"]}",
            $"You have been invited to order online from {config["Client:Name"]} at your account prices.\n\n" +
            $"Set your password here (the link works once and expires in 7 days):\n{link}", ct);
        await audit.WriteAsync(User.Identity!.Name!, "Sent invitation", CompanyId, invite.User.Email + (CanSeePrices ? "" : ", prices hidden"), ct);
        TempData["Invite"] = $"Invitation sent to {invite.User.Email}.|{link}";
        return RedirectToPage();
    }
}
