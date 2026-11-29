using B2BShop.Api.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;

namespace B2BShop.Api.Tests;

public class MigrationTests
{
    [Fact]
    public async Task MenuMigration_MovesExistingProductsToDemoPlace()
    {
        await using var factory = new ShopApiFactory();
        await factory.StartDatabaseAsync(migrated: false);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ShopDbContext>();
        var migrator = db.GetService<IMigrator>();
        var migrations = db.Database.GetMigrations().ToList();
        var beforeMenu = migrations[migrations.FindIndex(m => m.EndsWith("_AddMenuAndOptions")) - 1];

        // A database as it was before menus existed, with two products.
        await migrator.MigrateAsync(beforeMenu);
        await db.Database.ExecuteSqlRawAsync(
            """INSERT INTO "Products" ("Name", "PriceInCents") VALUES ('Mineral Water', 99), ('Apple Juice', 249)""");

        await migrator.MigrateAsync();

        var products = await db.Products.AsNoTracking()
            .Include(p => p.Category).ThenInclude(c => c.Place)
            .ToListAsync();
        Assert.Equal(2, products.Count);
        Assert.All(products, product =>
        {
            Assert.Equal(DbInitializer.DemoCategoryName, product.Category.Name);
            Assert.Equal(DbInitializer.DemoPlaceName, product.Category.Place.Name);
            Assert.True(product.IsAvailable);
        });
        Assert.Single(await db.Places.ToListAsync());
    }

    [Fact]
    public async Task MenuMigration_OnEmptyDatabaseCreatesNoDemoData()
    {
        await using var factory = new ShopApiFactory();
        await factory.StartDatabaseAsync();
        await factory.InitializeDatabaseAsync();

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ShopDbContext>();

        Assert.Empty(await db.Places.ToListAsync());
        Assert.Empty(await db.MenuCategories.ToListAsync());
    }

    [Fact]
    public async Task CartMigration_DeletesOldCartsAndKeepsProducts()
    {
        await using var factory = new ShopApiFactory();
        await factory.StartDatabaseAsync(migrated: false);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ShopDbContext>();
        var migrator = db.GetService<IMigrator>();
        var migrations = db.Database.GetMigrations().ToList();
        var beforeCartLines = migrations[migrations.FindIndex(m => m.EndsWith("_CartLinesAndDeliveryTerms")) - 1];

        // A database as it was before BS-009: one user with an old cart holding one product.
        await migrator.MigrateAsync(beforeCartLines);
        await db.Database.ExecuteSqlRawAsync(
            """
            INSERT INTO "Places" ("Name", "NormalizedName", "PlaceType") VALUES ('Old Place', 'OLD PLACE', 'Restaurant');
            INSERT INTO "MenuCategories" ("PlaceId", "Name", "NormalizedName", "SortOrder")
                SELECT "Id", 'Old Category', 'OLD CATEGORY', 0 FROM "Places";
            INSERT INTO "Products" ("Name", "PriceInCents", "CategoryId")
                SELECT 'Old Product', 100, "Id" FROM "MenuCategories";
            INSERT INTO "AspNetUsers" ("Id", "UserName", "NormalizedUserName", "Email", "NormalizedEmail",
                "EmailConfirmed", "PhoneNumberConfirmed", "TwoFactorEnabled", "LockoutEnabled", "AccessFailedCount")
                VALUES ('old-user', 'old@example.com', 'OLD@EXAMPLE.COM', 'old@example.com', 'OLD@EXAMPLE.COM',
                    false, false, false, true, 0);
            INSERT INTO "Carts" ("Id", "UserId") VALUES ('11111111-1111-1111-1111-111111111111', 'old-user');
            INSERT INTO "CartItems" ("CartId", "ProductId", "Quantity")
                SELECT '11111111-1111-1111-1111-111111111111', "Id", 2 FROM "Products";
            """);

        await migrator.MigrateAsync();

        Assert.Empty(await db.Carts.ToListAsync());
        Assert.Empty(await db.CartLines.ToListAsync());
        Assert.Equal("Old Product", (await db.Products.SingleAsync()).Name);
        Assert.Single(await db.Users.ToListAsync());
        // Existing places keep accepting orders.
        Assert.True((await db.Places.SingleAsync()).IsAcceptingOrders);
    }
}
