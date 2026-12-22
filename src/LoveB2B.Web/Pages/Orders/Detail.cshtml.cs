using LoveB2B.Domain.Ordering;
using LoveB2B.Infrastructure.Ordering;
using LoveB2B.Web.Auth;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace LoveB2B.Web.Pages.Orders;

public class DetailModel(OrderService orders) : PageModel
{
    public Order Order { get; private set; } = null!;
    public bool Placed { get; private set; }
    public bool CanSeePrices => User.GetBuyer().CanSeePrices;

    public async Task<IActionResult> OnGetAsync(Guid id, bool placed, CancellationToken ct)
    {
        var order = await orders.GetForCompanyAsync(User.GetBuyer().CompanyId, id, ct);
        if (order is null) return NotFound();
        (Order, Placed) = (order, placed);
        return Page();
    }

    public async Task<IActionResult> OnPostReorderAsync(Guid id, CancellationToken ct)
    {
        var added = await orders.ReorderAsync(User.GetBuyer().CompanyId, User.GetUserId(), id, ct);
        return added == 0 ? NotFound() : Redirect("/Cart");
    }
}
