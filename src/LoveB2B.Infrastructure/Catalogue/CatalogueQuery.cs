using LoveB2B.Domain.Catalogue;
using LoveB2B.Domain.Pricing;
using LoveB2B.Infrastructure.Data;
using LoveB2B.Infrastructure.Pricing;
using Microsoft.EntityFrameworkCore;

namespace LoveB2B.Infrastructure.Catalogue;

public sealed record CatalogueItem(
    Guid ProductId, string Sku, string Name, string Unit, string? PackSize, string? Brand,
    string? ImageUrl, string? CategorySlug, string? SectionSlug, int? StockQuantity, ResolvedPrice? Price)
{
    public bool OutOfStock => StockQuantity == 0;
}

public enum CatalogueSort { Section, Name, PriceLowHigh, PriceHighLow, Code }

public sealed record CatalogueFilter(
    string? Category = null, string? Search = null, IReadOnlyCollection<string>? Brands = null,
    bool InStockOnly = false, CatalogueSort Sort = CatalogueSort.Section, int Page = 1);

public sealed record CategoryCount(string Slug, string Name, int Count, IReadOnlyList<CategoryCount> Children);

public sealed record CatalogueResult(
    IReadOnlyList<CatalogueItem> Items, int Total, int Page, int PageCount,
    IReadOnlyList<CategoryCount> Categories, IReadOnlyList<(string Brand, int Count)> Brands, Category? Current);

public sealed record ProductPage(CatalogueItem Item, string? Description, Category? Category, Category? Parent, IReadOnlyList<PriceBreak> Breaks);

/// <summary>Reads the catalogue for one signed-in buyer, priced at that buyer's prices only.</summary>
public class CatalogueQuery(LoveB2BDbContext db, PricingService pricing)
{
    public const int PageSize = 24;

    /// <summary>Price sorting resolves every matching product's price, so it is capped for very large result sets.</summary>
    private const int PriceSortLimit = 5000;

    public async Task<CatalogueResult> BrowseAsync(BuyerContext buyer, CatalogueFilter filter, CancellationToken ct = default)
    {
        var categories = await db.Categories.AsNoTracking().OrderBy(c => c.SortOrder).ThenBy(c => c.Name).ToListAsync(ct);
        var current = filter.Category is { Length: > 0 } slug ? categories.FirstOrDefault(c => c.Slug == slug) : null;

        // Search applies everywhere; the category narrows brands and results but not the category counts.
        var searched = db.Products.AsNoTracking().Where(p => p.IsActive);
        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            var pattern = $"%{filter.Search.Trim()}%";
            searched = searched.Where(p => EF.Functions.ILike(p.Name, pattern) || EF.Functions.ILike(p.Sku, pattern)
                                           || (p.Brand != null && EF.Functions.ILike(p.Brand, pattern)));
        }
        if (filter.InStockOnly)
            searched = searched.Where(p => p.StockQuantity == null || p.StockQuantity > 0);

        var countsByCategory = await searched.GroupBy(p => p.CategoryId).Select(g => new { g.Key, Count = g.Count() }).ToListAsync(ct);
        var categoryTree = BuildTree(categories, countsByCategory.ToDictionary(c => c.Key ?? Guid.Empty, c => c.Count));

        var inCategory = searched;
        if (current is not null)
        {
            var ids = categories.Where(c => c.Id == current.Id || c.ParentId == current.Id).Select(c => (Guid?)c.Id).ToList();
            inCategory = inCategory.Where(p => ids.Contains(p.CategoryId));
        }

        var brands = (await inCategory.Where(p => p.Brand != null).GroupBy(p => p.Brand!)
                .Select(g => new { Brand = g.Key, Count = g.Count() }).OrderBy(b => b.Brand).ToListAsync(ct))
            .Select(b => (b.Brand, b.Count)).ToList();

        var results = inCategory;
        if (filter.Brands is { Count: > 0 } wanted)
            results = results.Where(p => p.Brand != null && wanted.Contains(p.Brand));

        var total = await results.CountAsync(ct);
        var pageCount = Math.Max(1, (int)Math.Ceiling(total / (double)PageSize));
        var page = Math.Clamp(filter.Page, 1, pageCount);

