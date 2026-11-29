using B2BShop.Api.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace B2BShop.Api.Tests;

/// <summary>Guards the test infrastructure itself (BS-017).</summary>
public class TestDatabaseTests
{
    [Fact]
    public async Task EachFactoryGetsItsOwnDatabase()
    {
        await using var first = new ShopApiFactory();
        await using var second = new ShopApiFactory();
        await first.StartDatabaseAsync();
        await second.StartDatabaseAsync();

        await first.SeedAsync(db => db.Places.Add(TestData.Place("Only In First")));

        Assert.Single(await PlacesAsync(first));
        Assert.Empty(await PlacesAsync(second));
    }

    [Fact]
    public async Task TemplateDatabaseIsFullyMigrated()
    {
        await using var factory = new ShopApiFactory();
        await factory.StartDatabaseAsync();

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ShopDbContext>();

        Assert.Empty(await db.Database.GetPendingMigrationsAsync());
        Assert.Equal(2, await db.Roles.CountAsync());
    }

    [Fact]
    public async Task EmptyDatabaseHasNoMigrations()
    {
        await using var factory = new ShopApiFactory();
        await factory.StartDatabaseAsync(migrated: false);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ShopDbContext>();

        Assert.Empty(await db.Database.GetAppliedMigrationsAsync());
    }

    private static async Task<List<string>> PlacesAsync(ShopApiFactory factory)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ShopDbContext>();
        return await db.Places.Select(place => place.Name).ToListAsync();
    }
}
