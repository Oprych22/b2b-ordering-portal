using System.ComponentModel.DataAnnotations;
using System.Globalization;
using LoveB2B.Domain.Audit;
using LoveB2B.Domain.Customers;
using LoveB2B.Infrastructure.Accounts;
using LoveB2B.Infrastructure.Audit;
using LoveB2B.Infrastructure.Customers;
using LoveB2B.Infrastructure.Data;
using LoveB2B.Infrastructure.Email;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace LoveB2B.Web.Pages.Admin;

/// <summary>One customer: terms, users, their client-private prices and recent changes.</summary>
public class CustomerModel(CustomerAdmin customers, LoveB2BDbContext db, AuditLog audit,
    AccountService accounts, IEmailSender email, IConfiguration config) : PageModel
{
    public BuyerCompany Company { get; private set; } = null!;
    public List<ClientPriceRow> Prices { get; private set; } = [];
    public Dictionary<Guid, string> PriceLists { get; private set; } = [];
    public List<AuditEntry> History { get; private set; } = [];
    public List<string> Skus { get; private set; } = [];

    [BindProperty(SupportsGet = true)] public string? Q { get; set; }

    // A client price being added or changed. Prices arrive as text so "£2.95" and "2.95" both work.
    [BindProperty] public string Sku { get; set; } = "";
    [BindProperty] public int MinQuantity { get; set; } = 1;
    [BindProperty] public string Price { get; set; } = "";
    [BindProperty] public DateOnly? ValidFrom { get; set; }
    [BindProperty] public DateOnly? ValidTo { get; set; }

    [BindProperty] public Guid? PriceListId { get; set; }
    [BindProperty] public string? CreditLimit { get; set; }

    [BindProperty, EmailAddress] public string InviteEmail { get; set; } = "";
    [BindProperty] public bool CanSeePrices { get; set; } = true;

    private string Actor => User.Identity!.Name!;

    public async Task<IActionResult> OnGetAsync(Guid id, CancellationToken ct)
    {
        if (await customers.GetAsync(id, ct) is not { } company) return NotFound();
        Company = company;
        Prices = await customers.PricesAsync(id, Q, ct);
        PriceLists = await db.PriceLists.OrderBy(l => l.Name).ToDictionaryAsync(l => l.Id, l => l.Name, ct);
        History = await audit.RecentAsync(id, 15, ct);
        Skus = await db.Products.Where(p => p.IsActive).OrderBy(p => p.Sku).Select(p => p.Sku).ToListAsync(ct);
        return Page();
    }

    public async Task<IActionResult> OnPostAddPriceAsync(Guid id, CancellationToken ct)
    {
        if (!TryParseMoney(Price, out var price)) return Back(id, "Enter the price as a number, for example 2.95.", keepInput: true);
        var problem = await customers.SetPriceAsync(id, new ClientPriceInput(Sku, MinQuantity, price, ValidFrom, ValidTo), Actor, ct);
        return problem is null ? Back(id, done: $"Saved the price for {Sku.Trim().ToUpperInvariant()}.") : Back(id, problem, keepInput: true);
    }

    public async Task<IActionResult> OnPostUpdatePriceAsync(Guid id, Guid priceId, CancellationToken ct)
    {
        if (!TryParseMoney(Price, out var price)) return Back(id, "Enter the price as a number, for example 2.95.");
        var problem = await customers.UpdatePriceAsync(id, priceId, new ClientPriceInput(Sku, MinQuantity, price, ValidFrom, ValidTo), Actor, ct);
        return Back(id, problem, done: problem is null ? $"Saved the price for {Sku}." : null);
    }

    public async Task<IActionResult> OnPostRemovePriceAsync(Guid id, Guid priceId, CancellationToken ct)
    {
        await customers.RemovePriceAsync(id, priceId, Actor, ct);
        return Back(id, done: $"Removed the price for {Sku}. They now pay their price list or base price.");
    }

    public async Task<IActionResult> OnPostTermsAsync(Guid id, CancellationToken ct)
    {
        decimal? limit = null;
        if (!string.IsNullOrWhiteSpace(CreditLimit))
        {
            if (!TryParseMoney(CreditLimit, out var parsed) || parsed < 0) return Back(id, "Enter the credit limit as a number, or leave it empty for no limit.", anchor: "terms");
            limit = parsed;
        }
        return await customers.SetTermsAsync(id, PriceListId, limit, Actor, ct)
            ? Back(id, done: "Saved their terms. Buyers signed in now see the change when they next sign in.", anchor: "terms")
            : NotFound();
    }

    public async Task<IActionResult> OnPostInviteAsync(Guid id, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(InviteEmail) || !ModelState.IsValid) return Back(id, "Enter a valid email address.", anchor: "users");
        var invite = await accounts.InviteBuyerAsync(id, InviteEmail, CanSeePrices, ct);
        if (invite is null) return Back(id, $"{InviteEmail} is already a user at another customer.", anchor: "users");

        var link = $"{Request.Scheme}://{Request.Host}/Account/SetPassword?token={invite.Token}";
        await email.SendAsync(invite.User.Email, $"Your trade account with {config["Client:Name"]}",
            $"You have been invited to order online from {config["Client:Name"]} at your account prices.\n\n" +
            $"Set your password here (the link works once and expires in 7 days):\n{link}", ct);
        await audit.WriteAsync(Actor, "Sent invitation", id, invite.User.Email + (CanSeePrices ? "" : ", prices hidden"), ct);
        TempData["Invite"] = $"Invitation sent to {invite.User.Email}.|{link}";
        return Redirect($"/Admin/Customer/{id}#users");
    }

    private RedirectResult Back(Guid id, string? problem = null, string? done = null, string anchor = "prices", bool keepInput = false)
    {
        if (problem is not null) TempData["Error"] = problem;
        if (done is not null) TempData["Done"] = done;
        if (keepInput) TempData["Draft"] = string.Join('|', Sku, MinQuantity, Price, ValidFrom?.ToString("yyyy-MM-dd"), ValidTo?.ToString("yyyy-MM-dd"));
        return Redirect($"/Admin/Customer/{id}{(string.IsNullOrWhiteSpace(Q) ? "" : "?q=" + Uri.EscapeDataString(Q))}#{anchor}");
    }

    private static bool TryParseMoney(string? text, out decimal value) =>
        decimal.TryParse(text?.Trim().TrimStart('£'), NumberStyles.Number, CultureInfo.GetCultureInfo("en-GB"), out value);
}
