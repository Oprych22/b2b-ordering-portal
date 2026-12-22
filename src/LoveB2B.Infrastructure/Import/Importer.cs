using LoveB2B.Domain.Catalogue;
using LoveB2B.Domain.Customers;
using LoveB2B.Domain.Pricing;
using LoveB2B.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace LoveB2B.Infrastructure.Import;

/// <summary>
/// Imports catalogue, price and customer data from CSV. Rows are matched to existing records
/// by their business key and created or updated; records missing from the file are left alone.
/// Nothing is written on a dry run, or if any row has an error.
/// Run in this order: products, price lists, customers, client prices.
/// </summary>
public class Importer(LoveB2BDbContext db)
{
    public static readonly IReadOnlyDictionary<ImportKind, string[]> RequiredColumns = new Dictionary<ImportKind, string[]>
    {
        [ImportKind.Products] = ["sku", "name", "base_price"],
        [ImportKind.PriceLists] = ["price_list", "sku", "price"],
        [ImportKind.Customers] = ["account_number", "name"],
        [ImportKind.ClientPrices] = ["account_number", "sku", "price"],
    };

    public async Task<ImportReport> ImportAsync(ImportKind kind, TextReader csv, bool apply, CancellationToken ct = default)
    {
        var report = new ImportReport();
        var rows = CsvRows.Read(csv, RequiredColumns[kind], report);
        if (report.Errors.Count > 0)
            return report;

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        switch (kind)
        {
            case ImportKind.Products: await ProductsAsync(rows, report, ct); break;
            case ImportKind.PriceLists: await PriceListsAsync(rows, report, ct); break;
            case ImportKind.Customers: await CustomersAsync(rows, report, ct); break;
            case ImportKind.ClientPrices: await ClientPricesAsync(rows, report, ct); break;
        }

        if (apply && report.Errors.Count == 0)
        {
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            report.Applied = true;
        }
        db.ChangeTracker.Clear();
        return report;
    }

