using LoveB2B.Infrastructure.Data;
using LoveB2B.Infrastructure.Email;
using LoveB2B.Infrastructure.Ordering;
using LoveB2B.Web.Auth;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace LoveB2B.Web.Pages.Cart;

public class IndexModel(CartService carts, CheckoutService checkout, LoveB2BDbContext db, IEmailSender email) : PageModel
{
    public CartView Cart { get; private set; } = null!;
    public IReadOnlyList<string> Problems { get; private set; } = [];
    public string? Added => TempData["Added"] as string;
    public bool CanSeePrices => User.GetBuyer().CanSeePrices;

    [BindProperty] public string? PoReference { get; set; }
    [BindProperty] public string? DeliveryAddress { get; set; }
    [BindProperty] public string? Notes { get; set; }

    public async Task OnGetAsync(CancellationToken ct)
    {
        DeliveryAddress = await db.BuyerCompanies.Where(c => c.Id == User.GetBuyer().CompanyId)
            .Select(c => c.DeliveryAddress).SingleAsync(ct);
        await LoadAsync(ct);
    }

    /// <summary>Add from the catalogue (htmx): returns a short confirmation and updates the cart badge.</summary>
    public async Task<IActionResult> OnPostAddAsync(Guid productId, int quantity, CancellationToken ct)
    {
        if (quantity < 1 || !await db.Products.AnyAsync(p => p.Id == productId && p.IsActive, ct))
            return Content("Not added");
        await carts.AddAsync(User.GetUserId(), productId, quantity, ct);
        var count = await db.CartItems.Where(c => c.BuyerUserId == User.GetUserId()).SumAsync(c => c.Quantity, ct);
        return Content($"Added {quantity}. <a href=\"/Cart\">View basket</a><span id=\"cart-count\" class=\"count\" hx-swap-oob=\"true\">{count}</span>", "text/html");
    }

    public async Task<IActionResult> OnPostUpdateAsync(Guid productId, int quantity, CancellationToken ct)
    {
        await carts.SetQuantityAsync(User.GetUserId(), productId, quantity, ct);
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostCheckoutAsync(CancellationToken ct)
    {
        var buyer = User.GetBuyer();
        var result = await checkout.PlaceOrderAsync(buyer, User.GetUserId(),
            new CheckoutRequest(PoReference, DeliveryAddress ?? "", Notes), ct);
        if (!result.Succeeded)
        {
            await LoadAsync(ct);
            Problems = result.Problems;
            return Page();
        }

        var order = result.Order!;
        await email.SendAsync(User.Identity!.Name!, $"Order {order.Reference} received",
            $"Thank you. We have received order {order.Reference}" +
            (order.PoReference is null ? "" : $" (your PO {order.PoReference})") +
            $" for {order.Lines.Count} line(s), {order.Gross:C2} including VAT.\n\n" +
            $"Track it at {Request.Scheme}://{Request.Host}/Orders/Detail/{order.Id}", ct);
        return Redirect($"/Orders/Detail/{order.Id}?placed=true");
    }

    private async Task LoadAsync(CancellationToken ct)
    {
        Cart = await carts.GetAsync(User.GetBuyer(), User.GetUserId(), ct);
        Problems = Cart.IsEmpty ? [] : await checkout.CheckAsync(User.GetBuyer(), Cart, ct);
    }
}
