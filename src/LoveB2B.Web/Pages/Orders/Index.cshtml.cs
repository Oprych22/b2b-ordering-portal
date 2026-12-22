using LoveB2B.Infrastructure.Ordering;
using LoveB2B.Web.Auth;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace LoveB2B.Web.Pages.Orders;

public class IndexModel(OrderService orders) : PageModel
{
    public List<OrderSummary> Orders { get; private set; } = [];
    public bool CanSeePrices => User.GetBuyer().CanSeePrices;

    public async Task OnGetAsync(CancellationToken ct) =>
        Orders = await orders.ForCompanyAsync(User.GetBuyer().CompanyId, ct);
}
