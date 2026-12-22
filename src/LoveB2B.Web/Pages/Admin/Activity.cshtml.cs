using LoveB2B.Domain.Audit;
using LoveB2B.Infrastructure.Audit;
using LoveB2B.Infrastructure.Data;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace LoveB2B.Web.Pages.Admin;

/// <summary>Who changed what: prices, terms, invitations, order statuses and imports.</summary>
public class ActivityModel(AuditLog audit, LoveB2BDbContext db) : PageModel
{
    public List<AuditEntry> Entries { get; private set; } = [];
    public Dictionary<Guid, string> Companies { get; private set; } = [];

    public async Task OnGetAsync(CancellationToken ct)
    {
        Entries = await audit.RecentAsync(take: 300, ct: ct);
        var ids = Entries.Where(e => e.CompanyId is not null).Select(e => e.CompanyId!.Value).Distinct().ToList();
        Companies = await db.BuyerCompanies.Where(c => ids.Contains(c.Id)).ToDictionaryAsync(c => c.Id, c => c.Name, ct);
    }
}
