using LoveB2B.Domain.Catalogue;
using LoveB2B.Domain.Customers;
using LoveB2B.Domain.Pricing;
using LoveB2B.Infrastructure.Accounts;
using LoveB2B.Infrastructure.Audit;
using LoveB2B.Infrastructure.Customers;
using LoveB2B.Infrastructure.Data;
using LoveB2B.Tests.Import;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Time.Testing;

namespace LoveB2B.Tests.Customers;

public class CustomerAdminTests(DatabaseFixture fixture) : IClassFixture<DatabaseFixture>
{
    private const string Staff = "staff@wholesaler.test";
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 10, 19, 9, 0, 0, TimeSpan.Zero));

    private sealed record World(LoveB2BDbContext Db, CustomerAdmin Admin, BuyerCompany Acme, BuyerCompany Brick, Product Tape, PriceList Trade);

    private async Task<World> SetUpAsync()
    {
        var db = await fixture.NewDatabaseAsync();
        var tape = new Product { Sku = "T1", Name = "Tape", BasePrice = 2.00m };
        var trade = new PriceList { Name = "Trade" };
        trade.Entries.Add(new PriceListEntry { ProductId = tape.Id, Price = 1.80m });
        trade.Entries.Add(new PriceListEntry { ProductId = tape.Id, MinQuantity = 36, Price = 1.60m });
        var acme = new BuyerCompany { AccountNumber = "A1", Name = "Acme", PriceListId = trade.Id };
        var brick = new BuyerCompany { AccountNumber = "B1", Name = "Brick" };
        db.AddRange(tape, trade, acme, brick);
        await db.SaveChangesAsync();
        return new World(db, new CustomerAdmin(db, new AuditLog(db, _clock)), acme, brick, tape, trade);
    }

    [Fact]
    public async Task Adding_a_price_twice_changes_it_and_logs_both()
    {
        var w = await SetUpAsync();
        Assert.Null(await w.Admin.SetPriceAsync(w.Acme.Id, new("t1 ", 1, 1.50m, null, null), Staff));
        Assert.Null(await w.Admin.SetPriceAsync(w.Acme.Id, new("T1", 1, 1.45m, null, null), Staff));

        var row = Assert.Single(await w.Db.ClientPrices.ToListAsync());
        Assert.Equal(1.45m, row.Price);
        Assert.Equal(PriceSource.Manual, row.Source);

        var log = await w.Db.AuditEntries.OrderBy(e => e.At).ThenBy(e => e.Action).ToListAsync();
        Assert.Equal(["Added client price", "Changed client price"], log.Select(e => e.Action).Order());
        Assert.All(log, e => Assert.Equal((Staff, w.Acme.Id), (e.Actor, e.CompanyId!.Value)));
        Assert.Contains(log, e => e.Detail == "T1 from 1: £1.50 → £1.45");
    }

    [Fact]
    public async Task Price_rows_show_what_the_customer_would_pay_otherwise()
    {
        var w = await SetUpAsync();
        await w.Admin.SetPriceAsync(w.Acme.Id, new("T1", 1, 1.50m, null, null), Staff);
        await w.Admin.SetPriceAsync(w.Acme.Id, new("T1", 50, 1.40m, null, null), Staff);
        await w.Admin.SetPriceAsync(w.Brick.Id, new("T1", 1, 1.95m, null, null), Staff);

        var acme = await w.Admin.PricesAsync(w.Acme.Id);
        Assert.Equal([(1, 1.50m, 1.80m), (50, 1.40m, 1.60m)], acme.Select(r => (r.MinQuantity, r.Price, r.Fallback)));
        var brick = Assert.Single(await w.Admin.PricesAsync(w.Brick.Id));
        Assert.Equal(2.00m, brick.Fallback); // no price list, so the base price
    }

    [Fact]
    public async Task Staff_cannot_change_or_remove_a_price_through_another_customer()
    {
        var w = await SetUpAsync();
        await w.Admin.SetPriceAsync(w.Brick.Id, new("T1", 1, 1.95m, null, null), Staff);
        var brickRow = await w.Db.ClientPrices.SingleAsync();

        Assert.NotNull(await w.Admin.UpdatePriceAsync(w.Acme.Id, brickRow.Id, new("T1", 1, 0.01m, null, null), Staff));
        Assert.False(await w.Admin.RemovePriceAsync(w.Acme.Id, brickRow.Id, Staff));
        w.Db.ChangeTracker.Clear();
        Assert.Equal(1.95m, (await w.Db.ClientPrices.SingleAsync()).Price);
    }

    [Fact]
    public async Task Update_and_remove_are_logged()
    {
        var w = await SetUpAsync();
        await w.Admin.SetPriceAsync(w.Acme.Id, new("T1", 1, 1.50m, null, null), Staff);
        var id = (await w.Db.ClientPrices.SingleAsync()).Id;

        Assert.Null(await w.Admin.UpdatePriceAsync(w.Acme.Id, id, new("T1", 10, 1.50m, new DateOnly(2026, 11, 1), null), Staff));
        Assert.True(await w.Admin.RemovePriceAsync(w.Acme.Id, id, Staff));

        Assert.Empty(await w.Db.ClientPrices.ToListAsync());
        var details = await w.Db.AuditEntries.Select(e => e.Detail).ToListAsync();
        Assert.Contains("T1 from 1: £1.50 → from 10 (1 Nov 2026 to open): £1.50", details);
        Assert.Contains("T1 from 10 (1 Nov 2026 to open): £1.50", details);
    }

    [Theory]
    [InlineData("NOPE", 1, 1.00, null, "There is no product with the code NOPE.")]
    [InlineData("T1", 0, 1.00, null, "The quantity must be 1 or more.")]
    [InlineData("T1", 1, -1.00, null, "The price can't be negative.")]
    [InlineData("T1", 1, 1.00, "2026-01-01", "The end date is before the start date.")]
    public async Task Bad_prices_are_refused_with_a_reason(string sku, int qty, decimal price, string? endsBeforeStart, string expected)
    {
        var w = await SetUpAsync();
        DateOnly? from = endsBeforeStart is null ? null : new DateOnly(2026, 6, 1);
        DateOnly? to = endsBeforeStart is null ? null : DateOnly.Parse(endsBeforeStart);
        Assert.Equal(expected, await w.Admin.SetPriceAsync(w.Acme.Id, new(sku, qty, price, from, to), Staff));
        Assert.Empty(await w.Db.ClientPrices.ToListAsync());
        Assert.Empty(await w.Db.AuditEntries.ToListAsync());
    }

    [Fact]
    public async Task Terms_changes_are_logged_only_when_something_changes()
    {
        var w = await SetUpAsync();
        Assert.True(await w.Admin.SetTermsAsync(w.Acme.Id, null, 500m, Staff));
        Assert.True(await w.Admin.SetTermsAsync(w.Acme.Id, null, 500m, Staff));
        Assert.False(await w.Admin.SetTermsAsync(w.Acme.Id, Guid.NewGuid(), 500m, Staff)); // unknown price list

        var details = await w.Db.AuditEntries.Select(e => e.Detail).ToListAsync();
        Assert.Equal(["none → £500", "Trade → base prices"], details.Order());
        w.Db.ChangeTracker.Clear();
        var acme = await w.Db.BuyerCompanies.SingleAsync(c => c.Id == w.Acme.Id);
        Assert.Equal((null, 500m), (acme.PriceListId, acme.CreditLimit));
    }

    [Fact]
    public async Task Password_reset_links_last_an_hour_and_work_once()
    {
        var w = await SetUpAsync();
        var accounts = new AccountService(w.Db, _clock);
        Assert.Null(await accounts.IssuePasswordResetAsync("nobody@acme.test"));

        var invite = await accounts.InviteBuyerAsync(w.Acme.Id, "buyer@acme.test");
        await accounts.AcceptInviteAsync(invite!.Token, "first-password");

        var reset = await accounts.IssuePasswordResetAsync(" Buyer@Acme.test ");
        _clock.Advance(TimeSpan.FromMinutes(61));
        Assert.Null(await accounts.FindInviteAsync(reset!.Token));

        reset = await accounts.IssuePasswordResetAsync("buyer@acme.test");
        Assert.NotNull(await accounts.AcceptInviteAsync(reset!.Token, "second-password"));
        Assert.Null(await accounts.AcceptInviteAsync(reset.Token, "third-password"));
        Assert.NotNull(await accounts.VerifyBuyerAsync("buyer@acme.test", "second-password"));
        Assert.Null(await accounts.VerifyBuyerAsync("buyer@acme.test", "first-password"));
    }
}
