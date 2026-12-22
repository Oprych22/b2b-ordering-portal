using System.Security.Claims;
using LoveB2B.Domain.Customers;
using LoveB2B.Domain.Pricing;
using LoveB2B.Domain.Staff;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;

namespace LoveB2B.Web.Auth;

public static class Policies
{
    public const string Buyer = "Buyer";
    public const string Staff = "Staff";
}

public static class AppClaims
{
    public const string Role = ClaimTypes.Role;
    public const string CompanyId = "loveb2b:company";
    public const string CompanyName = "loveb2b:companyname";
    public const string PriceListId = "loveb2b:pricelist";
    public const string CanSeePrices = "loveb2b:canseeprices";

    /// <summary>The buyer a request is pricing for. Throws if the user is not a signed-in buyer.</summary>
    public static BuyerContext GetBuyer(this ClaimsPrincipal user)
    {
        var company = user.FindFirstValue(CompanyId)
            ?? throw new InvalidOperationException("No signed-in buyer on this request.");
        var list = user.FindFirstValue(PriceListId);
        return new BuyerContext(
            Guid.Parse(company),
            string.IsNullOrEmpty(list) ? null : Guid.Parse(list),
            user.FindFirstValue(CanSeePrices) == "true");
    }

    public static Guid GetUserId(this ClaimsPrincipal user) => Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);

    public static bool IsBuyer(this ClaimsPrincipal user) => user.IsInRole(Policies.Buyer);
    public static bool IsStaff(this ClaimsPrincipal user) => user.IsInRole(Policies.Staff);
}

/// <summary>Issues the sign-in cookie for a buyer or a staff member.</summary>
public class SignInService(IHttpContextAccessor http)
{
    public Task SignInBuyerAsync(BuyerUser user) => SignInAsync(
    [
        new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()),
        new Claim(ClaimTypes.Name, user.Email),
        new Claim(AppClaims.Role, Policies.Buyer),
        new Claim(AppClaims.CompanyId, user.CompanyId.ToString()),
        new Claim(AppClaims.CompanyName, user.Company!.Name),
        new Claim(AppClaims.PriceListId, user.Company.PriceListId?.ToString() ?? ""),
        new Claim(AppClaims.CanSeePrices, user.CanSeePrices ? "true" : "false"),
    ]);

    public Task SignInStaffAsync(StaffUser user) => SignInAsync(
    [
        new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()),
        new Claim(ClaimTypes.Name, user.Email),
        new Claim(AppClaims.Role, Policies.Staff),
    ]);

    private Task SignInAsync(Claim[] claims) =>
        http.HttpContext!.SignInAsync(new ClaimsPrincipal(new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme)));
}
