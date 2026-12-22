using LoveB2B.Domain.Customers;
using LoveB2B.Domain.Pricing;
using LoveB2B.Infrastructure.Catalogue;
using LoveB2B.Infrastructure.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace LoveB2B.Web.Pages.Admin;

/// <summary>
/// Read-only view of the price book priced for one customer, so staff can check what a buyer sees
/// without signing in as them. Uses the same catalogue query as the buyer's own page.
/// </summary>
public class CustomerPreviewModel(CatalogueQuery catalogue, LoveB2BDbContext db) : PageModel
{
    [BindProperty(SupportsGet = true)] public string? Q { get; set; }
    [BindProperty(SupportsGet = true)] public string? Category { get; set; }
    [BindProperty(SupportsGet = true, Name = "p")] public int PageNumber { get; set; } = 1;

    public BuyerCompany Company { get; private set; } = null!;
    public CatalogueResult Result { get; private set; } = null!;

    public async Task<IActionResult> OnGetAsync(Guid id, CancellationToken ct)
    {
        if (await db.BuyerCompanies.AsNoTracking().Include(c => c.PriceList).SingleOrDefaultAsync(c => c.Id == id, ct) is not { } company)
            return NotFound();
        Company = company;
        Result = await catalogue.BrowseAsync(new BuyerContext(company.Id, company.PriceListId, CanSeePrices: true),
            new CatalogueFilter(Category, Q, Page: PageNumber), ct);
        return Page();
    }

    public string Link(int page) => $"/Admin/Customer/{Company.Id}/Preview" + QueryString.Create(new Dictionary<string, string?>
    {
        ["q"] = string.IsNullOrWhiteSpace(Q) ? null : Q,
        ["category"] = string.IsNullOrWhiteSpace(Category) ? null : Category,
        ["p"] = page > 1 ? page.ToString() : null,
    }.Where(kv => kv.Value is not null));

    public static string Origin(PriceOrigin origin) => origin switch
    {
        PriceOrigin.ClientPrice => "Their own price",
        PriceOrigin.PriceList => "Price list",
        _ => "Base price",
    };
}
