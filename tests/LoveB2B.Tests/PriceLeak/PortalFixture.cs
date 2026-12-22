using LoveB2B.Domain.Catalogue;
using LoveB2B.Domain.Customers;
using LoveB2B.Domain.Ordering;
using LoveB2B.Domain.Pricing;
using LoveB2B.Domain.Staff;
using LoveB2B.Infrastructure.Data;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Testcontainers.PostgreSql;

namespace LoveB2B.Tests.PriceLeak;

/// <summary>
/// One client deployment against a throwaway Postgres, seeded with two buyer companies whose
/// prices are distinctive enough to search for in any response, an order and a cart for each,
/// and a staff user.
/// </summary>
public sealed class PortalFixture : IAsyncLifetime
{
    public const string Password = "test-password";
    public const string AcmeEmail = "a@acme.test";
    public const string BrickEmail = "b@brick.test";
    public const string PickerEmail = "picker@acme.test";
    public const string StaffEmail = "staff@wholesaler.test";

    // Prices only Acme may see, and prices only Brick may see (unit prices and order totals).
    public static readonly string[] AcmeOnly = ["4.27", "42.70", "3.99"];
    public static readonly string[] BrickOnly = ["8.63", "6.19", "86.30"];

    public Guid AcmeOrderId { get; private set; }
    public Guid BrickOrderId { get; private set; }
    public Guid AcmeId { get; private set; }
    public Guid BrickId { get; private set; }

    private readonly PostgreSqlContainer _db = new PostgreSqlBuilder("postgres:17").Build();
    public WebApplicationFactory<Program> Factory { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        await _db.StartAsync();
        Factory = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            b.UseEnvironment("Testing");
            b.UseSetting("ConnectionStrings:Default", _db.GetConnectionString());
            b.UseSetting("Seed:Demo", "false");
            b.UseSetting("Email:SmtpHost", "");
        });
        _ = Factory.Server; // starts the app, which applies migrations

        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LoveB2BDbContext>();

        var tape = new Category { Name = "Tape", Slug = "tape" };
        db.Categories.Add(tape);
        var shared = new Product { Sku = "SHARED-1", Name = "Shared tape", BasePrice = 5.00m, CategoryId = tape.Id, Brand = "Hallam", StockQuantity = 10 };
        var brickDeal = new Product { Sku = "BRICK-1", Name = "Brick special tape", BasePrice = 5.00m, CategoryId = tape.Id };
        db.Products.AddRange(shared, brickDeal);

        var acme = new BuyerCompany { AccountNumber = "A1", Name = "Acme", DeliveryAddress = "Acme Yard" };
        var brick = new BuyerCompany { AccountNumber = "B1", Name = "Brick", DeliveryAddress = "Brick Yard" };
        db.BuyerCompanies.AddRange(acme, brick);
        (AcmeId, BrickId) = (acme.Id, brick.Id);

        db.ClientPrices.AddRange(
            new ClientPrice { CompanyId = acme.Id, ProductId = shared.Id, Price = 4.27m },
            new ClientPrice { CompanyId = acme.Id, ProductId = shared.Id, MinQuantity = 50, Price = 3.99m },
            new ClientPrice { CompanyId = brick.Id, ProductId = shared.Id, Price = 8.63m },
            new ClientPrice { CompanyId = brick.Id, ProductId = brickDeal.Id, Price = 6.19m });

        var hasher = new PasswordHasher<BuyerUser>();
        var users = new Dictionary<string, BuyerUser>();
        foreach (var (company, email, canSee) in new[] { (acme, AcmeEmail, true), (brick, BrickEmail, true), (acme, PickerEmail, false) })
        {
            var user = new BuyerUser { CompanyId = company.Id, Email = email, CanSeePrices = canSee };
            user.PasswordHash = hasher.HashPassword(user, Password);
            db.BuyerUsers.Add(user);
            users[email] = user;
        }

        var staff = new StaffUser { Email = StaffEmail };
        staff.PasswordHash = new PasswordHasher<StaffUser>().HashPassword(staff, Password);
        db.StaffUsers.Add(staff);

        // Each buyer has the shared product in their cart and one past order of 10 of it.
        db.CartItems.AddRange(
            new CartItem { BuyerUserId = users[AcmeEmail].Id, ProductId = shared.Id, Quantity = 1 },
            new CartItem { BuyerUserId = users[PickerEmail].Id, ProductId = shared.Id, Quantity = 1 },
            new CartItem { BuyerUserId = users[BrickEmail].Id, ProductId = brickDeal.Id, Quantity = 1 });
        var acmeOrder = Order(acme, users[AcmeEmail], shared, 4.27m);
        var brickOrder = Order(brick, users[BrickEmail], shared, 8.63m);
        db.Orders.AddRange(acmeOrder, brickOrder);
        (AcmeOrderId, BrickOrderId) = (acmeOrder.Id, brickOrder.Id);

        await db.SaveChangesAsync();
    }

    private static Order Order(BuyerCompany company, BuyerUser user, Product product, decimal unit) => new()
    {
        CompanyId = company.Id, PlacedByUserId = user.Id, PlacedAt = DateTimeOffset.UtcNow,
        DeliveryAddress = company.DeliveryAddress!, Net = unit * 10, Vat = unit * 2, Gross = unit * 12,
        Lines = [new OrderLine { ProductId = product.Id, Sku = product.Sku, Name = product.Name, Quantity = 10, UnitPrice = unit, LineNet = unit * 10 }],
    };

    public async Task DisposeAsync()
    {
        await Factory.DisposeAsync();
        await _db.DisposeAsync();
    }
}
