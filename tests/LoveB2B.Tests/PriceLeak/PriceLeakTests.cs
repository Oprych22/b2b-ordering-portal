using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc.Testing;

namespace LoveB2B.Tests.PriceLeak;

/// <summary>
/// The main promise: a client's prices are visible only to that client's users.
/// Every page that can show a price is checked here as each buyer in turn.
/// </summary>
public partial class PriceLeakTests(PortalFixture portal) : IClassFixture<PortalFixture>
{
    // Every buyer surface that renders prices. Add new ones here as they are built.
    public static TheoryData<string> PricedPages =>
    [
        "/Catalogue",
        "/Catalogue?q=tape",
        "/Catalogue?q=brick",
        "/Catalogue?sort=PriceLowHigh",
        "/Catalogue?sort=PriceHighLow&category=tape",
        "/Catalogue/Product/SHARED-1",
        "/Catalogue/Product/BRICK-1",
        "/Cart",
        "/Cart/Quick",
        "/Orders",
    ];

    [Theory]
    [MemberData(nameof(PricedPages))]
    public async Task Acme_never_sees_Brick_prices(string url)
    {
        var html = await GetAsBuyer(PortalFixture.AcmeEmail, url);
        foreach (var price in PortalFixture.BrickOnly)
            Assert.DoesNotContain(price, html);
    }

    [Theory]
    [MemberData(nameof(PricedPages))]
    public async Task Brick_never_sees_Acme_prices(string url)
    {
        var html = await GetAsBuyer(PortalFixture.BrickEmail, url);
        foreach (var price in PortalFixture.AcmeOnly)
            Assert.DoesNotContain(price, html);
    }

    [Fact]
    public async Task Each_buyer_sees_their_own_price()
    {
        Assert.Contains("£4.27", await GetAsBuyer(PortalFixture.AcmeEmail, "/Catalogue"));
        Assert.Contains("£8.63", await GetAsBuyer(PortalFixture.BrickEmail, "/Catalogue"));
        Assert.Contains("£4.27", await GetAsBuyer(PortalFixture.AcmeEmail, "/Cart"));
        Assert.Contains("£42.70", await GetAsBuyer(PortalFixture.AcmeEmail, $"/Orders/Detail/{portal.AcmeOrderId}"));
    }

    [Theory]
    [MemberData(nameof(PricedPages))]
    public async Task User_without_price_permission_sees_no_prices(string url)
    {
        var html = await GetAsBuyer(PortalFixture.PickerEmail, url);
        Assert.DoesNotContain("£", html);
        foreach (var price in PortalFixture.AcmeOnly)
            Assert.DoesNotContain(price, html);
    }

    [Fact]
    public async Task Quick_order_rows_and_pastes_price_with_the_callers_prices_only()
    {
        var acme = await SignedInClient(PortalFixture.AcmeEmail);
        var row = await PostHtmx(acme, "/Cart/Quick?handler=Row", new() { ["sku"] = "BRICK-1", ["qty"] = "1", ["row"] = "r1" });
        Assert.Contains("£5.00", row); // Brick's deal on BRICK-1 is not Acme's; Acme pays base price
        var pasted = await PostHtmx(acme, "/Cart/Quick?handler=Paste", new() { ["Paste"] = "SHARED-1\t1\nBRICK-1, 1" });
        Assert.Contains("£4.27", pasted);
        foreach (var html in new[] { row, pasted })
            foreach (var price in PortalFixture.BrickOnly)
                Assert.DoesNotContain(price, html);

        var picker = await PostHtmx(await SignedInClient(PortalFixture.PickerEmail), "/Cart/Quick?handler=Paste", new() { ["Paste"] = "SHARED-1, 1" });
        Assert.DoesNotContain("£", picker);
    }

    [Fact]
    public async Task Code_suggestions_carry_no_prices()
    {
        var acme = await SignedInClient(PortalFixture.AcmeEmail);
        var html = await acme.GetStringAsync("/Cart/Quick?handler=Suggest&sku=SH");
        Assert.Contains("SHARED-1", html);
        Assert.DoesNotContain("£", html);
    }

