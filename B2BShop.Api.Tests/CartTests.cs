using System.Net;
using System.Net.Http.Json;
using B2BShop.Api.Contracts;
using B2BShop.Api.Data;
using B2BShop.Api.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace B2BShop.Api.Tests;

public class CartTests
{
    /// <summary>
    /// Bella Pizza (minimum order 15.00, delivery fee 2.50):
    /// Margherita 9.50 with "Size" (exactly 1: Small -1.00, Medium, Large +3.00)
    /// and "Extras" (up to 3: Cheese +1.50, Mushrooms +1.00, Olives +1.00, Basil 0);
    /// Water 2.50 without options. Sushi Bar sells Kappa Maki 4.50.
    /// </summary>
    private sealed record Menu(
        int PlaceId, int PizzaId, int WaterId, int OtherPlaceProductId,
        int Small, int Medium, int Large, int Cheese, int Mushrooms, int Olives, int Basil);

    private static async Task<Menu> SeedMenuAsync(ShopApiFactory factory, Action<Place>? configurePlace = null)
    {
        var place = TestData.Place("Bella Pizza");
        place.SetDeliveryTerms(minimumOrderInCents: 1500, deliveryFeeInCents: 250);
        configurePlace?.Invoke(place);

        var pizza = new Product(new MenuCategory(place, "Pizza"), "Margherita", 950);
        var size = pizza.AddOptionGroup("Size", 1, 1, sortOrder: 1);
        var small = size.AddChoice("Small", -100, 1);
        var medium = size.AddChoice("Medium", 0, 2);
        var large = size.AddChoice("Large", 300, 3);
        var extras = pizza.AddOptionGroup("Extras", 0, 3, sortOrder: 2);
        var cheese = extras.AddChoice("Cheese", 150, 1);
        var mushrooms = extras.AddChoice("Mushrooms", 100, 2);
        var olives = extras.AddChoice("Olives", 100, 3);
        var basil = extras.AddChoice("Basil", 0, 4);

        var water = new Product(new MenuCategory(place, "Drinks"), "Water", 250);
        var maki = new Product(new MenuCategory(TestData.Place("Sushi Bar"), "Maki"), "Kappa Maki", 450);

        await factory.SeedAsync(db => db.Products.AddRange(pizza, water, maki));

        return new Menu(place.Id, pizza.Id, water.Id, maki.Id,
            small.Id, medium.Id, large.Id, cheese.Id, mushrooms.Id, olives.Id, basil.Id);
    }

    private static async Task<(ShopApiFactory Factory, HttpClient Client, Menu Menu)> StartAsync(
        Action<Place>? configurePlace = null)
    {
        var factory = new ShopApiFactory();
        await factory.StartDatabaseAsync();
        await factory.InitializeDatabaseAsync();
        var menu = await SeedMenuAsync(factory, configurePlace);
        var client = await factory.CreateAuthenticatedClientAsync();
        return (factory, client, menu);
    }

    private static async Task<CartResponse> CreateCartAsync(HttpClient client, int placeId)
    {
        using var response = await client.PostAsJsonAsync("/api/carts", new CreateCartRequest(placeId));
        Assert.True(response.StatusCode is HttpStatusCode.Created or HttpStatusCode.OK,
            $"Create cart returned {(int)response.StatusCode}.");
        return (await response.Content.ReadFromJsonAsync<CartResponse>())!;
    }

    private static Task<HttpResponseMessage> AddAsync(
        HttpClient client, Guid cartId, int productId, int quantity, params int[] choiceIds) =>
        client.PostAsJsonAsync($"/api/carts/{cartId}/lines", new AddCartLineRequest(productId, quantity, choiceIds));

