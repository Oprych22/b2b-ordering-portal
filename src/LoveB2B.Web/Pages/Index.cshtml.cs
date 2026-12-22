using LoveB2B.Web.Auth;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace LoveB2B.Web.Pages;

public class IndexModel : PageModel
{
    public IActionResult OnGet() =>
        User.IsBuyer() ? Redirect("/Catalogue")
        : User.IsStaff() ? Redirect("/Admin")
        : Page();
}
