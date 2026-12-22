using System.Globalization;
using System.Reflection;
using System.Text.Encodings.Web;
using System.Text.Unicode;
using LoveB2B.Infrastructure.Accounts;
using LoveB2B.Infrastructure.Audit;
using LoveB2B.Infrastructure.Customers;
using LoveB2B.Infrastructure.Catalogue;
using LoveB2B.Infrastructure.Data;
using LoveB2B.Infrastructure.Email;
using LoveB2B.Infrastructure.Import;
using LoveB2B.Infrastructure.Ordering;
using LoveB2B.Infrastructure.Pricing;
using LoveB2B.Web;
using LoveB2B.Web.Auth;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.WebEncoders;

// UK trade portal: pounds, UK dates.
CultureInfo.DefaultThreadCurrentCulture = CultureInfo.DefaultThreadCurrentUICulture = CultureInfo.GetCultureInfo("en-GB");

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddDbContext<LoveB2BDbContext>(o =>
    o.UseNpgsql(builder.Configuration.GetConnectionString("Default")));
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.Configure<StoreSettings>(builder.Configuration.GetSection("Store"));
builder.Services.Configure<EmailSettings>(builder.Configuration.GetSection("Email"));
builder.Services.AddScoped<PricingService>();
builder.Services.AddScoped<CatalogueQuery>();
builder.Services.AddScoped<CartService>();
builder.Services.AddScoped<CheckoutService>();
builder.Services.AddScoped<OrderService>();
builder.Services.AddScoped<AccountService>();
builder.Services.AddScoped<Importer>();
builder.Services.AddScoped<IEmailSender, SmtpEmailSender>();
builder.Services.AddScoped<SignInService>();
builder.Services.AddHttpContextAccessor();
builder.Services.AddMemoryCache();
builder.Services.AddScoped<AuditLog>();
builder.Services.AddScoped<CustomerAdmin>();

// Each client deployment keeps its own keys, so a restart does not sign everyone out.
var keysPath = builder.Configuration["DataProtection:KeysPath"];
if (!string.IsNullOrEmpty(keysPath))
    builder.Services.AddDataProtection().PersistKeysToFileSystem(new DirectoryInfo(keysPath));

builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(o =>
    {
        o.LoginPath = "/Account/Login";
        o.LogoutPath = "/Account/Logout";
        o.Cookie.Name = "loveb2b.auth";
        o.Cookie.HttpOnly = true;
        o.Cookie.SameSite = SameSiteMode.Lax;
        o.SlidingExpiration = true;
        o.Events.OnRedirectToLogin = context =>
        {
            // Staff pages send people to the staff sign-in; htmx requests get a plain 401.
            if (context.Request.Headers.ContainsKey("HX-Request"))
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            else if (context.Request.Path.StartsWithSegments("/Admin"))
                context.Response.Redirect("/Admin/Login?ReturnUrl=" + Uri.EscapeDataString(context.Request.Path + context.Request.QueryString));
            else
                context.Response.Redirect(context.RedirectUri);
            return Task.CompletedTask;
        };
        o.Events.OnRedirectToAccessDenied = context =>
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return Task.CompletedTask;
        };
    });
builder.Services.AddAuthorizationBuilder()
    .AddPolicy(Policies.Buyer, p => p.RequireRole(Policies.Buyer).RequireClaim(AppClaims.CompanyId))
    .AddPolicy(Policies.Staff, p => p.RequireRole(Policies.Staff));

// Output £ and other non-ASCII text as-is rather than as numeric entities.
builder.Services.Configure<WebEncoderOptions>(o => o.TextEncoderSettings = new TextEncoderSettings(UnicodeRanges.All));
builder.Services.AddRazorPages(o =>
{
    o.Conventions.AuthorizeFolder("/Catalogue", Policies.Buyer);
    o.Conventions.AuthorizeFolder("/Cart", Policies.Buyer);
    o.Conventions.AuthorizeFolder("/Orders", Policies.Buyer);
    o.Conventions.AuthorizeFolder("/Admin", Policies.Staff);
    o.Conventions.AllowAnonymousToPage("/Admin/Login");
});

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<LoveB2BDbContext>();
    await db.Database.MigrateAsync();
    if (app.Configuration.GetValue<bool>("Seed:Demo"))
        await DemoSeeder.SeedAsync(db);
}

if (args is [var command, .. var commandArgs] && Commands.Names.Contains(command))
{
    Environment.ExitCode = await Commands.RunAsync(app.Services, command, commandArgs);
    return;
}

if (!app.Environment.IsDevelopment())
    app.UseExceptionHandler("/Error");
app.UseStatusCodePagesWithReExecute("/Error", "?code={0}");

app.UseStaticFiles();
app.UseRouting();
app.UseAuthentication();
app.UseAuthorization();

// Signed-in pages carry client prices, so no shared cache or proxy may keep them.
app.Use(async (context, next) =>
{
    context.Response.OnStarting(() =>
    {
        if (context.User.Identity?.IsAuthenticated == true)
            context.Response.Headers.CacheControl = "private, no-store";
        return Task.CompletedTask;
    });
    await next();
});

app.MapGet("/health", () => Results.Ok(new
{
    status = "ok",
    client = app.Configuration["Client:Name"],
    version = app.Configuration["App:Version"]
        ?? Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion,
}));
app.MapRazorPages();

app.Run();

public partial class Program;
