using LoveB2B.Domain.Customers;
using LoveB2B.Domain.Ordering;
using LoveB2B.Infrastructure.Audit;
using LoveB2B.Infrastructure.Data;
using LoveB2B.Infrastructure.Ordering;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace LoveB2B.Web.Pages.Admin;

public class OrderModel(OrderService orders, LoveB2BDbContext db, AuditLog audit) : PageModel
{
    public Order Order { get; private set; } = null!;
    public BuyerCompany Company { get; private set; } = null!;
    public string PlacedBy { get; private set; } = "";

    public async Task<IActionResult> OnGetAsync(Guid id, CancellationToken ct)
    {
        var order = await orders.GetAsync(id, ct);
        if (order is null) return NotFound();
        Order = order;
        Company = await db.BuyerCompanies.AsNoTracking().SingleAsync(c => c.Id == order.CompanyId, ct);
        PlacedBy = await db.BuyerUsers.Where(u => u.Id == order.PlacedByUserId).Select(u => u.Email).SingleAsync(ct);
        return Page();
    }

    public async Task<IActionResult> OnPostStatusAsync(Guid id, OrderStatus status, CancellationToken ct)
    {
        var before = await db.Orders.AsNoTracking().Where(o => o.Id == id).Select(o => new { o.Number, o.Status, o.CompanyId }).SingleOrDefaultAsync(ct);
        if (before is null || !await orders.SetStatusAsync(id, status, ct)) return NotFound();
        if (before.Status != status)
            await audit.WriteAsync(User.Identity!.Name!, "Changed order status", before.CompanyId, $"SO-{before.Number:D6}: {before.Status} → {status}", ct);
        return RedirectToPage(new { id });
    }
}
