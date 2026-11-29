using B2BShop.Api.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity;
using AppRoles = B2BShop.Api.Auth.Roles;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;

namespace B2BShop.Api.Data;

public class ShopDbContext : IdentityDbContext<ApplicationUser>
{
    public ShopDbContext(DbContextOptions<ShopDbContext> options) : base(options)
    {
    }

    public DbSet<Product> Products => Set<Product>();

    public DbSet<Cart> Carts => Set<Cart>();

    public DbSet<CartLine> CartLines => Set<CartLine>();

    public DbSet<CartLineChoice> CartLineChoices => Set<CartLineChoice>();

    public DbSet<Order> Orders => Set<Order>();

    public DbSet<OrderLine> OrderLines => Set<OrderLine>();

    public DbSet<OrderLineChoice> OrderLineChoices => Set<OrderLineChoice>();

    public DbSet<Place> Places => Set<Place>();

    public DbSet<MenuCategory> MenuCategories => Set<MenuCategory>();

    public DbSet<OptionGroup> OptionGroups => Set<OptionGroup>();

    public DbSet<OptionChoice> OptionChoices => Set<OptionChoice>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        // Roles are fixed data, not created through the API. Stable IDs and stamps
        // keep the migration deterministic.
        modelBuilder.Entity<IdentityRole>().HasData(
            new IdentityRole
            {
                Id = AppRoles.AdminId,
                Name = AppRoles.Admin,
                NormalizedName = AppRoles.Admin.ToUpperInvariant(),
                ConcurrencyStamp = AppRoles.AdminId
            },
            new IdentityRole
            {
                Id = AppRoles.PlaceManagerId,
                Name = AppRoles.PlaceManager,
                NormalizedName = AppRoles.PlaceManager.ToUpperInvariant(),
                ConcurrencyStamp = AppRoles.PlaceManagerId
            });
        modelBuilder.Entity<Place>()
            .HasIndex(place => place.NormalizedName)
            .IsUnique();
        modelBuilder.Entity<Place>()
            .Property(place => place.PlaceType)
            .HasConversion<string>();
        modelBuilder.Entity<Place>()
            .Property(place => place.IsAcceptingOrders)
            .HasDefaultValue(true);
        modelBuilder.Entity<Place>()
            .OwnsOne(place => place.Address, address =>
            {
                address.OwnsOne(a => a.Location);
            });
        modelBuilder.Entity<MenuCategory>(category =>
        {
            category.HasOne(c => c.Place)
                .WithMany()
                .HasForeignKey(c => c.PlaceId)
                .OnDelete(DeleteBehavior.Cascade);
            category.HasIndex(c => new { c.PlaceId, c.NormalizedName }).IsUnique();
            category.Property(c => c.Name).HasMaxLength(100);
            category.Property(c => c.NormalizedName).HasMaxLength(100);
        });
        modelBuilder.Entity<Product>(product =>
        {
            // Products referenced by carts (and later orders) must not disappear with their category.
            product.HasOne(p => p.Category)
                .WithMany(c => c.Products)
                .HasForeignKey(p => p.CategoryId)
                .OnDelete(DeleteBehavior.Restrict);
            product.Property(p => p.Name).HasMaxLength(200);
            product.Property(p => p.Description).HasMaxLength(2000);
            product.Property(p => p.ImageUrl).HasMaxLength(2048);
            product.Property(p => p.IsAvailable).HasDefaultValue(true);
        });
        modelBuilder.Entity<OptionGroup>(group =>
        {
            group.HasOne(g => g.Product)
                .WithMany(p => p.OptionGroups)
                .HasForeignKey(g => g.ProductId)
                .OnDelete(DeleteBehavior.Cascade);
            group.Property(g => g.Name).HasMaxLength(100);
            group.ToTable(table => table.HasCheckConstraint(
                "CK_OptionGroups_Limits",
                "\"MinSelections\" >= 0 AND \"MaxSelections\" >= 1 AND \"MinSelections\" <= \"MaxSelections\""));
        });
        modelBuilder.Entity<OptionChoice>(choice =>
        {
            choice.HasOne(c => c.OptionGroup)
                .WithMany(g => g.Choices)
                .HasForeignKey(c => c.OptionGroupId)
                .OnDelete(DeleteBehavior.Cascade);
            choice.Property(c => c.Name).HasMaxLength(100);
            choice.Property(c => c.IsAvailable).HasDefaultValue(true);
        });
        modelBuilder.Entity<Cart>(cart =>
        {
            cart.HasOne(c => c.User)
                .WithMany()
                .HasForeignKey(c => c.UserId)
                .OnDelete(DeleteBehavior.Cascade);
            cart.HasOne(c => c.Place)
                .WithMany()
                .HasForeignKey(c => c.PlaceId)
                .OnDelete(DeleteBehavior.Cascade);
            // One cart per user and place; parallel "create" requests cannot produce a second one.
            cart.HasIndex(c => new { c.UserId, c.PlaceId }).IsUnique();
        });
        modelBuilder.Entity<CartLine>(line =>
        {
            line.HasOne(l => l.Cart)
                .WithMany(c => c.Lines)
                .HasForeignKey(l => l.CartId)
                .OnDelete(DeleteBehavior.Cascade);
            line.HasOne(l => l.Product)
                .WithMany()
                .HasForeignKey(l => l.ProductId)
                .OnDelete(DeleteBehavior.Restrict);
            line.Property(l => l.ConfigurationKey).HasMaxLength(500);
            line.Property(l => l.Quantity).IsConcurrencyToken();
            // Equal configurations are merged; parallel inserts of the same one hit this index and retry.
            line.HasIndex(l => new { l.CartId, l.ProductId, l.ConfigurationKey }).IsUnique();
            line.ToTable(table => table.HasCheckConstraint(
                "CK_CartLines_Quantity", "\"Quantity\" BETWEEN 1 AND 99"));
        });
        modelBuilder.Entity<CartLineChoice>(choice =>
        {
            choice.HasKey(c => new { c.CartLineId, c.OptionChoiceId });
            choice.HasOne<CartLine>()
                .WithMany(l => l.Choices)
                .HasForeignKey(c => c.CartLineId)
                .OnDelete(DeleteBehavior.Cascade);
            choice.HasOne(c => c.OptionChoice)
                .WithMany()
                .HasForeignKey(c => c.OptionChoiceId)
                .OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<Order>(order =>
        {
            order.HasOne<ApplicationUser>()
                .WithMany()
                .HasForeignKey(o => o.UserId)
                .OnDelete(DeleteBehavior.Restrict);
            order.HasOne<Place>()
                .WithMany()
                .HasForeignKey(o => o.PlaceId)
                .OnDelete(DeleteBehavior.Restrict);
            order.Property(o => o.Status).HasConversion<string>().HasMaxLength(30);
            order.Property(o => o.PlaceName).HasMaxLength(200);
            order.Property(o => o.Note).HasMaxLength(Order.MaxNoteLength);
            order.Property(o => o.IdempotencyKey).HasMaxLength(Order.MaxIdempotencyKeyLength);
            order.Property(o => o.RequestHash).HasMaxLength(64);
            // The same key from the same user can never create a second order, even in parallel.
            order.HasIndex(o => new { o.UserId, o.IdempotencyKey }).IsUnique();
            order.HasIndex(o => new { o.UserId, o.PlacedAt });
            order.OwnsOne(o => o.DeliveryAddress, address => address.OwnsOne(a => a.Location));
            order.Navigation(o => o.DeliveryAddress).IsRequired();
            order.HasMany(o => o.Lines)
                .WithOne()
                .HasForeignKey(line => line.OrderId)
                .OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<OrderLine>(line =>
        {
            line.Property(l => l.ProductName).HasMaxLength(200);
            line.HasMany(l => l.Choices)
                .WithOne()
                .HasForeignKey(choice => choice.OrderLineId)
                .OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<OrderLineChoice>(choice =>
        {
            choice.HasKey(c => new { c.OrderLineId, c.OptionChoiceId });
            choice.Property(c => c.Name).HasMaxLength(100);
        });
    }
}