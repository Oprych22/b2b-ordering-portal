using LoveB2B.Infrastructure.Catalogue;
using LoveB2B.Web.Auth;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace LoveB2B.Web.Pages.Catalogue;

public class ProductModel(CatalogueQuery catalogue) : PageModel
{
    public ProductPage Product { get; private set; } = null!;
    public bool CanSeePrices => User.GetBuyer().CanSeePrices;

    public async Task<IActionResult> OnGetAsync(string sku, CancellationToken ct)
    {
        var product = await catalogue.ProductAsync(User.GetBuyer(), sku, ct);
        if (product is null) return NotFound();
        Product = product;
        return Page();
    }
}
