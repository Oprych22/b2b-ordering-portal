using System.ComponentModel.DataAnnotations;
using LoveB2B.Infrastructure.Accounts;
using LoveB2B.Web.Auth;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace LoveB2B.Web.Pages.Admin;

public class LoginModel(AccountService accounts, SignInService signIn) : PageModel
{
    [BindProperty, Required, EmailAddress] public string Email { get; set; } = "";
    [BindProperty, Required, DataType(DataType.Password)] public string Password { get; set; } = "";
    [BindProperty(SupportsGet = true)] public string? ReturnUrl { get; set; }

    public async Task<IActionResult> OnPostAsync()
    {
        if (!ModelState.IsValid)
            return Page();

        var user = await accounts.VerifyStaffAsync(Email, Password);
        if (user is null)
        {
            ModelState.AddModelError("", "Email or password is not recognised.");
            return Page();
        }

        await signIn.SignInStaffAsync(user);
        return LocalRedirect(Url.IsLocalUrl(ReturnUrl) && ReturnUrl!.StartsWith("/Admin") ? ReturnUrl : "/Admin");
    }
}