    private static async Task<CartResponse> AddOkAsync(
        HttpClient client, Guid cartId, int productId, int quantity, params int[] choiceIds)
    {
        using var response = await AddAsync(client, cartId, productId, quantity, choiceIds);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<CartResponse>())!;
    }

    private static async Task<CartResponse> GetCartAsync(HttpClient client, Guid cartId) =>
        (await client.GetFromJsonAsync<CartResponse>($"/api/carts/{cartId}"))!;

    private static async Task AssertProblemAsync(HttpResponseMessage response, HttpStatusCode status, string? detail = null)
    {
        Assert.Equal(status, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>();
        Assert.False(string.IsNullOrWhiteSpace(problem?.Detail));
        if (detail is not null)
        {
            Assert.Equal(detail, problem!.Detail);
        }
    }

    // ---------- Creating and finding carts ----------

    [Fact]
    public async Task CreateCart_IsGetOrCreatePerPlace()
    {
        var (factory, client, menu) = await StartAsync();
        await using var _ = factory;
        using var __ = client;

        using var first = await client.PostAsJsonAsync("/api/carts", new CreateCartRequest(menu.PlaceId));
        using var second = await client.PostAsJsonAsync("/api/carts", new CreateCartRequest(menu.PlaceId));

        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        var created = await first.Content.ReadFromJsonAsync<CartResponse>();
        var again = await second.Content.ReadFromJsonAsync<CartResponse>();
        Assert.Equal(created!.Id, again!.Id);
        Assert.Equal($"/api/carts/{created.Id}", first.Headers.Location?.OriginalString);

        Assert.Equal("Bella Pizza", created.PlaceName);
        Assert.Empty(created.Lines);

        var byPlace = await client.GetFromJsonAsync<CartResponse>($"/api/carts?placeId={menu.PlaceId}");
        Assert.Equal(created.Id, byPlace!.Id);

        using var otherPlace = await client.GetAsync("/api/carts?placeId=4711");
        await AssertProblemAsync(otherPlace, HttpStatusCode.NotFound, "Cart not found.");
    }

    [Fact]
    public async Task CreateCart_UnknownPlaceReturnsNotFound()
    {
        var (factory, client, _) = await StartAsync();
        await using var _f = factory;
        using var _c = client;

        using var response = await client.PostAsJsonAsync("/api/carts", new CreateCartRequest(4711));

        await AssertProblemAsync(response, HttpStatusCode.NotFound, "Place not found.");
    }

    [Fact]
    public async Task CreateCart_ConcurrentRequestsCreateOneCart()
    {
        var (factory, client, menu) = await StartAsync();
        await using var _f = factory;
        using var _c = client;

        var responses = await Task.WhenAll(Enumerable.Range(0, 10).Select(_ =>
            client.PostAsJsonAsync("/api/carts", new CreateCartRequest(menu.PlaceId))));

        var carts = new List<CartResponse>();
        foreach (var response in responses)
        {
            using (response)
            {
                Assert.True(response.StatusCode is HttpStatusCode.Created or HttpStatusCode.OK);
                carts.Add((await response.Content.ReadFromJsonAsync<CartResponse>())!);
            }
        }

        Assert.Single(carts.Select(cart => cart.Id).Distinct());
        Assert.Equal(1, responses.Count(r => r.StatusCode == HttpStatusCode.Created));
    }

    // ---------- Adding lines ----------

    [Fact]
    public async Task AddLine_MergesEqualConfigurations()
    {
        var (factory, client, menu) = await StartAsync();
        await using var _f = factory;
        using var _c = client;
        var cart = await CreateCartAsync(client, menu.PlaceId);

        await AddOkAsync(client, cart.Id, menu.PizzaId, 1, menu.Large, menu.Cheese, menu.Olives);
        // Same choices in another order: merged.
        await AddOkAsync(client, cart.Id, menu.PizzaId, 2, menu.Olives, menu.Large, menu.Cheese);
        // Different choices: a new line.
        await AddOkAsync(client, cart.Id, menu.PizzaId, 1, menu.Large);
        await AddOkAsync(client, cart.Id, menu.WaterId, 1);
        var result = await AddOkAsync(client, cart.Id, menu.WaterId, 4);

        Assert.Equal(3, result.Lines.Count);
        var loaded = result.Lines[0];
        Assert.Equal("Margherita", loaded.ProductName);
        Assert.Equal(3, loaded.Quantity);
        Assert.Equal(["Large", "Cheese", "Olives"], loaded.Choices.Select(c => c.Name));
        Assert.Equal(1, result.Lines[1].Quantity);
        Assert.Equal(["Large"], result.Lines[1].Choices.Select(c => c.Name));
        Assert.Equal(("Water", 5), (result.Lines[2].ProductName, result.Lines[2].Quantity));
    }

    [Fact]
    public async Task AddLine_MergedQuantityAbove99ReturnsBadRequest()
    {
        var (factory, client, menu) = await StartAsync();
        await using var _f = factory;
        using var _c = client;
        var cart = await CreateCartAsync(client, menu.PlaceId);
        await AddOkAsync(client, cart.Id, menu.WaterId, 98);

        using var tooMany = await AddAsync(client, cart.Id, menu.WaterId, 2);
        var exactly99 = await AddOkAsync(client, cart.Id, menu.WaterId, 1);

        await AssertProblemAsync(tooMany, HttpStatusCode.BadRequest, "Quantity must be between 1 and 99.");
        Assert.Equal(99, Assert.Single(exactly99.Lines).Quantity);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(100)]
    public async Task AddLine_InvalidQuantityReturnsBadRequest(int quantity)
    {
        var (factory, client, menu) = await StartAsync();
        await using var _f = factory;
        using var _c = client;
        var cart = await CreateCartAsync(client, menu.PlaceId);

        using var response = await AddAsync(client, cart.Id, menu.WaterId, quantity);

        await AssertProblemAsync(response, HttpStatusCode.BadRequest);
        Assert.Empty((await GetCartAsync(client, cart.Id)).Lines);
    }

    [Fact]
    public async Task AddLine_InvalidOptionsReturnBadRequest()
    {
        var (factory, client, menu) = await StartAsync();
        await using var _f = factory;
        using var _c = client;
        var cart = await CreateCartAsync(client, menu.PlaceId);

        (int[] Choices, string Detail)[] cases =
        [
            ([], "'Size' needs at least 1 choice(s)."),
            ([menu.Small, menu.Large], "'Size' allows at most 1 choice(s)."),
            ([menu.Medium, menu.Cheese, menu.Mushrooms, menu.Olives, menu.Basil], "'Extras' allows at most 3 choice(s)."),
            ([menu.Medium, menu.Cheese, menu.Cheese], $"Choice {menu.Cheese} was selected more than once."),
            ([menu.Medium, 999_999], "Choice 999999 does not belong to this product.")
        ];

        foreach (var (choices, detail) in cases)
        {
            using var response = await AddAsync(client, cart.Id, menu.PizzaId, 1, choices);
            await AssertProblemAsync(response, HttpStatusCode.BadRequest, detail);
        }

        using var waterWithChoice = await AddAsync(client, cart.Id, menu.WaterId, 1, menu.Cheese);
        await AssertProblemAsync(waterWithChoice, HttpStatusCode.BadRequest,
            $"Choice {menu.Cheese} does not belong to this product.");

        Assert.Empty((await GetCartAsync(client, cart.Id)).Lines);
    }

    [Fact]
    public async Task AddLine_UnavailableProductOrChoiceReturnsBadRequest()
    {
        var (factory, client, menu) = await StartAsync();
        await using var _f = factory;
        using var _c = client;
        var cart = await CreateCartAsync(client, menu.PlaceId);
        await ChangeMenuAsync(factory, db =>
        {
            db.OptionChoices.Single(c => c.Id == menu.Mushrooms).SetAvailability(false);
            db.Products.Single(p => p.Id == menu.WaterId).SetAvailability(false);
        });

        using var mushrooms = await AddAsync(client, cart.Id, menu.PizzaId, 1, menu.Medium, menu.Mushrooms);
        using var water = await AddAsync(client, cart.Id, menu.WaterId, 1);

        await AssertProblemAsync(mushrooms, HttpStatusCode.BadRequest, "'Mushrooms' is currently not available.");
        await AssertProblemAsync(water, HttpStatusCode.BadRequest, "'Water' is currently not available.");
    }

    [Fact]
    public async Task AddLine_ProductOfOtherPlaceReturnsBadRequest()
    {
        var (factory, client, menu) = await StartAsync();
        await using var _f = factory;
        using var _c = client;
        var cart = await CreateCartAsync(client, menu.PlaceId);

        using var response = await AddAsync(client, cart.Id, menu.OtherPlaceProductId, 1);

        await AssertProblemAsync(response, HttpStatusCode.BadRequest,
            "'Kappa Maki' is not on the menu of this cart's place.");
        Assert.Empty((await GetCartAsync(client, cart.Id)).Lines);
    }

    [Fact]
    public async Task AddLine_UnknownProductOrCartReturnsNotFound()
    {
        var (factory, client, menu) = await StartAsync();
        await using var _f = factory;
        using var _c = client;
        var cart = await CreateCartAsync(client, menu.PlaceId);

        using var unknownProduct = await AddAsync(client, cart.Id, 999_999, 1);
        using var unknownCart = await AddAsync(client, Guid.NewGuid(), menu.WaterId, 1);

        await AssertProblemAsync(unknownProduct, HttpStatusCode.NotFound, "Product not found.");
        await AssertProblemAsync(unknownCart, HttpStatusCode.NotFound, "Cart not found.");
    }

    [Fact]
    public async Task AddLine_TenConcurrentRequestsProduceOneLineWithQuantityTen()
    {
        var (factory, client, menu) = await StartAsync();
        await using var _f = factory;
        using var _c = client;
        var cart = await CreateCartAsync(client, menu.PlaceId);

        var responses = await Task.WhenAll(Enumerable.Range(0, 10).Select(_ =>
            AddAsync(client, cart.Id, menu.PizzaId, 1, menu.Large, menu.Cheese)));

        foreach (var response in responses)
        {
            using (response)
            {
                Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            }
        }

        var line = Assert.Single((await GetCartAsync(client, cart.Id)).Lines);
        Assert.Equal(10, line.Quantity);
    }

    [Fact]
    public async Task AddLine_PlaceNotAcceptingOrdersReturnsConflict()
    {
        var (factory, client, menu) = await StartAsync();
        await using var _f = factory;
        using var _c = client;
        var cart = await CreateCartAsync(client, menu.PlaceId);
        await ChangeMenuAsync(factory, db => db.Places.Single(p => p.Id == menu.PlaceId).SetAcceptingOrders(false));

        using var response = await AddAsync(client, cart.Id, menu.WaterId, 1);

        await AssertProblemAsync(response, HttpStatusCode.Conflict, "This place is not accepting orders right now.");
        Assert.False((await GetCartAsync(client, cart.Id)).IsAcceptingOrders);
    }

    // ---------- Changing and removing lines ----------

    [Fact]
    public async Task UpdateLine_ChangesQuantityAndOptions()
    {
        var (factory, client, menu) = await StartAsync();
        await using var _f = factory;
        using var _c = client;
        var cart = await CreateCartAsync(client, menu.PlaceId);
        var line = Assert.Single((await AddOkAsync(client, cart.Id, menu.PizzaId, 1, menu.Small, menu.Cheese)).Lines);

        using var response = await client.PutAsJsonAsync(
            $"/api/carts/{cart.Id}/lines/{line.Id}", new UpdateCartLineRequest(4, [menu.Large, menu.Basil]));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var updated = Assert.Single((await response.Content.ReadFromJsonAsync<CartResponse>())!.Lines);
        Assert.Equal(line.Id, updated.Id);
        Assert.Equal(4, updated.Quantity);
        Assert.Equal(["Large", "Basil"], updated.Choices.Select(c => c.Name));
    }

    [Fact]
    public async Task UpdateLine_ToExistingConfigurationMergesLines()
    {
        var (factory, client, menu) = await StartAsync();
        await using var _f = factory;
        using var _c = client;
        var cart = await CreateCartAsync(client, menu.PlaceId);
        await AddOkAsync(client, cart.Id, menu.PizzaId, 2, menu.Large);
        var lines = (await AddOkAsync(client, cart.Id, menu.PizzaId, 3, menu.Small)).Lines;
        var (largeLine, smallLine) = (lines[0], lines[1]);

        using var response = await client.PutAsJsonAsync(
            $"/api/carts/{cart.Id}/lines/{smallLine.Id}", new UpdateCartLineRequest(3, [menu.Large]));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var merged = Assert.Single((await response.Content.ReadFromJsonAsync<CartResponse>())!.Lines);
        Assert.Equal(largeLine.Id, merged.Id);
        Assert.Equal(5, merged.Quantity);
    }

    [Fact]
    public async Task UpdateLine_InvalidChangesLeaveLineUnchanged()
    {
        var (factory, client, menu) = await StartAsync();
        await using var _f = factory;
        using var _c = client;
        var cart = await CreateCartAsync(client, menu.PlaceId);
        var line = Assert.Single((await AddOkAsync(client, cart.Id, menu.PizzaId, 2, menu.Large)).Lines);
        var url = $"/api/carts/{cart.Id}/lines/{line.Id}";

        using var badQuantity = await client.PutAsJsonAsync(url, new UpdateCartLineRequest(0, [menu.Large]));
        using var badOptions = await client.PutAsJsonAsync(url, new UpdateCartLineRequest(2, []));

        await AssertProblemAsync(badQuantity, HttpStatusCode.BadRequest);
        await AssertProblemAsync(badOptions, HttpStatusCode.BadRequest, "'Size' needs at least 1 choice(s).");
        var unchanged = Assert.Single((await GetCartAsync(client, cart.Id)).Lines);
        Assert.Equal(2, unchanged.Quantity);
        Assert.Equal(["Large"], unchanged.Choices.Select(c => c.Name));
    }

    [Fact]
    public async Task UpdateLine_UnknownLineReturnsNotFound()
    {
        var (factory, client, menu) = await StartAsync();
        await using var _f = factory;
        using var _c = client;
        var cart = await CreateCartAsync(client, menu.PlaceId);

        using var response = await client.PutAsJsonAsync(
            $"/api/carts/{cart.Id}/lines/{Guid.NewGuid()}", new UpdateCartLineRequest(1, []));

        await AssertProblemAsync(response, HttpStatusCode.NotFound, "Cart line not found.");
    }

    [Fact]
    public async Task DeleteLine_RemovesOnlyThatLine()
    {
        var (factory, client, menu) = await StartAsync();
        await using var _f = factory;
        using var _c = client;
        var cart = await CreateCartAsync(client, menu.PlaceId);
        await AddOkAsync(client, cart.Id, menu.PizzaId, 1, menu.Large);
        var lines = (await AddOkAsync(client, cart.Id, menu.WaterId, 2)).Lines;

        using var first = await client.DeleteAsync($"/api/carts/{cart.Id}/lines/{lines[0].Id}");
        using var again = await client.DeleteAsync($"/api/carts/{cart.Id}/lines/{lines[0].Id}");

        Assert.Equal(HttpStatusCode.NoContent, first.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, again.StatusCode);
        var remaining = Assert.Single((await GetCartAsync(client, cart.Id)).Lines);
        Assert.Equal(("Water", 2), (remaining.ProductName, remaining.Quantity));
    }

    // ---------- Prices (BS-010) ----------

    [Fact]
    public async Task GetCart_ShowsCalculatedPrices()
    {
        var (factory, client, menu) = await StartAsync();
        await using var _f = factory;
        using var _c = client;
        var cart = await CreateCartAsync(client, menu.PlaceId);

        var empty = await GetCartAsync(client, cart.Id);
        Assert.Equal((0L, 0L, 0L, 1500L, 1500L), (empty.SubtotalInCents, empty.DeliveryFeeInCents,
            empty.TotalInCents, empty.MinimumOrderInCents, empty.AmountToMinimumInCents));

        // Large Margherita with cheese: 9.50 + 3.00 + 1.50 = 14.00, twice = 28.00
        await AddOkAsync(client, cart.Id, menu.PizzaId, 2, menu.Large, menu.Cheese);
        // Small Margherita: 9.50 - 1.00 = 8.50
        var result = await AddOkAsync(client, cart.Id, menu.PizzaId, 1, menu.Small);

        var large = result.Lines[0];
        Assert.Equal([300, 150], large.Choices.Select(c => c.PriceDeltaInCents));
        Assert.Equal(1400, large.UnitPriceInCents);
        Assert.Equal(2800, large.LineTotalInCents);
        Assert.True(large.IsAvailable);
        Assert.Equal((850L, 850L), (result.Lines[1].UnitPriceInCents, result.Lines[1].LineTotalInCents));

        Assert.Equal(3650, result.SubtotalInCents);
        Assert.Equal(250, result.DeliveryFeeInCents);
        Assert.Equal(3900, result.TotalInCents);
        Assert.Equal(0, result.AmountToMinimumInCents);
        Assert.True(result.MeetsMinimumOrder);
    }

    [Fact]
    public async Task GetCart_BelowMinimumShowsAmountMissing()
    {
        var (factory, client, menu) = await StartAsync();
        await using var _f = factory;
        using var _c = client;
        var cart = await CreateCartAsync(client, menu.PlaceId);

        var result = await AddOkAsync(client, cart.Id, menu.WaterId, 2);

        Assert.Equal(500, result.SubtotalInCents);
        Assert.Equal(750, result.TotalInCents);
        Assert.Equal(1000, result.AmountToMinimumInCents);
        Assert.False(result.MeetsMinimumOrder);
    }

    [Fact]
    public async Task GetCart_UsesCurrentMenuPrices()
    {
        var (factory, client, menu) = await StartAsync();
        await using var _f = factory;
        using var _c = client;
        var cart = await CreateCartAsync(client, menu.PlaceId);
        await AddOkAsync(client, cart.Id, menu.PizzaId, 1, menu.Large);

        await ChangeMenuAsync(factory, db =>
        {
            db.Products.Single(p => p.Id == menu.PizzaId).ChangePrice(1000);
            db.OptionChoices.Single(c => c.Id == menu.Large).ChangePriceDelta(400);
        });

        var line = Assert.Single((await GetCartAsync(client, cart.Id)).Lines);
        Assert.Equal(1400, line.UnitPriceInCents);
    }

    [Fact]
    public async Task GetCart_MarksLinesThatBecameUnavailable()
    {
        var (factory, client, menu) = await StartAsync();
        await using var _f = factory;
        using var _c = client;
        var cart = await CreateCartAsync(client, menu.PlaceId);
        await AddOkAsync(client, cart.Id, menu.PizzaId, 1, menu.Medium, menu.Olives);
        await AddOkAsync(client, cart.Id, menu.WaterId, 1);

        await ChangeMenuAsync(factory, db => db.OptionChoices.Single(c => c.Id == menu.Olives).SetAvailability(false));

        var lines = (await GetCartAsync(client, cart.Id)).Lines;
        Assert.False(lines[0].IsAvailable);
        Assert.True(lines[1].IsAvailable);
    }

    // ---------- Authentication and ownership ----------

    [Fact]
    public async Task CartEndpoints_WithoutLoginReturnUnauthorized()
    {
        await using var factory = new ShopApiFactory();
        await factory.StartDatabaseAsync();
        await factory.InitializeDatabaseAsync();
        using var client = factory.CreateClient();
        var cartUrl = $"/api/carts/{Guid.NewGuid()}";
        var lineUrl = $"{cartUrl}/lines/{Guid.NewGuid()}";

        HttpResponseMessage[] responses =
        [
            await client.PostAsJsonAsync("/api/carts", new CreateCartRequest(1)),
            await client.GetAsync("/api/carts?placeId=1"),
            await client.GetAsync(cartUrl),
            await client.PostAsJsonAsync($"{cartUrl}/lines", new AddCartLineRequest(1, 1, [])),
            await client.PutAsJsonAsync(lineUrl, new UpdateCartLineRequest(1, [])),
            await client.DeleteAsync(lineUrl)
        ];

        Assert.All(responses, response => Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode));
        foreach (var response in responses)
        {
            response.Dispose();
        }
    }

    [Fact]
    public async Task CartOfAnotherUser_CannotBeReadOrChanged()
    {
        var (factory, owner, menu) = await StartAsync();
        await using var _f = factory;
        using var _o = owner;
        using var intruder = await factory.CreateAuthenticatedClientAsync("intruder@example.com");
        var cart = await CreateCartAsync(owner, menu.PlaceId);
        var line = Assert.Single((await AddOkAsync(owner, cart.Id, menu.WaterId, 3)).Lines);
        var lineUrl = $"/api/carts/{cart.Id}/lines/{line.Id}";

        using var get = await intruder.GetAsync($"/api/carts/{cart.Id}");
        using var add = await AddAsync(intruder, cart.Id, menu.WaterId, 1);
        using var update = await intruder.PutAsJsonAsync(lineUrl, new UpdateCartLineRequest(1, []));
        using var delete = await intruder.DeleteAsync(lineUrl);

        foreach (var response in new[] { get, add, update, delete })
        {
            await AssertProblemAsync(response, HttpStatusCode.NotFound, "Cart not found.");
        }

        // The intruder gets an own, separate cart for the same place.
        var intruderCart = await CreateCartAsync(intruder, menu.PlaceId);
        Assert.NotEqual(cart.Id, intruderCart.Id);

        var unchanged = Assert.Single((await GetCartAsync(owner, cart.Id)).Lines);
        Assert.Equal(3, unchanged.Quantity);
    }

    private static async Task ChangeMenuAsync(ShopApiFactory factory, Action<ShopDbContext> change)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ShopDbContext>();
        change(db);
        await db.SaveChangesAsync();
    }
}
