using LoveB2B.Domain.Pricing;
using LoveB2B.Infrastructure.Import;
using Microsoft.EntityFrameworkCore;

namespace LoveB2B.Tests.Import;

public class ImporterTests(DatabaseFixture fixture) : IClassFixture<DatabaseFixture>
{
    private static readonly string Samples = Path.Combine(AppContext.BaseDirectory, "import-samples");

    private static Task<ImportReport> Run(Importer importer, ImportKind kind, string csv, bool apply = true) =>
        importer.ImportAsync(kind, new StringReader(csv), apply);

    private static Task<ImportReport> RunSample(Importer importer, ImportKind kind, string file) =>
        importer.ImportAsync(kind, new StreamReader(Path.Combine(Samples, file)), apply: true);

    [Fact]
    public async Task Dry_run_reports_changes_but_writes_nothing()
    {
        await using var db = await fixture.NewDatabaseAsync();
        var report = await Run(new Importer(db), ImportKind.Products, "sku,name,base_price\nA1,Tape,1.50\nA2,Glue,2.00", apply: false);

        Assert.Equal(2, report.Created);
        Assert.False(report.Applied);
        Assert.Equal(0, await db.Products.CountAsync());
    }

    [Fact]
    public async Task Sample_files_import_in_order_and_rerun_as_unchanged()
    {
        await using var db = await fixture.NewDatabaseAsync();
        var importer = new Importer(db);
        var steps = new[]
        {
            (ImportKind.Products, "products.csv", 3),
            (ImportKind.PriceLists, "price-lists.csv", 2),
            (ImportKind.Customers, "customers.csv", 2),
            (ImportKind.ClientPrices, "client-prices.csv", 3),
        };

        foreach (var (kind, file, rows) in steps)
        {
            var first = await RunSample(importer, kind, file);
            Assert.True(first.Applied, $"{file}: {string.Join("; ", first.Errors)}");
            Assert.Equal(rows, first.Created);
        }
        foreach (var (kind, file, rows) in steps)
            Assert.Equal(rows, (await RunSample(importer, kind, file)).Unchanged);

        var acme = await db.BuyerCompanies.Include(c => c.PriceList).SingleAsync(c => c.AccountNumber == "ACME01");
        Assert.Equal("Trade", acme.PriceList!.Name);
        var dated = await db.ClientPrices.SingleAsync(p => p.Price == 0.99m);
        Assert.Equal((new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31), PriceSource.Import), (dated.ValidFrom!.Value, dated.ValidTo!.Value, dated.Source));
    }

    [Fact]
    public async Task Changed_rows_are_updated_and_missing_rows_are_kept()
    {
        await using var db = await fixture.NewDatabaseAsync();
        var importer = new Importer(db);
        await Run(importer, ImportKind.Products, "sku,name,base_price\nA1,Tape,1.50\nA2,Glue,2.00");

        var report = await Run(importer, ImportKind.Products, "SKU,Name,Base Price\na1,Tape,1.65");

        Assert.Equal((0, 1, 0), (report.Created, report.Updated, report.Unchanged));
        Assert.Equal(1.65m, (await db.Products.SingleAsync(p => p.Sku == "A1")).BasePrice);
        Assert.True(await db.Products.AnyAsync(p => p.Sku == "A2"));
    }

    [Fact]
    public async Task One_bad_row_blocks_the_whole_file()
    {
        await using var db = await fixture.NewDatabaseAsync();
        var report = await Run(new Importer(db), ImportKind.Products,
            "sku,name,base_price,active\nA1,Tape,1.50,yes\nA2,Glue,two pounds,yes\nA1,Tape again,1.00,yes\nA3,,1.00,maybe");

        Assert.False(report.Applied);
        Assert.Equal(0, await db.Products.CountAsync());
        Assert.Equal([3, 4, 5], report.Errors.Select(e => e.Line));
        Assert.Contains("not a valid price", report.Errors[0].Message);
        Assert.Contains("Duplicate", report.Errors[1].Message);
        Assert.Contains("Blank name", report.Errors[2].Message);
    }

    [Fact]
    public async Task Missing_columns_are_reported_before_any_row()
    {
        await using var db = await fixture.NewDatabaseAsync();
        var report = await Run(new Importer(db), ImportKind.ClientPrices, "account_number,price\nX,1.00");

        Assert.Equal(new ImportError(1, "Missing column(s): sku."), Assert.Single(report.Errors));
    }

    [Fact]
    public async Task Unknown_references_point_to_the_import_order()
    {
        await using var db = await fixture.NewDatabaseAsync();
        var importer = new Importer(db);
        await Run(importer, ImportKind.Products, "sku,name,base_price\nA1,Tape,1.50");

        var customers = await Run(importer, ImportKind.Customers, "account_number,name,price_list\nC1,Customer,Nonexistent");
        var prices = await Run(importer, ImportKind.ClientPrices, "account_number,sku,price\nC1,A1,1.00\n");

        Assert.Contains("Import price lists first", Assert.Single(customers.Errors).Message);
        Assert.Contains("Import customers first", Assert.Single(prices.Errors).Message);
    }

    [Theory]
    [InlineData("1.50", true)]
    [InlineData("£1.50", true)]
    [InlineData("1,250.00", true)]
    [InlineData("-1", false)]
    [InlineData("1.23456", false)]
    [InlineData("", false)]
    public void Parses_money(string text, bool valid) => Assert.Equal(valid, CsvRows.TryMoney(text, out _));
}
