using CrochetSweett.Domain.Catalog;
using CrochetSweett.Domain.Content;
using CrochetSweett.Domain.Engagement;
using CrochetSweett.Domain.Ordering;
using CrochetSweett.Domain.Shopping;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace CrochetSweett.Infrastructure.Persistence;

public sealed class AppDbContext(DbContextOptions<AppDbContext> options)
    : IdentityDbContext<IdentityUser>(options)
{
    public DbSet<Category> Categories => Set<Category>();

    public DbSet<Product> Products => Set<Product>();

    public DbSet<Cart> Carts => Set<Cart>();

    public DbSet<ShippingZone> ShippingZones => Set<ShippingZone>();

    public DbSet<Order> Orders => Set<Order>();

    public DbSet<LegalDocument> LegalDocuments => Set<LegalDocument>();

    public DbSet<SiteProfile> SiteProfiles => Set<SiteProfile>();

    public DbSet<FaqItem> FaqItems => Set<FaqItem>();

    public DbSet<HomeSlide> HomeSlides => Set<HomeSlide>();

    public DbSet<ContactMessage> ContactMessages => Set<ContactMessage>();

    public DbSet<CustomRequest> CustomRequests => Set<CustomRequest>();

    public DbSet<ProductReview> ProductReviews => Set<ProductReview>();

    internal DbSet<Email.OutboxEmail> OutboxEmails => Set<Email.OutboxEmail>();

    internal DbSet<Activity.ActivityRecord> ActivityLog => Set<Activity.ActivityRecord>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        // Identity tabloları kendi şemasında; uygulama tabloları "dbo"da kalır.
        foreach (var entity in builder.Model.GetEntityTypes())
        {
            if (entity.ClrType.Namespace?.StartsWith("Microsoft.AspNetCore.Identity", StringComparison.Ordinal) == true)
            {
                entity.SetSchema("auth");
            }
        }

        builder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        // Enum'lar int değil string saklanır (ör. Currency = "USD"): okunur ve sıra değişikliğine dayanıklı.
        configurationBuilder.Properties<Enum>().HaveConversion<string>().HaveMaxLength(32);
        configurationBuilder.Properties<decimal>().HavePrecision(18, 2);
    }
}