    private async Task ProductsAsync(List<CsvRow> rows, ImportReport report, CancellationToken ct)
    {
        var existing = await db.Products.ToDictionaryAsync(p => p.Sku, StringComparer.OrdinalIgnoreCase, ct);
        var categories = await db.Categories.ToListAsync(ct);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var row in rows)
        {
            var sku = row.Get("sku");
            var name = row.Get("name");
            var unit = row.Get("unit") is { Length: > 0 } u ? u : "each";
            if (!Require(row, report, ("sku", sku), ("name", name)) || !Unique(row, report, seen, sku, "SKU")) continue;
            if (!CsvRows.TryMoney(row.Get("base_price"), out var basePrice)) { report.Error(row.Line, $"base_price '{row.Get("base_price")}' is not a valid price."); continue; }
            if (!CsvRows.TryBool(row.Get("active"), true, out var active)) { report.Error(row.Line, $"active '{row.Get("active")}' should be yes or no."); continue; }

            int? stock = null;
            if (row.Get("stock") is { Length: > 0 } stockText)
            {
                if (!int.TryParse(stockText, System.Globalization.NumberStyles.AllowLeadingSign, System.Globalization.CultureInfo.InvariantCulture, out var s) || s < 0)
                { report.Error(row.Line, $"stock '{stockText}' should be a whole number of 0 or more."); continue; }
                stock = s;
            }
            var imageUrl = Optional(row, "image_url");
            if (imageUrl is not null && !(imageUrl.StartsWith("https://") || imageUrl.StartsWith("/")))
            { report.Error(row.Line, "image_url should start with https:// or /."); continue; }

            var category = CategoryFor(row.Get("category"), categories);
            var brand = Optional(row, "brand");
            var packSize = Optional(row, "pack_size");
            var description = Optional(row, "description");

            if (!existing.TryGetValue(sku, out var product))
            {
                product = new Product { Sku = sku, Name = name };
                existing[sku] = product;
                db.Products.Add(product);
                report.Created++;
            }
            else if (product.Name != name || product.Unit != unit || product.BasePrice != basePrice || product.IsActive != active
                     || product.CategoryId != category?.Id || product.Brand != brand || product.PackSize != packSize
                     || product.Description != description || product.ImageUrl != imageUrl || product.StockQuantity != stock)
                report.Updated++;
            else
            {
                report.Unchanged++;
                continue;
            }

            (product.Name, product.Unit, product.BasePrice, product.IsActive) = (name, unit, basePrice, active);
            (product.CategoryId, product.Brand, product.PackSize, product.Description, product.ImageUrl, product.StockQuantity) =
                (category?.Id, brand, packSize, description, imageUrl, stock);
        }
    }

    private static string? Optional(CsvRow row, string column) => row.Get(column) is { Length: > 0 } v ? v : null;

    /// <summary>Finds or creates the category for a path such as "Tape > Packing tape" (two levels at most).</summary>
    private Category? CategoryFor(string path, List<Category> categories)
    {
        var parts = path.Split('>', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Take(2).ToArray();
        Category? parent = null;
        foreach (var part in parts)
        {
            var match = categories.FirstOrDefault(c => c.ParentId == parent?.Id && string.Equals(c.Name, part, StringComparison.OrdinalIgnoreCase));
            if (match is null)
            {
                var slug = Category.ToSlug(parent is null ? part : $"{parent.Name} {part}");
                match = new Category { Name = part, Slug = slug, ParentId = parent?.Id, SortOrder = categories.Count };
                categories.Add(match);
                db.Categories.Add(match);
            }
            parent = match;
        }
        return parent;
    }

    private async Task PriceListsAsync(List<CsvRow> rows, ImportReport report, CancellationToken ct)
    {
        var products = await db.Products.ToDictionaryAsync(p => p.Sku, p => p.Id, StringComparer.OrdinalIgnoreCase, ct);
        var lists = await db.PriceLists.Include(l => l.Entries).ToDictionaryAsync(l => l.Name, StringComparer.OrdinalIgnoreCase, ct);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var row in rows)
        {
            var listName = row.Get("price_list");
            var sku = row.Get("sku");
            if (!Require(row, report, ("price_list", listName), ("sku", sku))) continue;
            if (!products.TryGetValue(sku, out var productId)) { report.Error(row.Line, $"Unknown SKU '{sku}'. Import products first."); continue; }
            if (!CsvRows.TryMoney(row.Get("price"), out var price)) { report.Error(row.Line, $"price '{row.Get("price")}' is not a valid price."); continue; }
            if (!CsvRows.TryQuantity(row.Get("min_qty"), out var minQty)) { report.Error(row.Line, $"min_qty '{row.Get("min_qty")}' should be a whole number of 1 or more."); continue; }
            if (!Unique(row, report, seen, $"{listName}|{sku}|{minQty}", "price list, SKU and min_qty")) continue;

            if (!lists.TryGetValue(listName, out var list))
            {
                list = new PriceList { Name = listName };
                lists[listName] = list;
                db.PriceLists.Add(list);
            }

            var entry = list.Entries.FirstOrDefault(e => e.ProductId == productId && e.MinQuantity == minQty);
            if (entry is null)
            {
                list.Entries.Add(new PriceListEntry { PriceListId = list.Id, ProductId = productId, MinQuantity = minQty, Price = price });
                report.Created++;
            }
            else if (entry.Price != price) { entry.Price = price; report.Updated++; }
            else report.Unchanged++;
        }
    }

    private async Task CustomersAsync(List<CsvRow> rows, ImportReport report, CancellationToken ct)
    {
        var lists = await db.PriceLists.ToDictionaryAsync(l => l.Name, l => l.Id, StringComparer.OrdinalIgnoreCase, ct);
        var existing = await db.BuyerCompanies.ToDictionaryAsync(c => c.AccountNumber, StringComparer.OrdinalIgnoreCase, ct);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var row in rows)
        {
            var account = row.Get("account_number");
            var name = row.Get("name");
            var listName = row.Get("price_list");
            if (!Require(row, report, ("account_number", account), ("name", name)) || !Unique(row, report, seen, account, "account number")) continue;

            Guid? listId = null;
            if (listName != "")
            {
                if (!lists.TryGetValue(listName, out var id)) { report.Error(row.Line, $"Unknown price list '{listName}'. Import price lists first."); continue; }
                listId = id;
            }

            decimal? creditLimit = null;
            if (row.Get("credit_limit") is { Length: > 0 } limitText)
            {
                if (!CsvRows.TryMoney(limitText, out var limit)) { report.Error(row.Line, $"credit_limit '{limitText}' is not a valid amount."); continue; }
                creditLimit = limit;
            }
            var balance = 0m;
            if (row.Get("account_balance") is { Length: > 0 } balanceText && !CsvRows.TrySignedMoney(balanceText, out balance))
            { report.Error(row.Line, $"account_balance '{balanceText}' is not a valid amount."); continue; }
            var address = row.Get("delivery_address") is { Length: > 0 } a ? a : null;

            if (!existing.TryGetValue(account, out var company))
            {
                db.BuyerCompanies.Add(new BuyerCompany
                {
                    AccountNumber = account, Name = name, PriceListId = listId,
                    CreditLimit = creditLimit, AccountBalance = balance, DeliveryAddress = address,
                });
                report.Created++;
            }
            else if (company.Name != name || company.PriceListId != listId || company.CreditLimit != creditLimit
                     || company.AccountBalance != balance || company.DeliveryAddress != address)
            {
                (company.Name, company.PriceListId, company.CreditLimit, company.AccountBalance, company.DeliveryAddress) =
                    (name, listId, creditLimit, balance, address);
                report.Updated++;
            }
            else report.Unchanged++;
        }
    }

    private async Task ClientPricesAsync(List<CsvRow> rows, ImportReport report, CancellationToken ct)
    {
        var products = await db.Products.ToDictionaryAsync(p => p.Sku, p => p.Id, StringComparer.OrdinalIgnoreCase, ct);
        var companies = await db.BuyerCompanies.ToDictionaryAsync(c => c.AccountNumber, c => c.Id, StringComparer.OrdinalIgnoreCase, ct);
        var existing = await db.ClientPrices.ToListAsync(ct);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var row in rows)
        {
            var account = row.Get("account_number");
            var sku = row.Get("sku");
            if (!Require(row, report, ("account_number", account), ("sku", sku))) continue;
            if (!companies.TryGetValue(account, out var companyId)) { report.Error(row.Line, $"Unknown account number '{account}'. Import customers first."); continue; }
            if (!products.TryGetValue(sku, out var productId)) { report.Error(row.Line, $"Unknown SKU '{sku}'. Import products first."); continue; }
            if (!CsvRows.TryMoney(row.Get("price"), out var price)) { report.Error(row.Line, $"price '{row.Get("price")}' is not a valid price."); continue; }
            if (!CsvRows.TryQuantity(row.Get("min_qty"), out var minQty)) { report.Error(row.Line, $"min_qty '{row.Get("min_qty")}' should be a whole number of 1 or more."); continue; }
            if (!CsvRows.TryDate(row.Get("valid_from"), out var from)) { report.Error(row.Line, $"valid_from '{row.Get("valid_from")}' should be a date like 2026-10-31."); continue; }
            if (!CsvRows.TryDate(row.Get("valid_to"), out var to)) { report.Error(row.Line, $"valid_to '{row.Get("valid_to")}' should be a date like 2026-10-31."); continue; }
            if (from > to) { report.Error(row.Line, "valid_from is after valid_to."); continue; }
            if (!Unique(row, report, seen, $"{account}|{sku}|{minQty}|{from}", "account, SKU, min_qty and valid_from")) continue;

            var current = existing.FirstOrDefault(p =>
                p.CompanyId == companyId && p.ProductId == productId && p.MinQuantity == minQty && p.ValidFrom == from);
            if (current is null)
            {
                db.ClientPrices.Add(new ClientPrice
                {
                    CompanyId = companyId, ProductId = productId, MinQuantity = minQty, Price = price,
                    ValidFrom = from, ValidTo = to, Source = PriceSource.Import,
                });
                report.Created++;
            }
            else if (current.Price != price || current.ValidTo != to)
            {
                (current.Price, current.ValidTo, current.Source) = (price, to, PriceSource.Import);
                report.Updated++;
            }
            else report.Unchanged++;
        }
    }

    private static bool Require(CsvRow row, ImportReport report, params (string Column, string Value)[] fields)
    {
        var blank = fields.Where(f => f.Value == "").Select(f => f.Column).ToList();
        if (blank.Count == 0) return true;
        report.Error(row.Line, $"Blank {string.Join(", ", blank)}.");
        return false;
    }

    private static bool Unique(CsvRow row, ImportReport report, HashSet<string> seen, string key, string what)
    {
        if (seen.Add(key)) return true;
        report.Error(row.Line, $"Duplicate {what} in this file.");
        return false;
    }
}
