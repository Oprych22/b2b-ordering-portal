using LoveB2B.Infrastructure.Catalogue;
using LoveB2B.Web.Auth;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace LoveB2B.Web.Pages.Catalogue;

public class IndexModel(CatalogueQuery catalogue) : PageModel
{
    [BindProperty(SupportsGet = true)] public string? Category { get; set; }
    [BindProperty(SupportsGet = true)] public string? Q { get; set; }
    [BindProperty(SupportsGet = true)] public List<string> Brand { get; set; } = [];
    [BindProperty(SupportsGet = true)] public bool InStock { get; set; }
    [BindProperty(SupportsGet = true)] public CatalogueSort Sort { get; set; } = CatalogueSort.Section;
    [BindProperty(SupportsGet = true, Name = "p")] public int PageNumber { get; set; } = 1;

    public CatalogueResult Result { get; private set; } = null!;
    public bool CanSeePrices => User.GetBuyer().CanSeePrices;

    public async Task OnGetAsync(CancellationToken ct) =>
        Result = await catalogue.BrowseAsync(User.GetBuyer(), new CatalogueFilter(Category, Q, Brand, InStock, Sort, PageNumber), ct);

    /// <summary>The current filters as a query string, with some values replaced.</summary>
    public string Link(string? category = null, int? page = null, bool clearCategory = false)
    {
        var query = new List<KeyValuePair<string, string?>>();
        var cat = clearCategory ? null : category ?? Category;
        if (!string.IsNullOrEmpty(cat)) query.Add(new("category", cat));
        if (!string.IsNullOrWhiteSpace(Q)) query.Add(new("q", Q));
        if (category is null && !clearCategory) query.AddRange(Brand.Select(b => new KeyValuePair<string, string?>("brand", b)));
        if (InStock) query.Add(new("inStock", "true"));
        if (Sort != CatalogueSort.Section) query.Add(new("sort", Sort.ToString()));
        if (page is > 1) query.Add(new("p", page.ToString()));
        return "/Catalogue" + Microsoft.AspNetCore.Http.QueryString.Create(query);
    }
}
