using System.ComponentModel.DataAnnotations;
using LoveB2B.Infrastructure.Accounts;
using LoveB2B.Infrastructure.Data;
using LoveB2B.Web.Auth;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace LoveB2B.Web.Pages.Account;

/// <summary>Where an invited buyer lands from their email to choose a password.</summary>
public class SetPasswordModel(AccountService accounts, SignInService signIn, LoveB2BDbContext db) : PageModel
{
    [BindProperty(SupportsGet = true)] public string? Token { get; set; }

    [BindProperty, Required, DataType(DataType.Password), MinLength(AccountService.MinPasswordLength, ErrorMessage = "Use at least 10 characters.")]
    public string Password { get; set; } = "";

    [BindProperty, DataType(DataType.Password), Compare(nameof(Password), ErrorMessage = "The passwords do not match.")]
    public string Confirm { get; set; } = "";

    public string? Email { get; private set; }

    public async Task<IActionResult> OnGetAsync()
    {
        Email = (await accounts.FindInviteAsync(Token))?.Email;
        return Page();
    }

    public async Task<IActionResult> OnPostAsync()
    {
        var invited = await accounts.FindInviteAsync(Token);
        Email = invited?.Email;
        if (invited is null || !ModelState.IsValid)
            return Page();

        var user = await accounts.AcceptInviteAsync(Token!, Password);
        if (user is null)
            return Page();

        await db.Entry(user).Reference(u => u.Company).LoadAsync();
        await signIn.SignInBuyerAsync(user);
        return Redirect("/Catalogue");
    }
}
