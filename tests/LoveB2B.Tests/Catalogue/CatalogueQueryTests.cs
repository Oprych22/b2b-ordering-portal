using LoveB2B.Domain.Catalogue;
using LoveB2B.Domain.Customers;
using LoveB2B.Domain.Pricing;
using LoveB2B.Infrastructure.Catalogue;
using LoveB2B.Infrastructure.Data;
using LoveB2B.Infrastructure.Import;
using LoveB2B.Infrastructure.Pricing;
using LoveB2B.Tests.Import;
using Microsoft.EntityFrameworkCore;

namespace LoveB2B.Tests.Catalogue;

public class CatalogueQueryTests(DatabaseFixture fixture) : IClassFixture<DatabaseFixture>
{
    /// <summary>The demo catalogue with two buyers: one on the Trade list, one with a single cheap client price.</summary>
    private async Task<(LoveB2BDbContext Db, CatalogueQuery Query, BuyerContext Trade, BuyerContext Cheap)> SetUpAsync()
    {
        var db = await fixture.NewDatabaseAsync();
        await DemoSeeder.SeedAsync(db);
        var acme = await db.BuyerCompanies.SingleAsync(c => c.AccountNumber == "ACME01");
        var brick = await db.BuyerCompanies.SingleAsync(c => c.AccountNumber == "BRICK01");
        var query = new CatalogueQuery(db, new PricingService(db, TimeProvider.System));
        return (db, query, new BuyerContext(acme.Id, acme.PriceListId, true), new BuyerContext(brick.Id, brick.PriceListId, true));
    }

    [Fact]
    public void Demo_catalogue_is_a_full_range_with_unique_codes()
    {
        var (categories, products) = DemoCatalogue.Build();
        Assert.InRange(products.Count, 100, 200);
        Assert.Equal(products.Count, products.Select(p => p.Sku).Distinct().Count());
        Assert.Equal(8, categories.Count(c => c.ParentId is null));
        Assert.Equal(categories.Count, categories.Select(c => c.Slug).Distinct().Count());
        Assert.All(new[] { "PT-48-66", "KR-50-50", "MK-25-50" }, sku => Assert.Contains(products, p => p.Sku == sku));
        Assert.Contains(products, p => p.StockQuantity == 0);
    }

    [Fact]
    public async Task Browsing_pages_counts_sections_and_filters_by_brand_and_stock()
    {
        var (db, query, trade, _) = await SetUpAsync();
        var total = await db.Products.CountAsync();

        var all = await query.BrowseAsync(trade, new CatalogueFilter());
        Assert.Equal(total, all.Total);
        Assert.Equal(CatalogueQuery.PageSize, all.Items.Count);
        Assert.Equal(total, all.Categories.Sum(c => c.Count));

        var last = await query.BrowseAsync(trade, new CatalogueFilter(Page: 999));
        Assert.Equal(all.PageCount, last.Page);

        var tape = await query.BrowseAsync(trade, new CatalogueFilter(Category: "packing-tape"));
        Assert.All(tape.Items, i => Assert.Equal("packing-tape", i.SectionSlug));
        Assert.Contains(tape.Brands, b => b.Brand == "Linwood");

        var linwood = await query.BrowseAsync(trade, new CatalogueFilter(Category: "packing-tape", Brands: ["Linwood"]));
        Assert.All(linwood.Items, i => Assert.Equal("Linwood", i.Brand));

        var inStock = await query.BrowseAsync(trade, new CatalogueFilter(InStockOnly: true));
        Assert.True(inStock.Total < total);

        var search = await query.BrowseAsync(trade, new CatalogueFilter(Search: "kr-50"));
        Assert.Equal("KR-50-50", Assert.Single(search.Items).Sku);
    }

    [Fact]
    public async Task Price_sorting_uses_each_buyers_own_prices()
    {
        var (db, query, trade, cheap) = await SetUpAsync();
        var masking = await db.Products.SingleAsync(p => p.Sku == "MK-38-50");
        db.ClientPrices.Add(new ClientPrice { CompanyId = cheap.CompanyId, ProductId = masking.Id, Price = 0.01m });
        await db.SaveChangesAsync();

        var forCheap = await query.BrowseAsync(cheap, new CatalogueFilter(Category: "specialist-tape", Sort: CatalogueSort.PriceLowHigh));
        var forTrade = await query.BrowseAsync(trade, new CatalogueFilter(Category: "specialist-tape", Sort: CatalogueSort.PriceLowHigh));

        Assert.Equal("MK-38-50", forCheap.Items[0].Sku);
        Assert.NotEqual("MK-38-50", forTrade.Items[0].Sku);
        Assert.Equal(forTrade.Items.Select(i => i.Price!.Price).Order(), forTrade.Items.Select(i => i.Price!.Price));
    }

    [Fact]
    public async Task Product_page_lists_the_buyers_quantity_breaks()
    {
        var (_, query, trade, cheap) = await SetUpAsync();

        var forTrade = (await query.ProductAsync(trade, "PT-48-66"))!;
        Assert.Equal([new PriceBreak(1, 1.75m), new PriceBreak(36, 1.55m)], forTrade.Breaks);
        Assert.Equal("Packing tape", forTrade.Parent!.Name);

        var forCheap = (await query.ProductAsync(cheap, "PT-48-66"))!;
        Assert.Equal([new PriceBreak(1, 1.95m)], forCheap.Breaks);
        Assert.Null(await query.ProductAsync(trade, "NOPE"));
    }

    [Fact]
    public async Task Product_import_creates_categories_from_paths()
    {
        var db = await fixture.NewDatabaseAsync();
        var report = await new Importer(db).ImportAsync(ImportKind.Products, new StringReader(
            "sku,name,base_price,category,brand,pack_size,stock,image_url\n" +
            "A1,Tape,1.50,Tape > Packing tape,Hallam,Box of 36,120,https://example.com/a1.jpg\n" +
            "A2,Glue,2.00,Tape > Packing tape,,,0,\n" +
            "A3,Box,0.50,Boxes,,,,\n" +
            "A4,Bad,1.00,,,,-3,\n" +
            "A5,Bad,1.00,,,,,ftp://x\n"), apply: false);
        Assert.Equal([5, 6], report.Errors.Select(e => e.Line));

        report = await new Importer(db).ImportAsync(ImportKind.Products, new StringReader(
            "sku,name,base_price,category,brand,pack_size,stock\nA1,Tape,1.50,Tape > Packing tape,Hallam,Box of 36,120\nA2,Glue,2.00,tape > packing tape,,,0\nA3,Box,0.50,Boxes,,,"), apply: true);
        Assert.True(report.Applied);
        Assert.Equal(["Boxes", "Packing tape", "Tape"], (await db.Categories.Select(c => c.Name).ToListAsync()).Order());
        var a1 = await db.Products.Include(p => p.Category).SingleAsync(p => p.Sku == "A1");
        Assert.Equal(("Packing tape", "tape-packing-tape", "Hallam", "Box of 36", (int?)120), (a1.Category!.Name, a1.Category.Slug, a1.Brand, a1.PackSize, a1.StockQuantity));
        Assert.Equal(a1.CategoryId, (await db.Products.SingleAsync(p => p.Sku == "A2")).CategoryId);
    }
}
