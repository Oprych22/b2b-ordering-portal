using LoveB2B.Domain.Catalogue;
using LoveB2B.Domain.Customers;
using LoveB2B.Domain.Pricing;
using LoveB2B.Domain.Staff;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace LoveB2B.Infrastructure.Data;

/// <summary>
/// Seeds a demo: the DemoCatalogue (about 120 products), two clients on different prices and credit positions,
/// one buyer each and a staff user. Runs once on an empty database.
/// </summary>
public static class DemoSeeder
{
    public const string DemoPassword = "demo-password";

    public static async Task SeedAsync(LoveB2BDbContext db, CancellationToken ct = default)
    {
        if (await db.Products.AnyAsync(ct))
            return;

        var (categories, products) = DemoCatalogue.Build();
        db.Categories.AddRange(categories);
        db.Products.AddRange(products);
        var bySku = products.ToDictionary(p => p.Sku);
        var (tape, kraft, masking) = (bySku["PT-48-66"], bySku["KR-50-50"], bySku["MK-25-50"]);

        // Trade price list: 10% off everything, and a further break at 36 rolls on packing tape.
        var trade = new PriceList { Name = "Trade" };
        foreach (var p in products)
            trade.Entries.Add(new PriceListEntry { ProductId = p.Id, Price = Math.Round(p.BasePrice * 0.9m, 2) });
        foreach (var p in products.Where(p => p.Sku.StartsWith("PT")))
            trade.Entries.Add(new PriceListEntry { ProductId = p.Id, MinQuantity = 36, Price = Math.Round(p.BasePrice * 0.8m, 2) });
        trade.Entries.Single(e => e.ProductId == tape.Id && e.MinQuantity == 1).Price = 1.75m;
        trade.Entries.Single(e => e.ProductId == tape.Id && e.MinQuantity == 36).Price = 1.55m;
        db.PriceLists.Add(trade);

        var acme = new BuyerCompany
        {
            AccountNumber = "ACME01", Name = "Acme Packaging", PriceListId = trade.Id,
            CreditLimit = 500m, AccountBalance = 120m, DeliveryAddress = "Unit 4, Mill Lane\nBromley BR1 1AA",
        };
        // Close to its credit limit, so the credit check is easy to demonstrate.
        var brick = new BuyerCompany
        {
            AccountNumber = "BRICK01", Name = "Brick & Co Removals",
            CreditLimit = 100m, AccountBalance = 95m, DeliveryAddress = "2 Station Road\nOrpington BR6 0AB",
        };
        db.BuyerCompanies.AddRange(acme, brick);

        db.ClientPrices.Add(new ClientPrice { CompanyId = acme.Id, ProductId = kraft.Id, Price = 2.95m });
        db.ClientPrices.Add(new ClientPrice { CompanyId = brick.Id, ProductId = kraft.Id, Price = 3.10m });
        db.ClientPrices.Add(new ClientPrice { CompanyId = brick.Id, ProductId = masking.Id, Price = 0.99m });

        var hasher = new PasswordHasher<BuyerUser>();
        foreach (var (company, email) in new[] { (acme, "buyer@acme.test"), (brick, "buyer@brick.test") })
        {
            var user = new BuyerUser { CompanyId = company.Id, Email = email };
            user.PasswordHash = hasher.HashPassword(user, DemoPassword);
            db.BuyerUsers.Add(user);
        }

        var staff = new StaffUser { Email = "admin@demo.test" };
        staff.PasswordHash = new PasswordHasher<StaffUser>().HashPassword(staff, DemoPassword);
        db.StaffUsers.Add(staff);

        await db.SaveChangesAsync(ct);
    }
}
