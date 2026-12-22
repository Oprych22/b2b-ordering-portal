using System.Globalization;
using System.Text;
using LoveB2B.Domain.Ordering;
using LoveB2B.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace LoveB2B.Infrastructure.Ordering;

public sealed record OrderSummary(Guid Id, long Number, DateTimeOffset PlacedAt, OrderStatus Status,
    string CompanyName, string AccountNumber, string? PoReference, decimal Gross, int LineCount, DateTimeOffset? ExportedAt)
{
    public string Reference => $"SO-{Number:D6}";
}

public class OrderService(LoveB2BDbContext db, CartService carts, TimeProvider clock)
{
    private IQueryable<OrderSummary> Summaries(IQueryable<Order> orders) =>
        from o in orders
        join c in db.BuyerCompanies on o.CompanyId equals c.Id
        orderby o.Number descending
        select new OrderSummary(o.Id, o.Number, o.PlacedAt, o.Status, c.Name, c.AccountNumber, o.PoReference, o.Gross, o.Lines.Count, o.ExportedAt);

    /// <summary>A buyer's own company's orders only.</summary>
    public Task<List<OrderSummary>> ForCompanyAsync(Guid companyId, CancellationToken ct = default) =>
        Summaries(db.Orders.Where(o => o.CompanyId == companyId)).Take(200).ToListAsync(ct);

    /// <summary>Returns null when the order belongs to another company, so it reads as not found.</summary>
    public Task<Order?> GetForCompanyAsync(Guid companyId, Guid orderId, CancellationToken ct = default) =>
        db.Orders.AsNoTracking().Include(o => o.Lines.OrderBy(l => l.Sku))
            .SingleOrDefaultAsync(o => o.Id == orderId && o.CompanyId == companyId, ct);

    public Task<List<OrderSummary>> AllAsync(OrderStatus? status, CancellationToken ct = default) =>
        Summaries(status is null ? db.Orders : db.Orders.Where(o => o.Status == status)).Take(500).ToListAsync(ct);

    public Task<Order?> GetAsync(Guid orderId, CancellationToken ct = default) =>
        db.Orders.AsNoTracking().Include(o => o.Lines.OrderBy(l => l.Sku)).SingleOrDefaultAsync(o => o.Id == orderId, ct);

    public async Task<bool> SetStatusAsync(Guid orderId, OrderStatus status, CancellationToken ct = default) =>
        await db.Orders.Where(o => o.Id == orderId).ExecuteUpdateAsync(s => s.SetProperty(o => o.Status, status), ct) == 1;

    /// <summary>Copies a past order's still-available products into the buyer's cart at today's prices.</summary>
    public async Task<int> ReorderAsync(Guid companyId, Guid userId, Guid orderId, CancellationToken ct = default)
    {
        var order = await GetForCompanyAsync(companyId, orderId, ct);
        if (order is null) return 0;
        var active = await db.Products.Where(p => p.IsActive).Select(p => p.Id).ToListAsync(ct);
        var added = 0;
        foreach (var line in order.Lines.Where(l => active.Contains(l.ProductId)))
        {
            await carts.AddAsync(userId, line.ProductId, line.Quantity, ct);
            added++;
        }
        return added;
    }

    /// <summary>
    /// Writes every order not yet sent to accounting as CSV, one row per line, and marks them exported.
    /// Cancelled orders are skipped. Returns the number of orders exported.
    /// </summary>
    public async Task<int> ExportNewAsync(TextWriter writer, CancellationToken ct = default)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var orders = await db.Orders.Include(o => o.Lines)
            .Where(o => o.ExportedAt == null && o.Status != OrderStatus.Cancelled)
            .OrderBy(o => o.Number).ToListAsync(ct);
        var accounts = await db.BuyerCompanies.ToDictionaryAsync(c => c.Id, c => c.AccountNumber, ct);

        await writer.WriteLineAsync("order_number,order_date,account_number,po_reference,delivery_address,sku,quantity,unit_price,line_net,order_net,order_vat,order_gross");
        var now = clock.GetUtcNow();
        foreach (var o in orders)
        {
            foreach (var l in o.Lines.OrderBy(l => l.Sku))
            {
                await writer.WriteLineAsync(string.Join(",",
                    o.Reference, o.PlacedAt.UtcDateTime.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                    Csv(accounts[o.CompanyId]), Csv(o.PoReference), Csv(o.DeliveryAddress), Csv(l.Sku),
                    l.Quantity.ToString(CultureInfo.InvariantCulture), Money(l.UnitPrice, 4), Money(l.LineNet),
                    Money(o.Net), Money(o.Vat), Money(o.Gross)));
            }
            o.ExportedAt = now;
        }
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return orders.Count;
    }

    private static string Money(decimal value, int decimals = 2) => value.ToString("F" + decimals, CultureInfo.InvariantCulture);

    private static string Csv(string? value)
    {
        if (string.IsNullOrEmpty(value)) return "";
        var v = value.Replace("\r", "").Replace("\n", ", ");
        // Neutralise spreadsheet formulas in fields a buyer can type.
        if (v[0] is '=' or '+' or '-' or '@') v = "'" + v;
        return v.IndexOfAny([',', '"']) >= 0 ? "\"" + v.Replace("\"", "\"\"") + "\"" : v;
    }
}