        var byPrice = filter.Sort is CatalogueSort.PriceLowHigh or CatalogueSort.PriceHighLow && buyer.CanSeePrices && total <= PriceSortLimit;
        List<Product> pageProducts;
        Dictionary<Guid, ResolvedPrice> prices;
        if (byPrice)
        {
            // Sorted on the caller's own resolved prices, never on base prices or anyone else's.
            var all = await results.Include(p => p.Category).ToListAsync(ct);
            prices = await pricing.ResolveAsync(buyer, all.Select(p => new PriceRequest(p.Id, p.BasePrice, 1)).ToList(), ct);
            var ordered = filter.Sort == CatalogueSort.PriceLowHigh
                ? all.OrderBy(p => prices[p.Id].Price).ThenBy(p => p.Name)
                : all.OrderByDescending(p => prices[p.Id].Price).ThenBy(p => p.Name);
            pageProducts = ordered.Skip((page - 1) * PageSize).Take(PageSize).ToList();
        }
        else
        {
            var ordered = filter.Sort switch
            {
                CatalogueSort.Code => results.OrderBy(p => p.Sku),
                CatalogueSort.Name => results.OrderBy(p => p.Name).ThenBy(p => p.Sku),
                // Catalogue order: sections and subsections as the wholesaler arranged them.
                _ => results.OrderBy(p => p.Category == null ? int.MaxValue : p.Category.SortOrder).ThenBy(p => p.Name).ThenBy(p => p.Sku),
            };
            pageProducts = await ordered.Include(p => p.Category).Skip((page - 1) * PageSize).Take(PageSize).ToListAsync(ct);
            prices = buyer.CanSeePrices
                ? await pricing.ResolveAsync(buyer, pageProducts.Select(p => new PriceRequest(p.Id, p.BasePrice, 1)).ToList(), ct)
                : [];
        }

        var sections = categories.ToDictionary(c => c.Id, c => c.ParentId is { } pid ? categories.First(x => x.Id == pid).Slug : c.Slug);
        var items = pageProducts.Select(p => ToItem(p, p.CategoryId is { } cid ? sections.GetValueOrDefault(cid) : null,
            buyer.CanSeePrices ? prices[p.Id] : null)).ToList();
        return new CatalogueResult(items, total, page, pageCount, categoryTree, brands, current);
    }

    /// <summary>Quick lookups for the order pad: products whose code or name starts with or contains the text.</summary>
    public async Task<IReadOnlyList<(string Sku, string Name)>> SuggestAsync(string term, CancellationToken ct = default)
    {
        term = term.Trim();
        if (term.Length < 2) return [];
        var pattern = $"%{term}%";
        var rows = await db.Products.AsNoTracking().Where(p => p.IsActive && (EF.Functions.ILike(p.Sku, pattern) || EF.Functions.ILike(p.Name, pattern)))
            .OrderBy(p => !EF.Functions.ILike(p.Sku, term + "%")).ThenBy(p => p.Sku).Take(12)
            .Select(p => new { p.Sku, p.Name }).ToListAsync(ct);
        return rows.Select(r => (r.Sku, r.Name)).ToList();
    }

    public async Task<ProductPage?> ProductAsync(BuyerContext buyer, string sku, CancellationToken ct = default)
    {
        var product = await db.Products.AsNoTracking().Include(p => p.Category)
            .SingleOrDefaultAsync(p => p.IsActive && p.Sku == sku, ct);
        if (product is null) return null;

        var parent = product.Category?.ParentId is { } parentId ? await db.Categories.FindAsync([parentId], ct) : null;
        var section = (parent ?? product.Category)?.Slug;
        if (!buyer.CanSeePrices)
            return new ProductPage(ToItem(product, section, null), product.Description, product.Category, parent, []);

        var breaks = await pricing.BreaksAsync(buyer, product.Id, product.BasePrice, ct);
        var price = (await pricing.ResolveAsync(buyer, [new PriceRequest(product.Id, product.BasePrice, 1)], ct))[product.Id];
        return new ProductPage(ToItem(product, section, price), product.Description, product.Category, parent, breaks);
    }

    private static CatalogueItem ToItem(Product p, string? section, ResolvedPrice? price) =>
        new(p.Id, p.Sku, p.Name, p.Unit, p.PackSize, p.Brand, p.ImageUrl, p.Category?.Slug, section, p.StockQuantity, price);

    private static List<CategoryCount> BuildTree(List<Category> all, Dictionary<Guid, int> counts)
    {
        CategoryCount Node(Category c)
        {
            var children = all.Where(x => x.ParentId == c.Id).Select(Node).Where(x => x.Count > 0).ToList();
            return new CategoryCount(c.Slug, c.Name, counts.GetValueOrDefault(c.Id) + children.Sum(x => x.Count), children);
        }
        return all.Where(c => c.ParentId is null).Select(Node).Where(n => n.Count > 0).ToList();
    }
}
