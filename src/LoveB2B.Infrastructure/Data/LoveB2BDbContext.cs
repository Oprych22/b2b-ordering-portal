using LoveB2B.Domain.Audit;
using LoveB2B.Domain.Catalogue;
using LoveB2B.Domain.Customers;
using LoveB2B.Domain.Ordering;
using LoveB2B.Domain.Pricing;
using LoveB2B.Domain.Staff;
using Microsoft.EntityFrameworkCore;

namespace LoveB2B.Infrastructure.Data;

public class LoveB2BDbContext(DbContextOptions<LoveB2BDbContext> options) : DbContext(options)
{
    public DbSet<Product> Products => Set<Product>();
    public DbSet<Category> Categories => Set<Category>();
    public DbSet<BuyerCompany> BuyerCompanies => Set<BuyerCompany>();
    public DbSet<BuyerUser> BuyerUsers => Set<BuyerUser>();
    public DbSet<PriceList> PriceLists => Set<PriceList>();
    public DbSet<PriceListEntry> PriceListEntries => Set<PriceListEntry>();
    public DbSet<ClientPrice> ClientPrices => Set<ClientPrice>();
    public DbSet<StaffUser> StaffUsers => Set<StaffUser>();
    public DbSet<CartItem> CartItems => Set<CartItem>();
    public DbSet<Order> Orders => Set<Order>();
    public DbSet<AuditEntry> AuditEntries => Set<AuditEntry>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<Product>(e =>
        {
            e.HasIndex(p => p.Sku).IsUnique();
            e.HasIndex(p => new { p.CategoryId, p.Name });
            e.HasIndex(p => p.Brand);
            e.Property(p => p.BasePrice).HasPrecision(12, 4);
            e.HasOne(p => p.Category).WithMany().HasForeignKey(p => p.CategoryId).OnDelete(DeleteBehavior.SetNull);
        });

        b.Entity<Category>(e =>
        {
            e.HasIndex(c => c.Slug).IsUnique();
            e.HasOne<Category>().WithMany().HasForeignKey(c => c.ParentId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<BuyerCompany>(e =>
        {
            e.HasIndex(c => c.AccountNumber).IsUnique();
            e.HasMany(c => c.Users).WithOne(u => u.Company).HasForeignKey(u => u.CompanyId);
        });

        b.Entity<BuyerCompany>(e =>
        {
            e.Property(c => c.CreditLimit).HasPrecision(12, 2);
            e.Property(c => c.AccountBalance).HasPrecision(12, 2);
        });

        b.Entity<BuyerUser>(e =>
        {
            e.HasIndex(u => u.Email).IsUnique();
            e.HasIndex(u => u.InviteTokenHash).IsUnique();
        });

        b.Entity<StaffUser>().HasIndex(u => u.Email).IsUnique();

        b.Entity<CartItem>(e =>
        {
            e.HasIndex(x => new { x.BuyerUserId, x.ProductId }).IsUnique();
            e.HasOne<BuyerUser>().WithMany().HasForeignKey(x => x.BuyerUserId);
            e.HasOne<Product>().WithMany().HasForeignKey(x => x.ProductId);
        });

        b.Entity<Order>(e =>
        {
            e.Property(o => o.Number).UseIdentityByDefaultColumn();
            e.HasIndex(o => o.Number).IsUnique();
            e.HasIndex(o => new { o.CompanyId, o.PlacedAt });
            e.HasOne<BuyerCompany>().WithMany().HasForeignKey(o => o.CompanyId);
            e.HasOne<BuyerUser>().WithMany().HasForeignKey(o => o.PlacedByUserId);
            e.Property(o => o.Status).HasConversion<string>();
            e.Property(o => o.Net).HasPrecision(12, 2);
            e.Property(o => o.Vat).HasPrecision(12, 2);
            e.Property(o => o.Gross).HasPrecision(12, 2);
            e.Ignore(o => o.Reference);
            e.HasMany(o => o.Lines).WithOne().HasForeignKey(l => l.OrderId);
        });

        b.Entity<OrderLine>(e =>
        {
            e.Property(l => l.UnitPrice).HasPrecision(12, 4);
            e.Property(l => l.LineNet).HasPrecision(12, 2);
        });

        b.Entity<AuditEntry>(e =>
        {
            e.HasIndex(x => x.At);
            e.HasIndex(x => new { x.CompanyId, x.At });
        });

        b.Entity<PriceList>().HasMany(l => l.Entries).WithOne().HasForeignKey(x => x.PriceListId);

        b.Entity<PriceListEntry>(e =>
        {
            e.HasIndex(x => new { x.PriceListId, x.ProductId, x.MinQuantity }).IsUnique();
            e.HasOne<Product>().WithMany().HasForeignKey(x => x.ProductId);
            e.Property(x => x.Price).HasPrecision(12, 4);
        });

        b.Entity<ClientPrice>(e =>
        {
            e.HasIndex(x => new { x.CompanyId, x.ProductId, x.MinQuantity });
            e.HasOne<BuyerCompany>().WithMany().HasForeignKey(x => x.CompanyId);
            e.HasOne<Product>().WithMany().HasForeignKey(x => x.ProductId);
            e.Property(x => x.Price).HasPrecision(12, 4);
            e.Property(x => x.Source).HasConversion<string>();
        });
    }
}
