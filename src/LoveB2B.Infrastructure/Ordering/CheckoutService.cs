using System.Globalization;
using LoveB2B.Domain.Ordering;
using LoveB2B.Domain.Pricing;
using LoveB2B.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace LoveB2B.Infrastructure.Ordering;

public sealed record CheckoutRequest(string? PoReference, string DeliveryAddress, string? Notes);

public sealed record CheckoutResult(Order? Order, IReadOnlyList<string> Problems)
{
    public bool Succeeded => Order is not null;
}

/// <summary>
/// Places an order on account from a buyer's cart. Prices are resolved again here rather than
/// trusted from the page, and the order keeps a snapshot of each line.
/// </summary>
public class CheckoutService(LoveB2BDbContext db, CartService carts, IOptions<StoreSettings> settings, TimeProvider clock)
{
    private static readonly CultureInfo Gb = CultureInfo.GetCultureInfo("en-GB");

    private static string Money(decimal value) => value.ToString("C2", Gb);

    /// <summary>Reasons the cart cannot be ordered as it stands, shown before checkout.</summary>
    public async Task<IReadOnlyList<string>> CheckAsync(BuyerContext buyer, CartView cart, CancellationToken ct = default)
    {
        var problems = new List<string>();
        if (cart.IsEmpty)
        {
            problems.Add("Your cart is empty.");
            return problems;
        }

        var minimum = settings.Value.MinimumOrderValue;
        if (minimum > 0 && cart.Net < minimum)
            problems.Add($"The minimum order is {Money(minimum)} before VAT. Add {Money(minimum - cart.Net)} more to check out.");

        var company = await db.BuyerCompanies.AsNoTracking().SingleAsync(c => c.Id == buyer.CompanyId, ct);
        if (company.CreditLimit is { } limit)
        {
            var available = limit - company.AccountBalance;
            if (cart.Gross > available)
                problems.Add(available > 0
                    ? $"This order ({Money(cart.Gross)}) is over your available credit of {Money(available)}. Please contact us to arrange payment."
                    : "Your account is at its credit limit. Please contact us to arrange payment.");
        }
        return problems;
    }

    public async Task<CheckoutResult> PlaceOrderAsync(BuyerContext buyer, Guid userId, CheckoutRequest request, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(request.DeliveryAddress))
            return new CheckoutResult(null, ["Enter a delivery address."]);

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var cart = await carts.GetAsync(buyer, userId, ct);
        var problems = await CheckAsync(buyer, cart, ct);
        if (problems.Count > 0)
            return new CheckoutResult(null, problems);

        var order = new Order
        {
            CompanyId = buyer.CompanyId,
            PlacedByUserId = userId,
            PlacedAt = clock.GetUtcNow(),
            PoReference = Clean(request.PoReference, 50),
            DeliveryAddress = Clean(request.DeliveryAddress, 500)!,
            Notes = Clean(request.Notes, 1000),
            Net = cart.Net,
            Vat = cart.Vat,
            Gross = cart.Gross,
            Lines = cart.Lines.Select(l => new OrderLine
            {
                ProductId = l.ProductId, Sku = l.Sku, Name = l.Name,
                Quantity = l.Quantity, UnitPrice = l.Price.Price, LineNet = l.LineNet,
            }).ToList(),
        };
        db.Orders.Add(order);
        db.CartItems.RemoveRange(db.CartItems.Where(c => c.BuyerUserId == userId));
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return new CheckoutResult(order, []);
    }

    private static string? Clean(string? text, int max)
    {
        var t = text?.Trim();
        return string.IsNullOrEmpty(t) ? null : t.Length > max ? t[..max] : t;
    }
}
