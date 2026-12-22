using LoveB2B.Domain.Pricing;

namespace LoveB2B.Tests.Pricing;

public class PriceResolverTests
{
    private static readonly DateOnly Today = new(2026, 10, 11);

    [Fact]
    public void Falls_back_to_base_price_when_nothing_else_applies()
    {
        var price = PriceResolver.Resolve(5.00m, [], [], quantity: 1, Today);
        Assert.Equal(new ResolvedPrice(5.00m, PriceOrigin.Base), price);
    }

    [Fact]
    public void Client_price_beats_price_list()
    {
        var price = PriceResolver.Resolve(5.00m,
            [new ClientPrice { Price = 3.00m }],
            [new PriceListEntry { Price = 4.00m }],
            quantity: 1, Today);
        Assert.Equal(new ResolvedPrice(3.00m, PriceOrigin.ClientPrice), price);
    }

    [Theory]
    [InlineData(1, 4.00)]
    [InlineData(35, 4.00)]
    [InlineData(36, 3.50)]
    [InlineData(100, 3.10)]
    public void Picks_the_highest_quantity_break_reached(int quantity, decimal expected)
    {
        var entries = new[]
        {
            new PriceListEntry { MinQuantity = 1, Price = 4.00m },
            new PriceListEntry { MinQuantity = 36, Price = 3.50m },
            new PriceListEntry { MinQuantity = 100, Price = 3.10m },
        };
        Assert.Equal(expected, PriceResolver.Resolve(5.00m, [], entries, quantity, Today).Price);
    }

    [Fact]
    public void Ignores_client_prices_outside_their_dates()
    {
        var expired = new ClientPrice { Price = 1.00m, ValidTo = Today.AddDays(-1) };
        var future = new ClientPrice { Price = 2.00m, ValidFrom = Today.AddDays(1) };
        var price = PriceResolver.Resolve(5.00m, [expired, future], [], quantity: 1, Today);
        Assert.Equal(PriceOrigin.Base, price.Origin);
    }
}
