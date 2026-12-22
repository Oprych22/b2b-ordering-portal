using LoveB2B.Domain.Catalogue;
using LoveB2B.Domain.Customers;
using LoveB2B.Domain.Ordering;
using LoveB2B.Domain.Pricing;
using LoveB2B.Infrastructure.Accounts;
using LoveB2B.Infrastructure.Data;
using LoveB2B.Infrastructure.Ordering;
using LoveB2B.Infrastructure.Pricing;
using LoveB2B.Tests.Import;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

namespace LoveB2B.Tests.Ordering;

public class OrderingTests(DatabaseFixture fixture) : IClassFixture<DatabaseFixture>
{
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 10, 12, 9, 0, 0, TimeSpan.Zero));

    /// <summary>A buyer on a price list with a quantity break, plus the services wired as in the app.</summary>
    private sealed class World
    {
        public required LoveB2BDbContext Db;
        public required CartService Cart;
        public required CheckoutService Checkout;
        public required OrderService Orders;
        public required AccountService Accounts;
        public required BuyerCompany Company;
        public required BuyerUser User;
        public required Product Tape;
        public BuyerContext Buyer => new(Company.Id, Company.PriceListId, User.CanSeePrices);
    }

    private async Task<World> SetUpAsync(decimal minimumOrder = 0, decimal? creditLimit = null, decimal balance = 0)
    {
        var db = await fixture.NewDatabaseAsync();
        var tape = new Product { Sku = "T1", Name = "Tape", BasePrice = 2.00m };
        var list = new PriceList { Name = "Trade" };
        list.Entries.Add(new PriceListEntry { ProductId = tape.Id, MinQuantity = 1, Price = 1.50m });
        list.Entries.Add(new PriceListEntry { ProductId = tape.Id, MinQuantity = 10, Price = 1.00m });
        var company = new BuyerCompany { AccountNumber = "C1", Name = "Customer", PriceListId = list.Id, CreditLimit = creditLimit, AccountBalance = balance };
        var user = new BuyerUser { CompanyId = company.Id, Email = "buyer@c1.test", PasswordHash = "x" };
        db.AddRange(tape, list, company, user);
        await db.SaveChangesAsync();

        var settings = Options.Create(new StoreSettings { MinimumOrderValue = minimumOrder, VatRate = 0.20m });
        var cart = new CartService(db, new PricingService(db, _clock), settings);
        return new World
        {
            Db = db, Cart = cart, Company = company, User = user, Tape = tape,
            Checkout = new CheckoutService(db, cart, settings, _clock),
            Orders = new OrderService(db, cart, _clock),
            Accounts = new AccountService(db, _clock),
        };
    }

    [Fact]
    public async Task Cart_applies_quantity_breaks_and_vat()
    {
        var w = await SetUpAsync();
        await w.Cart.AddAsync(w.User.Id, w.Tape.Id, 4);
        Assert.Equal(1.50m, (await w.Cart.GetAsync(w.Buyer, w.User.Id)).Lines[0].Price.Price);

        await w.Cart.AddAsync(w.User.Id, w.Tape.Id, 6);
        var cart = await w.Cart.GetAsync(w.Buyer, w.User.Id);

        Assert.Equal((10, 1.00m, 10.00m, 2.00m, 12.00m), (cart.Lines[0].Quantity, cart.Lines[0].Price.Price, cart.Net, cart.Vat, cart.Gross));
    }

    [Fact]
    public async Task Quick_order_parses_spreadsheet_lines_and_reports_bad_ones()
    {
        var w = await SetUpAsync();
        var lines = await w.Cart.ParseQuickOrderAsync(w.Buyer, "t1\t12\n\nNOPE, 3\nT1, many\nT1");

        Assert.Equal(4, lines.Count);
        Assert.Equal((1, "T1", 12, (decimal?)1.00m), (lines[0].LineNumber, lines[0].Sku, lines[0].Quantity, lines[0].Price?.Price));
        Assert.Contains("No product with SKU 'NOPE'", lines[1].Error);
        Assert.Contains("'many' is not a quantity", lines[2].Error);
        Assert.Equal(1, lines[3].Quantity);

        var rejected = await w.Cart.AddQuickOrderAsync(w.Buyer, w.User.Id, "T1, 3\nNOPE, 1");
        Assert.Single(rejected);
        Assert.Equal(3, (await w.Cart.GetAsync(w.Buyer, w.User.Id)).ItemCount);
    }

    [Fact]
    public async Task Checkout_enforces_the_minimum_order_value()
    {
        var w = await SetUpAsync(minimumOrder: 25m);
        await w.Cart.AddAsync(w.User.Id, w.Tape.Id, 10);

        var result = await w.Checkout.PlaceOrderAsync(w.Buyer, w.User.Id, new CheckoutRequest(null, "1 Road", null));

        Assert.False(result.Succeeded);
        Assert.Contains("minimum order is £25.00", Assert.Single(result.Problems));
        Assert.Equal(0, await w.Db.Orders.CountAsync());
    }

    [Fact]
    public async Task Checkout_blocks_orders_over_available_credit()
    {
        var w = await SetUpAsync(creditLimit: 100m, balance: 95m);
        await w.Cart.AddAsync(w.User.Id, w.Tape.Id, 10); // £12.00 gross, £5.00 available

        var result = await w.Checkout.PlaceOrderAsync(w.Buyer, w.User.Id, new CheckoutRequest(null, "1 Road", null));

        Assert.False(result.Succeeded);
        Assert.Contains("over your available credit of £5.00", Assert.Single(result.Problems));
    }

    [Fact]
    public async Task Placing_an_order_snapshots_prices_numbers_it_and_empties_the_cart()
    {
        var w = await SetUpAsync(minimumOrder: 5m, creditLimit: 1000m);
        await w.Cart.AddAsync(w.User.Id, w.Tape.Id, 12);

        var first = await w.Checkout.PlaceOrderAsync(w.Buyer, w.User.Id, new CheckoutRequest(" PO-77 ", "1 Road", ""));
        await w.Cart.AddAsync(w.User.Id, w.Tape.Id, 10);
        var second = await w.Checkout.PlaceOrderAsync(w.Buyer, w.User.Id, new CheckoutRequest(null, "1 Road", null));

        var order = first.Order!;
        Assert.Equal(("PO-77", (string?)null, 12.00m, 2.40m, 14.40m), (order.PoReference, order.Notes, order.Net, order.Vat, order.Gross));
        Assert.Equal((12, 1.00m, 12.00m), (order.Lines[0].Quantity, order.Lines[0].UnitPrice, order.Lines[0].LineNet));
        Assert.Equal(order.Number + 1, second.Order!.Number);
        Assert.Matches(@"^SO-\d{6}$", order.Reference);
        Assert.True((await w.Cart.GetAsync(w.Buyer, w.User.Id)).IsEmpty);

        // Later price changes do not touch the placed order.
        await w.Db.PriceListEntries.ExecuteUpdateAsync(s => s.SetProperty(e => e.Price, 9.99m));
        w.Db.ChangeTracker.Clear();
        Assert.Equal(1.00m, (await w.Orders.GetAsync(order.Id))!.Lines[0].UnitPrice);
    }

    [Fact]
    public async Task Export_sends_each_order_once_and_skips_cancelled()
    {
        var w = await SetUpAsync();
        foreach (var po in new[] { "A,1", "=cmd" })
        {
            await w.Cart.AddAsync(w.User.Id, w.Tape.Id, 2);
            await w.Checkout.PlaceOrderAsync(w.Buyer, w.User.Id, new CheckoutRequest(po, "1 Road", null));
        }
        await w.Cart.AddAsync(w.User.Id, w.Tape.Id, 1);
        var cancelled = (await w.Checkout.PlaceOrderAsync(w.Buyer, w.User.Id, new CheckoutRequest(null, "1 Road", null))).Order!;
        await w.Orders.SetStatusAsync(cancelled.Id, OrderStatus.Cancelled);

        var csv = new StringWriter();
        Assert.Equal(2, await w.Orders.ExportNewAsync(csv));
        var rows = csv.ToString().Trim().Split('\n');
        Assert.Equal(3, rows.Length);
        Assert.StartsWith("order_number,order_date,account_number", rows[0]);
        Assert.Contains("\"A,1\"", rows[1]);
        Assert.Contains(",'=cmd,", rows[2]);

        Assert.Equal(0, await w.Orders.ExportNewAsync(new StringWriter()));
    }

    [Fact]
    public async Task Reorder_copies_lines_for_the_own_company_only()
    {
        var w = await SetUpAsync();
        await w.Cart.AddAsync(w.User.Id, w.Tape.Id, 5);
        var order = (await w.Checkout.PlaceOrderAsync(w.Buyer, w.User.Id, new CheckoutRequest(null, "1 Road", null))).Order!;

        Assert.Equal(0, await w.Orders.ReorderAsync(Guid.NewGuid(), w.User.Id, order.Id));
        Assert.Equal(1, await w.Orders.ReorderAsync(w.Company.Id, w.User.Id, order.Id));
        Assert.Equal(5, (await w.Cart.GetAsync(w.Buyer, w.User.Id)).ItemCount);
    }

    [Fact]
    public async Task Invite_tokens_work_once_and_expire()
    {
        var w = await SetUpAsync();
        var invite = (await w.Accounts.InviteBuyerAsync(w.Company.Id, " New.Buyer@C1.test "))!;
        Assert.Equal("new.buyer@c1.test", invite.User.Email);
        Assert.Null(await w.Accounts.VerifyBuyerAsync("new.buyer@c1.test", "anything-at-all"));

        Assert.Null(await w.Accounts.AcceptInviteAsync(invite.Token, "short"));
        Assert.NotNull(await w.Accounts.AcceptInviteAsync(invite.Token, "a-long-password"));
        Assert.Null(await w.Accounts.AcceptInviteAsync(invite.Token, "a-long-password"));
        Assert.NotNull(await w.Accounts.VerifyBuyerAsync("NEW.BUYER@c1.test", "a-long-password"));

        var late = (await w.Accounts.InviteBuyerAsync(w.Company.Id, "late@c1.test"))!;
        _clock.Advance(AccountService.InviteLifetime + TimeSpan.FromMinutes(1));
        Assert.Null(await w.Accounts.FindInviteAsync(late.Token));
    }

    [Fact]
    public async Task An_email_cannot_be_invited_to_a_second_company()
    {
        var w = await SetUpAsync();
        var other = new BuyerCompany { AccountNumber = "C2", Name = "Other" };
        w.Db.BuyerCompanies.Add(other);
        await w.Db.SaveChangesAsync();

        Assert.Null(await w.Accounts.InviteBuyerAsync(other.Id, w.User.Email));
    }
}
