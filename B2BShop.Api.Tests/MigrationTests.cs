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
}
