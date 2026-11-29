using B2BShop.Api.Data;
using B2BShop.Api.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace B2BShop.Api.Tests;

public class MenuPersistenceTests
{
    [Fact]
    public async Task Product_PersistsAllMenuFields()
    {
        await using var factory = new ShopApiFactory();
        await factory.StartDatabaseAsync();
        await factory.InitializeDatabaseAsync();

        var product = new Product(
            TestData.Category(), "Vegan Bowl", 1150,
            description: "Quinoa, tofu, greens",
            imageUrl: "https://images.example.com/bowl.jpg",
            dietaryFlags: DietaryFlags.Vegan | DietaryFlags.Vegetarian | DietaryFlags.GlutenFree,
            sortOrder: 4);
        product.SetAvailability(false);
        await factory.SeedAsync(db => db.Products.Add(product));

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ShopDbContext>();
        var loaded = await db.Products.AsNoTracking().Include(p => p.Category).SingleAsync();

        Assert.Equal("Vegan Bowl", loaded.Name);
        Assert.Equal(1150, loaded.PriceInCents);
        Assert.Equal("Quinoa, tofu, greens", loaded.Description);
        Assert.Equal("https://images.example.com/bowl.jpg", loaded.ImageUrl);
        Assert.Equal(DietaryFlags.Vegan | DietaryFlags.Vegetarian | DietaryFlags.GlutenFree, loaded.DietaryFlags);
        Assert.False(loaded.IsAvailable);
        Assert.Equal(4, loaded.SortOrder);
        Assert.Equal("Pizza", loaded.Category.Name);
    }

    [Fact]
    public async Task CategoryName_IsUniquePerPlace()
    {
        await using var factory = new ShopApiFactory();
        await factory.StartDatabaseAsync();
        await factory.InitializeDatabaseAsync();

        var bellaPizza = TestData.Place("Bella Pizza");
        var otherPlace = TestData.Place("Pasta Palace");
        await factory.SeedAsync(db =>
        {
            db.MenuCategories.Add(new MenuCategory(bellaPizza, "Pizza"));
            db.Places.Add(otherPlace);
        });

        // Same name in another place is fine.
        await factory.SeedAsync(db =>
        {
            db.Attach(otherPlace);
            db.MenuCategories.Add(new MenuCategory(otherPlace, "Pizza"));
        });

        // Same name (ignoring case and spaces) in the same place is rejected by the unique index.
        var exception = await Assert.ThrowsAsync<DbUpdateException>(() => factory.SeedAsync(db =>
        {
            db.Attach(bellaPizza);
            db.MenuCategories.Add(new MenuCategory(bellaPizza, "  PIZZA "));
        }));
        var postgres = Assert.IsType<PostgresException>(exception.InnerException);
        Assert.Equal(PostgresErrorCodes.UniqueViolation, postgres.SqlState);
        Assert.Equal("IX_MenuCategories_PlaceId_NormalizedName", postgres.ConstraintName);
    }

    [Fact]
    public async Task Product_RequiresCategory()
    {
        await using var factory = new ShopApiFactory();
        await factory.StartDatabaseAsync();
        await factory.InitializeDatabaseAsync();

        // The fixture constructor creates a product without a category.
        var exception = await Assert.ThrowsAsync<DbUpdateException>(() =>
            factory.SeedAsync(db => db.Products.Add(new Product(1, "Orphan", 100))));

        var postgres = Assert.IsType<PostgresException>(exception.InnerException);
        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, postgres.SqlState);
    }

    [Fact]
    public async Task OptionGroups_PersistWithProduct()
    {
        await using var factory = new ShopApiFactory();
        await factory.StartDatabaseAsync();
        await factory.InitializeDatabaseAsync();

        var pizza = TestData.Product();
        var size = pizza.AddOptionGroup("Size", 1, 1, sortOrder: 1);
        size.AddChoice("Small", -100, sortOrder: 1);
        size.AddChoice("Large", 300, sortOrder: 2).SetAvailability(false);
        pizza.AddOptionGroup("Extras", 0, 3, sortOrder: 2).AddChoice("Cheese", 150);
        await factory.SeedAsync(db => db.Products.Add(pizza));

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ShopDbContext>();
        var loaded = await db.Products.AsNoTracking()
            .Include(p => p.OptionGroups).ThenInclude(g => g.Choices)
            .SingleAsync();

        var loadedSize = loaded.OptionGroups.Single(g => g.Name == "Size");
        Assert.Equal((1, 1), (loadedSize.MinSelections, loadedSize.MaxSelections));
        Assert.Equal([-100, 300], loadedSize.Choices.OrderBy(c => c.SortOrder).Select(c => c.PriceDeltaInCents));
        Assert.False(loadedSize.Choices.Single(c => c.Name == "Large").IsAvailable);
        Assert.Equal(3, loaded.OptionGroups.Single(g => g.Name == "Extras").MaxSelections);
        Assert.All(loaded.OptionGroups.SelectMany(g => g.Choices), c => Assert.True(c.Id > 0));
    }

    [Fact]
    public async Task OptionGroupLimits_AreAlsoCheckedByTheDatabase()
    {
        await using var factory = new ShopApiFactory();
        await factory.StartDatabaseAsync();
        await factory.InitializeDatabaseAsync();
        var pizza = TestData.Product();
        await factory.SeedAsync(db => db.Products.Add(pizza));

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ShopDbContext>();

        // Bypasses the domain on purpose: the check constraint is the last line of defence.
        var exception = await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlInterpolatedAsync(
            $"""INSERT INTO "OptionGroups" ("ProductId", "Name", "MinSelections", "MaxSelections", "SortOrder") VALUES ({pizza.Id}, 'Broken', 3, 1, 0)"""));
        Assert.Equal(PostgresErrorCodes.CheckViolation, exception.SqlState);
    }
}