    [Fact]
    public async Task Product_page_shows_only_the_callers_bulk_prices()
    {
        var acme = await GetAsBuyer(PortalFixture.AcmeEmail, "/Catalogue/Product/SHARED-1");
        Assert.Contains("£4.27", acme);
        Assert.Contains("£3.99", acme); // Acme's own 50+ break
        var brick = await GetAsBuyer(PortalFixture.BrickEmail, "/Catalogue/Product/SHARED-1");
        Assert.DoesNotContain("3.99", brick);
        Assert.DoesNotContain("Your bulk prices", brick);
    }

    [Fact]
    public async Task A_buyer_cannot_open_or_reorder_another_companys_order()
    {
        var brick = await SignedInClient(PortalFixture.BrickEmail);
        Assert.Equal(HttpStatusCode.NotFound, (await brick.GetAsync($"/Orders/Detail/{portal.AcmeOrderId}")).StatusCode);

        var token = await FormToken(brick, "/Cart");
        var reorder = await brick.PostAsync($"/Orders/Detail/{portal.AcmeOrderId}?handler=Reorder",
            new FormUrlEncodedContent(new Dictionary<string, string> { ["__RequestVerificationToken"] = token }));
        Assert.Equal(HttpStatusCode.NotFound, reorder.StatusCode);
        Assert.DoesNotContain("SHARED-1", await (await brick.GetAsync("/Cart")).Content.ReadAsStringAsync());
    }

    [Theory]
    [MemberData(nameof(PricedPages))]
    public async Task Anonymous_visitors_are_sent_to_sign_in(string url)
    {
        var response = await NewClient().GetAsync(url);
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.StartsWith("/Account/Login", response.Headers.Location!.PathAndQuery);
    }

    [Theory]
    [InlineData("/Admin")]
    [InlineData("/Admin/Customers")]
    [InlineData("/Admin/Import")]
    [InlineData("/Admin/Products")]
    [InlineData("/Admin/Activity")]
    [InlineData("/Admin/Customer/{acme}")]
    [InlineData("/Admin/Customer/{acme}/Preview")]
    public async Task Admin_is_for_staff_only(string url)
    {
        url = url.Replace("{acme}", portal.AcmeId.ToString());
        var anonymous = await NewClient().GetAsync(url);
        Assert.Equal(HttpStatusCode.Redirect, anonymous.StatusCode);
        Assert.StartsWith("/Admin/Login", anonymous.Headers.Location!.OriginalString);

        var buyer = await (await SignedInClient(PortalFixture.AcmeEmail)).GetAsync(url);
        Assert.Equal(HttpStatusCode.Forbidden, buyer.StatusCode);

        var staff = await (await SignedInClient(PortalFixture.StaffEmail, "/Admin/Login")).GetAsync(url);
        Assert.Equal(HttpStatusCode.OK, staff.StatusCode);
    }

