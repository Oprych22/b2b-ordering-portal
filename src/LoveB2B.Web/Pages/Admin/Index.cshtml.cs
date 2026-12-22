using System.Text;
using LoveB2B.Domain.Ordering;
using LoveB2B.Infrastructure.Ordering;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace LoveB2B.Web.Pages.Admin;

public class IndexModel(OrderService orders, TimeProvider clock) : PageModel
{
    [BindProperty(SupportsGet = true)] public OrderStatus? Status { get; set; }
    public List<OrderSummary> Orders { get; private set; } = [];
    public List<OrderSummary> All { get; private set; } = [];

    public async Task OnGetAsync(CancellationToken ct)
    {
        All = await orders.AllAsync(null, ct);
        Orders = Status is null ? All : All.Where(o => o.Status == Status).ToList();
    }

    /// <summary>Downloads every order not yet sent to accounting and marks them exported.</summary>
    public async Task<IActionResult> OnPostExportAsync(CancellationToken ct)
    {
        var writer = new StringWriter();
        var count = await orders.ExportNewAsync(writer, ct);
        if (count == 0)
        {
            TempData["Message"] = "There are no new orders to export.";
            return RedirectToPage();
        }
        var name = $"orders-{clock.GetUtcNow():yyyyMMdd-HHmm}.csv";
        return File(Encoding.UTF8.GetBytes(writer.ToString()), "text/csv", name);
    }
}
