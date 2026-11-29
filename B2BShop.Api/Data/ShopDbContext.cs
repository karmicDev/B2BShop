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
        modelBuilder.Entity<Cart>()
            .HasOne(cart => cart.User)
            .WithMany()
            .HasForeignKey(cart => cart.UserId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}