    [Fact]
    public async Task Staff_cannot_use_buyer_pages_and_buyers_cannot_use_the_staff_login()
    {
        var staff = await SignedInClient(PortalFixture.StaffEmail, "/Admin/Login");
        Assert.Equal(HttpStatusCode.Forbidden, (await staff.GetAsync("/Catalogue")).StatusCode);

        var client = NewClient();
        var token = await FormToken(client, "/Admin/Login");
        var response = await client.PostAsync("/Admin/Login", Form(PortalFixture.AcmeEmail, token));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode); // form shown again with an error
        Assert.Contains("not recognised", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Staff_preview_of_a_customer_shows_only_that_customers_prices()
    {
        var staff = await SignedInClient(PortalFixture.StaffEmail, "/Admin/Login");
        var acme = await staff.GetStringAsync($"/Admin/Customer/{portal.AcmeId}/Preview");
        Assert.Contains("£4.27", acme);
        Assert.Contains("Their own price", acme);
        Assert.Contains("£5.00", acme); // BRICK-1 at base price: Brick's deal is not Acme's
        foreach (var price in PortalFixture.BrickOnly)
            Assert.DoesNotContain(price, acme);

        var brick = await staff.GetStringAsync($"/Admin/Customer/{portal.BrickId}/Preview");
        Assert.Contains("£8.63", brick);
        foreach (var price in PortalFixture.AcmeOnly)
            Assert.DoesNotContain(price, brick);
    }

    [Fact]
    public async Task Customer_page_lists_only_that_customers_own_prices()
    {
        var staff = await SignedInClient(PortalFixture.StaffEmail, "/Admin/Login");
        var html = await staff.GetStringAsync($"/Admin/Customer/{portal.BrickId}");
        Assert.Contains("8.63", html);
        Assert.Contains("6.19", html);
        foreach (var price in PortalFixture.AcmeOnly)
            Assert.DoesNotContain(price, html);
        Assert.Equal(HttpStatusCode.NotFound, (await staff.GetAsync($"/Admin/Customer/{Guid.NewGuid()}")).StatusCode);
    }

    [Fact]
    public async Task Forgotten_password_gives_the_same_answer_whether_or_not_the_email_exists()
    {
        var client = NewClient();
        Assert.Contains("Forgotten your password?", await client.GetStringAsync("/Account/Login"));
        var answers = new List<string>();
        foreach (var email in new[] { "nobody@nowhere.test", PortalFixture.BrickEmail })
        {
            var token = await FormToken(client, "/Account/ForgotPassword");
            var response = await client.PostAsync("/Account/ForgotPassword", new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["Email"] = email,
                ["__RequestVerificationToken"] = token,
            }));
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            answers.Add((await response.Content.ReadAsStringAsync()).Replace(email, "EMAIL"));
        }
        Assert.Contains("If <strong>EMAIL</strong> has a trade account here", answers[0]);
        Assert.Equal(StatusMessage().Match(answers[0]).Value, StatusMessage().Match(answers[1]).Value);
    }

    [GeneratedRegex("<p class=\"message done\"[^<]*<strong>EMAIL</strong>[^<]*</p>")]
    private static partial Regex StatusMessage();

    [Fact]
    public async Task Staff_see_every_order()
    {
        var html = await (await SignedInClient(PortalFixture.StaffEmail, "/Admin/Login")).GetStringAsync("/Admin");
        Assert.Contains("Acme", html);
        Assert.Contains("Brick", html);
    }

    [Fact]
    public async Task Priced_pages_are_never_cached_by_shared_caches()
    {
        var client = await SignedInClient(PortalFixture.AcmeEmail);
        var response = await client.GetAsync("/Catalogue");
        Assert.Contains("no-store", response.Headers.CacheControl!.ToString());
        Assert.True(response.Headers.CacheControl.Private);
    }

    private HttpClient NewClient() =>
        portal.Factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

    private async Task<string> GetAsBuyer(string email, string url)
    {
        var client = await SignedInClient(email);
        var response = await client.GetAsync(url);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadAsStringAsync();
    }

    private async Task<HttpClient> SignedInClient(string email, string loginPath = "/Account/Login")
    {
        var client = NewClient();
        var token = await FormToken(client, loginPath);
        var response = await client.PostAsync(loginPath, Form(email, token));
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        return client;
    }

    private static FormUrlEncodedContent Form(string email, string token) => new(new Dictionary<string, string>
    {
        ["Email"] = email,
        ["Password"] = PortalFixture.Password,
        ["__RequestVerificationToken"] = token,
    });

    private static async Task<string> PostHtmx(HttpClient client, string url, Dictionary<string, string> fields)
    {
        var html = await client.GetStringAsync("/Cart/Quick");
        var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = new FormUrlEncodedContent(fields) };
        request.Headers.Add("HX-Request", "true");
        request.Headers.Add("RequestVerificationToken", HtmxToken().Match(html).Groups[1].Value);
        var response = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadAsStringAsync();
    }

    private static async Task<string> FormToken(HttpClient client, string path) =>
        AntiforgeryToken().Match(await client.GetStringAsync(path)).Groups[1].Value;

    [GeneratedRegex("name=\"__RequestVerificationToken\" type=\"hidden\" value=\"([^\"]+)\"")]
    private static partial Regex AntiforgeryToken();

    [GeneratedRegex("\"RequestVerificationToken\": \"([^\"]+)\"")]
    private static partial Regex HtmxToken();
}
