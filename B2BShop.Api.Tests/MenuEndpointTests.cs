using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using B2BShop.Api.Contracts;
using B2BShop.Api.Models;
using Microsoft.AspNetCore.Mvc;

namespace B2BShop.Api.Tests;

public class MenuEndpointTests
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private static async Task<MenuResponse> GetMenuAsync(ShopApiFactory factory, int placeId)
    {
        using var client = factory.CreateClient();
        using var response = await client.GetAsync($"/api/places/{placeId}/menu");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<MenuResponse>(Json))!;
    }

    [Fact]
    public async Task GetMenu_ReturnsCategoriesAndProductsInSortOrder()
    {
        await using var factory = new ShopApiFactory();
        await factory.StartDatabaseAsync();
        await factory.InitializeDatabaseAsync();

        var place = TestData.Place("Bella Pizza");
        var drinks = new MenuCategory(place, "Drinks", sortOrder: 2);
        var pizza = new MenuCategory(place, "Pizza", sortOrder: 1);
        var desserts = new MenuCategory(place, "Desserts", sortOrder: 2); // same sort order as Drinks
        await factory.SeedAsync(db => db.Products.AddRange(
            new Product(drinks, "Water", 250, sortOrder: 1),
            new Product(pizza, "Salami", 1050, sortOrder: 2),
            new Product(pizza, "Margherita", 950,
                description: "Tomato, mozzarella",
                imageUrl: "https://images.example.com/margherita.jpg",
                dietaryFlags: DietaryFlags.Vegetarian, sortOrder: 1),
            new Product(pizza, "Funghi", 1000, sortOrder: 2), // same sort order as Salami
            new Product(desserts, "Tiramisu", 650)));

        var menu = await GetMenuAsync(factory, place.Id);

        Assert.Equal("Bella Pizza", menu.Place.Name);
        // Sort order first, then name.
        Assert.Equal(["Pizza", "Desserts", "Drinks"], menu.Categories.Select(c => c.Name));
        Assert.Equal(["Margherita", "Funghi", "Salami"], menu.Categories[0].Products.Select(p => p.Name));

        var margherita = menu.Categories[0].Products[0];
        Assert.Equal(950, margherita.PriceInCents);
        Assert.Equal("Tomato, mozzarella", margherita.Description);
        Assert.Equal("https://images.example.com/margherita.jpg", margherita.ImageUrl);
        Assert.Equal(["Vegetarian"], margherita.Dietary);
        Assert.True(margherita.IsAvailable);
        Assert.Empty(margherita.OptionGroups);
    }

    [Fact]
    public async Task GetMenu_IncludesUnavailableProductsMarked()
    {
        await using var factory = new ShopApiFactory();
        await factory.StartDatabaseAsync();
        await factory.InitializeDatabaseAsync();

        var category = TestData.Category();
        var soldOut = new Product(category, "Calzone", 1200);
        soldOut.SetAvailability(false);
        await factory.SeedAsync(db => db.Products.AddRange(new Product(category, "Margherita", 950), soldOut));

        var menu = await GetMenuAsync(factory, category.PlaceId);

        var products = Assert.Single(menu.Categories).Products;
        Assert.False(products.Single(p => p.Name == "Calzone").IsAvailable);
        Assert.True(products.Single(p => p.Name == "Margherita").IsAvailable);
    }

    [Fact]
    public async Task GetMenu_OmitsEmptyCategories()
    {
        await using var factory = new ShopApiFactory();
        await factory.StartDatabaseAsync();
        await factory.InitializeDatabaseAsync();

        var place = TestData.Place();
        var pizza = new MenuCategory(place, "Pizza");
        await factory.SeedAsync(db =>
        {
            db.MenuCategories.Add(new MenuCategory(place, "Coming Soon"));
            db.Products.Add(new Product(pizza, "Margherita", 950));
        });

        var menu = await GetMenuAsync(factory, place.Id);

        Assert.Equal(["Pizza"], menu.Categories.Select(c => c.Name));
    }

    [Fact]
    public async Task GetMenu_OnlyContainsThisPlace()
    {
        await using var factory = new ShopApiFactory();
        await factory.StartDatabaseAsync();
        await factory.InitializeDatabaseAsync();

        var bella = TestData.Place("Bella Pizza");
        var sushi = TestData.Place("Sushi Bar");
        await factory.SeedAsync(db => db.Products.AddRange(
            new Product(new MenuCategory(bella, "Pizza"), "Margherita", 950),
            new Product(new MenuCategory(sushi, "Maki"), "Kappa Maki", 450)));

        var menu = await GetMenuAsync(factory, bella.Id);

        var product = Assert.Single(Assert.Single(menu.Categories).Products);
        Assert.Equal("Margherita", product.Name);
    }

    [Fact]
    public async Task GetMenu_UnknownPlaceReturnsNotFound()
    {
        await using var factory = new ShopApiFactory();
        await factory.StartDatabaseAsync();
        await factory.InitializeDatabaseAsync();
        using var client = factory.CreateClient();

        using var response = await client.GetAsync("/api/places/4711/menu");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>();
        Assert.Equal("Place not found.", problem?.Detail);
    }

    [Fact]
    public async Task GetMenu_ForPlaceWithoutMenuReturnsEmptyCategories()
    {
        await using var factory = new ShopApiFactory();
        await factory.StartDatabaseAsync();
        await factory.InitializeDatabaseAsync();
        var place = TestData.Place();
        await factory.SeedAsync(db => db.Places.Add(place));

        var menu = await GetMenuAsync(factory, place.Id);

        Assert.Empty(menu.Categories);
    }

    [Fact]
    public async Task GetMenu_IncludesOptionGroups()
    {
        await using var factory = new ShopApiFactory();
        await factory.StartDatabaseAsync();
        await factory.InitializeDatabaseAsync();

        var pizza = TestData.Product();
        var extras = pizza.AddOptionGroup("Extras", 0, 3, sortOrder: 2);
        extras.AddChoice("Mushrooms", 100, sortOrder: 2);
        extras.AddChoice("Cheese", 150, sortOrder: 1).SetAvailability(false);
        var size = pizza.AddOptionGroup("Size", 1, 1, sortOrder: 1);
        size.AddChoice("Large", 300, sortOrder: 2);
        size.AddChoice("Small", -100, sortOrder: 1);
        await factory.SeedAsync(db => db.Products.Add(pizza));

        var menu = await GetMenuAsync(factory, pizza.Category.PlaceId);

        var groups = menu.Categories.Single().Products.Single().OptionGroups;
        Assert.Equal(["Size", "Extras"], groups.Select(g => g.Name));
        Assert.Equal((1, 1), (groups[0].MinSelections, groups[0].MaxSelections));
        Assert.Equal(["Small", "Large"], groups[0].Choices.Select(c => c.Name));
        Assert.Equal([-100, 300], groups[0].Choices.Select(c => c.PriceDeltaInCents));
        Assert.Equal(["Cheese", "Mushrooms"], groups[1].Choices.Select(c => c.Name));
        Assert.False(groups[1].Choices[0].IsAvailable);
        Assert.All(groups.SelectMany(g => g.Choices), c => Assert.True(c.Id > 0));
    }
}
