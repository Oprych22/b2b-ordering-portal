using LoveB2B.Domain.Audit;
using LoveB2B.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace LoveB2B.Infrastructure.Audit;

public class AuditLog(LoveB2BDbContext db, TimeProvider clock)
{
    /// <summary>Adds an entry to the context; it is saved with the change it describes.</summary>
    public void Add(string actor, string action, Guid? companyId = null, string? detail = null) =>
        db.AuditEntries.Add(new AuditEntry { At = clock.GetUtcNow(), Actor = actor, Action = action, CompanyId = companyId, Detail = detail });

    public async Task WriteAsync(string actor, string action, Guid? companyId = null, string? detail = null, CancellationToken ct = default)
    {
        Add(actor, action, companyId, detail);
        await db.SaveChangesAsync(ct);
    }

    public Task<List<AuditEntry>> RecentAsync(Guid? companyId = null, int take = 200, CancellationToken ct = default) =>
        db.AuditEntries.AsNoTracking()
            .Where(e => companyId == null || e.CompanyId == companyId)
            .OrderByDescending(e => e.At).Take(take).ToListAsync(ct);
}
