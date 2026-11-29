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

    public DbSet<CartItem> CartItems => Set<CartItem>();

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
        modelBuilder.Entity<CartItem>()
            .HasIndex(item => new { item.CartId, item.ProductId })
            .IsUnique();
        modelBuilder.Entity<CartItem>()
            .HasOne(item => item.Product)
            .WithMany()
            .HasForeignKey(item => item.ProductId)
            .OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<CartItem>()
            .Property(item => item.Quantity)
            .IsConcurrencyToken();
        modelBuilder.Entity<Place>()
            .HasIndex(place => place.NormalizedName)
            .IsUnique();
        modelBuilder.Entity<Place>()
            .Property(place => place.PlaceType)
            .HasConversion<string>();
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
        modelBuilder.Entity<Cart>()
            .HasOne(cart => cart.User)
            .WithMany()
            .HasForeignKey(cart => cart.UserId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}