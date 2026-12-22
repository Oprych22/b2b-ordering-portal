using System.ComponentModel.DataAnnotations;
using LoveB2B.Infrastructure.Accounts;
using LoveB2B.Infrastructure.Email;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Caching.Memory;

namespace LoveB2B.Web.Pages.Account;

/// <summary>
/// Emails a one-hour set-password link. The reply is the same whether or not the email has an
/// account, and each address gets at most one email every few minutes.
/// </summary>
public class ForgotPasswordModel(AccountService accounts, IEmailSender email, IConfiguration config, IMemoryCache cache) : PageModel
{
    private static readonly TimeSpan Throttle = TimeSpan.FromMinutes(5);

    [BindProperty, Required(ErrorMessage = "Enter your email address."), EmailAddress(ErrorMessage = "Enter a valid email address.")]
    public string Email { get; set; } = "";

    public bool Sent { get; private set; }

    public void OnGet() { }

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        if (!ModelState.IsValid)
            return Page();

        Sent = true;
        var key = "reset:" + AccountService.Normalise(Email);
        if (cache.TryGetValue(key, out _))
            return Page();
        cache.Set(key, true, Throttle);

        var reset = await accounts.IssuePasswordResetAsync(Email, ct);
        if (reset is null)
            return Page();

        var link = $"{Request.Scheme}://{Request.Host}/Account/SetPassword?token={reset.Token}";
        await email.SendAsync(reset.User.Email, $"Choose a new password for {config["Client:Name"]}",
            $"Someone asked to reset the password for your trade account with {config["Client:Name"]}.\n\n" +
            $"Choose a new password here (the link works once):\n{link}\n\n" +
            "If it wasn't you, ignore this email and your password stays the same.", ct);
        return Page();
    }
}
