using LoveB2B.Domain.Catalogue;
using LoveB2B.Infrastructure.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace LoveB2B.Web.Pages.Admin;

/// <summary>The whole product list as staff see it, including withdrawn lines. Changes come in through Import.</summary>
public class ProductsModel(LoveB2BDbContext db) : PageModel
{
    public const int PageSize = 50;

    [BindProperty(SupportsGet = true)] public string? Q { get; set; }
    [BindProperty(SupportsGet = true)] public bool OutOfStock { get; set; }
    [BindProperty(SupportsGet = true, Name = "p")] public int PageNumber { get; set; } = 1;

    public List<Product> Products { get; private set; } = [];
    public int Total { get; private set; }
    public int PageCount { get; private set; }

    public async Task OnGetAsync(CancellationToken ct)
    {
        var query = db.Products.AsNoTracking().Include(p => p.Category).AsQueryable();
        if (!string.IsNullOrWhiteSpace(Q))
        {
            var pattern = $"%{Q.Trim()}%";
            query = query.Where(p => EF.Functions.ILike(p.Sku, pattern) || EF.Functions.ILike(p.Name, pattern)
                                     || (p.Brand != null && EF.Functions.ILike(p.Brand, pattern)));
        }
        if (OutOfStock)
            query = query.Where(p => p.StockQuantity == 0);

        Total = await query.CountAsync(ct);
        PageCount = Math.Max(1, (int)Math.Ceiling(Total / (double)PageSize));
        PageNumber = Math.Clamp(PageNumber, 1, PageCount);
        Products = await query.OrderBy(p => p.Sku).Skip((PageNumber - 1) * PageSize).Take(PageSize).ToListAsync(ct);
    }

    public string Link(int page) => "/Admin/Products" + QueryString.Create(new Dictionary<string, string?>
    {
        ["q"] = string.IsNullOrWhiteSpace(Q) ? null : Q,
        ["outOfStock"] = OutOfStock ? "true" : null,
        ["p"] = page > 1 ? page.ToString() : null,
    }.Where(kv => kv.Value is not null));
}
