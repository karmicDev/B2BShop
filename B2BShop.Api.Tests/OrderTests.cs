using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using B2BShop.Api.Contracts;
using B2BShop.Api.Data;
using B2BShop.Api.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace B2BShop.Api.Tests;

public class OrderTests
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private static readonly CreateAddressRequest Home =
        new("Allerstraße", "7", "12049", "Berlin", 52.4776, 13.4245);

    private sealed record Shop(ShopApiFactory Factory, HttpClient Client, TestMenu Menu) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync()
        {
            Client.Dispose();
            await Factory.DisposeAsync();
        }
    }

    private static async Task<Shop> StartAsync()
    {
        var factory = new ShopApiFactory();
        await factory.StartDatabaseAsync();
        await factory.InitializeDatabaseAsync();
        var menu = await TestMenu.SeedAsync(factory);
        var client = await factory.CreateAuthenticatedClientAsync();
        return new Shop(factory, client, menu);
    }

    /// <summary>Cart with 2 × Large Margherita + Cheese (2 × 14.00) and 1 × Water (2.50): subtotal 30.50.</summary>
    private static async Task<CartResponse> FilledCartAsync(HttpClient client, TestMenu menu)
    {
        var cart = await CartAsync(client, menu.PlaceId);
        await AddAsync(client, cart.Id, menu.PizzaId, 2, menu.Large, menu.Cheese);
        return await AddAsync(client, cart.Id, menu.WaterId, 1);
    }

    private static async Task<CartResponse> CartAsync(HttpClient client, int placeId)
    {
        using var response = await client.PostAsJsonAsync("/api/carts", new CreateCartRequest(placeId));
        return (await response.Content.ReadFromJsonAsync<CartResponse>())!;
    }

    private static async Task<CartResponse> AddAsync(HttpClient client, Guid cartId, int productId, int quantity, params int[] choices)
    {
        using var response = await client.PostAsJsonAsync(
            $"/api/carts/{cartId}/lines", new AddCartLineRequest(productId, quantity, choices));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<CartResponse>())!;
    }

    private static async Task<HttpResponseMessage> CheckoutAsync(
        HttpClient client, Guid cartId, string? key, CreateAddressRequest? address = null, string? note = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/orders")
        {
            Content = JsonContent.Create(new CheckoutRequest(cartId, address ?? Home, note))
        };
        if (key is not null)
        {
            request.Headers.Add("Idempotency-Key", key);
        }

        return await client.SendAsync(request);
    }

    private static async Task<OrderResponse> ReadOrderAsync(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<OrderResponse>(Json))!;

    private static async Task AssertProblemAsync(HttpResponseMessage response, HttpStatusCode status, string? detail = null)
    {
        Assert.Equal(status, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>();
        Assert.False(string.IsNullOrWhiteSpace(problem?.Detail));
        if (detail is not null)
        {
            Assert.Equal(detail, problem!.Detail);
        }
    }

    private static async Task<int> CountOrdersAsync(ShopApiFactory factory)
    {
        using var scope = factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<ShopDbContext>().Orders.CountAsync();
    }

    private static async Task ChangeAsync(ShopApiFactory factory, Action<ShopDbContext> change)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ShopDbContext>();
        change(db);
        await db.SaveChangesAsync();
    }

    // ---------- Successful checkout ----------

    [Fact]
    public async Task Checkout_CreatesOrderWithSnapshotAndRemovesCart()
    {
        await using var shop = await StartAsync();
        var cart = await FilledCartAsync(shop.Client, shop.Menu);

        using var response = await CheckoutAsync(shop.Client, cart.Id, "order-1", note: "Ring twice");

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var order = await ReadOrderAsync(response);
        Assert.Equal($"/api/orders/{order.Id}", response.Headers.Location?.OriginalString);
        Assert.Equal(OrderStatus.Placed, order.Status);
        Assert.Equal("Bella Pizza", order.PlaceName);
        Assert.Equal("Ring twice", order.Note);
        Assert.Equal(("Allerstraße", "7", "12049"), (order.DeliveryAddress.Street, order.DeliveryAddress.HouseNumber, order.DeliveryAddress.PostalCode));

        // Same lines, prices and totals as the cart.
        Assert.Equal(cart.Lines.Select(l => (l.ProductName, l.Quantity, l.UnitPriceInCents, l.LineTotalInCents)),
            order.Lines.Select(l => (l.ProductName, l.Quantity, l.UnitPriceInCents, l.LineTotalInCents)));
        Assert.Equal(["Large", "Cheese"], order.Lines[0].Choices.Select(c => c.Name));
        Assert.Equal((cart.SubtotalInCents, cart.DeliveryFeeInCents, cart.TotalInCents),
            (order.SubtotalInCents, order.DeliveryFeeInCents, order.TotalInCents));
        Assert.Equal((3050L, 250L, 3300L), (order.SubtotalInCents, order.DeliveryFeeInCents, order.TotalInCents));

        // The cart is gone; asking for a cart for this place creates a new, empty one.
        using var oldCart = await shop.Client.GetAsync($"/api/carts/{cart.Id}");
        Assert.Equal(HttpStatusCode.NotFound, oldCart.StatusCode);
        var newCart = await CartAsync(shop.Client, shop.Menu.PlaceId);
        Assert.NotEqual(cart.Id, newCart.Id);
        Assert.Empty(newCart.Lines);
    }

    [Fact]
    public async Task Checkout_SnapshotDoesNotChangeWhenMenuChanges()
    {
        await using var shop = await StartAsync();
        var cart = await FilledCartAsync(shop.Client, shop.Menu);
        using var response = await CheckoutAsync(shop.Client, cart.Id, "order-1");
        var placed = await ReadOrderAsync(response);

        await ChangeAsync(shop.Factory, db =>
        {
            var pizza = db.Products.Single(p => p.Id == shop.Menu.PizzaId);
            pizza.Rename("Margherita Deluxe");
            pizza.ChangePrice(1500);
            pizza.SetAvailability(false);
            var cheese = db.OptionChoices.Single(c => c.Id == shop.Menu.Cheese);
            cheese.Rename("Vegan Cheese");
            cheese.ChangePriceDelta(400);
            db.Places.Single(p => p.Id == shop.Menu.PlaceId).Rename("Bella Pizza Neu");
        });

        var reloaded = await shop.Client.GetFromJsonAsync<OrderResponse>($"/api/orders/{placed.Id}", Json);

        Assert.NotNull(reloaded);
        Assert.Equal("Bella Pizza", reloaded.PlaceName);
        Assert.Equal("Margherita", reloaded.Lines[0].ProductName);
        Assert.Equal(["Large", "Cheese"], reloaded.Lines[0].Choices.Select(c => c.Name));
        Assert.Equal(1400, reloaded.Lines[0].UnitPriceInCents);
        Assert.Equal(placed.TotalInCents, reloaded.TotalInCents);
    }

    // ---------- Idempotency ----------

    [Fact]
    public async Task Checkout_SameKeyAndRequestReturnsSameOrder()
    {
        await using var shop = await StartAsync();
        var cart = await FilledCartAsync(shop.Client, shop.Menu);

        using var first = await CheckoutAsync(shop.Client, cart.Id, "retry-me");
        using var retry = await CheckoutAsync(shop.Client, cart.Id, "retry-me");

        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal(HttpStatusCode.OK, retry.StatusCode);
        Assert.Equal((await ReadOrderAsync(first)).Id, (await ReadOrderAsync(retry)).Id);
        Assert.Equal(1, await CountOrdersAsync(shop.Factory));
    }

    [Fact]
    public async Task Checkout_SameKeyDifferentRequestReturnsUnprocessable()
    {
        await using var shop = await StartAsync();
        var cart = await FilledCartAsync(shop.Client, shop.Menu);
        using var first = await CheckoutAsync(shop.Client, cart.Id, "used-key");
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);

        using var otherAddress = await CheckoutAsync(shop.Client, cart.Id, "used-key", Home with { HouseNumber = "9" });

        await AssertProblemAsync(otherAddress, HttpStatusCode.UnprocessableEntity,
            "This Idempotency-Key was already used for a different request.");
        Assert.Equal(1, await CountOrdersAsync(shop.Factory));
    }

    [Fact]
    public async Task Checkout_ParallelRequestsWithSameKeyCreateOneOrder()
    {
        await using var shop = await StartAsync();
        var cart = await FilledCartAsync(shop.Client, shop.Menu);

        var responses = await Task.WhenAll(Enumerable.Range(0, 10)
            .Select(_ => CheckoutAsync(shop.Client, cart.Id, "double-tap")));

        var ids = new List<Guid>();
        foreach (var response in responses)
        {
            using (response)
            {
                Assert.True(response.StatusCode is HttpStatusCode.Created or HttpStatusCode.OK,
                    $"Unexpected {(int)response.StatusCode}");
                ids.Add((await ReadOrderAsync(response)).Id);
            }
        }

        Assert.Single(ids.Distinct());
        Assert.Equal(1, responses.Count(r => r.StatusCode == HttpStatusCode.Created));
        Assert.Equal(1, await CountOrdersAsync(shop.Factory));
    }

    [Fact]
    public async Task Checkout_ParallelRequestsWithDifferentKeysCreateOneOrder()
    {
        await using var shop = await StartAsync();
        var cart = await FilledCartAsync(shop.Client, shop.Menu);

        var responses = await Task.WhenAll(Enumerable.Range(0, 5)
            .Select(i => CheckoutAsync(shop.Client, cart.Id, $"key-{i}")));

        Assert.Equal(1, responses.Count(r => r.StatusCode == HttpStatusCode.Created));
        Assert.All(responses.Where(r => r.StatusCode != HttpStatusCode.Created),
            r => Assert.Equal(HttpStatusCode.NotFound, r.StatusCode));
        Assert.Equal(1, await CountOrdersAsync(shop.Factory));
        foreach (var response in responses)
        {
            response.Dispose();
        }
    }

    [Fact]
    public async Task Checkout_InvalidIdempotencyKeyReturnsBadRequest()
    {
        await using var shop = await StartAsync();
        var cart = await FilledCartAsync(shop.Client, shop.Menu);

        foreach (var key in new string?[] { null, " ", new('k', 101) })
        {
            using var response = await CheckoutAsync(shop.Client, cart.Id, key);
            await AssertProblemAsync(response, HttpStatusCode.BadRequest,
                "The Idempotency-Key header is required (1 to 100 characters).");
        }

        Assert.Equal(0, await CountOrdersAsync(shop.Factory));
    }

    [Fact]
    public async Task Checkout_IdempotencyKeyIsPerUser()
    {
        await using var shop = await StartAsync();
        using var second = await shop.Factory.CreateAuthenticatedClientAsync("second@example.com");
        var firstCart = await FilledCartAsync(shop.Client, shop.Menu);
        var secondCart = await FilledCartAsync(second, shop.Menu);

        using var first = await CheckoutAsync(shop.Client, firstCart.Id, "same-key");
        using var other = await CheckoutAsync(second, secondCart.Id, "same-key");

        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal(HttpStatusCode.Created, other.StatusCode);
        Assert.Equal(2, await CountOrdersAsync(shop.Factory));
    }

    // ---------- Rejected checkouts ----------

    [Fact]
    public async Task Checkout_InvalidAddressReturnsBadRequest()
    {
        await using var shop = await StartAsync();
        var cart = await FilledCartAsync(shop.Client, shop.Menu);

        foreach (var address in new[] { Home with { PostalCode = "1204" }, Home with { Street = " " }, Home with { Latitude = 95 } })
        {
            using var response = await CheckoutAsync(shop.Client, cart.Id, Guid.NewGuid().ToString(), address);
            await AssertProblemAsync(response, HttpStatusCode.BadRequest);
        }

        using var tooLongNote = await CheckoutAsync(shop.Client, cart.Id, "note", note: new string('n', 501));
        await AssertProblemAsync(tooLongNote, HttpStatusCode.BadRequest, "The note must not be longer than 500 characters.");

        Assert.Equal(2, (await shop.Client.GetFromJsonAsync<CartResponse>($"/api/carts/{cart.Id}"))!.Lines.Count);
        Assert.Equal(0, await CountOrdersAsync(shop.Factory));
    }

    [Fact]
    public async Task Checkout_UnknownOrForeignCartReturnsNotFound()
    {
        await using var shop = await StartAsync();
        using var intruder = await shop.Factory.CreateAuthenticatedClientAsync("intruder@example.com");
        var cart = await FilledCartAsync(shop.Client, shop.Menu);

        using var unknown = await CheckoutAsync(shop.Client, Guid.NewGuid(), "unknown");
        using var foreign = await CheckoutAsync(intruder, cart.Id, "foreign");

        await AssertProblemAsync(unknown, HttpStatusCode.NotFound, "Cart not found.");
        await AssertProblemAsync(foreign, HttpStatusCode.NotFound, "Cart not found.");
        Assert.Equal(0, await CountOrdersAsync(shop.Factory));
    }

    [Fact]
    public async Task Checkout_EmptyCartReturnsBadRequest()
    {
        await using var shop = await StartAsync();
        var cart = await CartAsync(shop.Client, shop.Menu.PlaceId);

        using var response = await CheckoutAsync(shop.Client, cart.Id, "empty");

        await AssertProblemAsync(response, HttpStatusCode.BadRequest, "The cart is empty.");
    }

    [Fact]
    public async Task Checkout_PlaceNotAcceptingOrdersReturnsConflict()
    {
        await using var shop = await StartAsync();
        var cart = await FilledCartAsync(shop.Client, shop.Menu);
        await ChangeAsync(shop.Factory, db => db.Places.Single(p => p.Id == shop.Menu.PlaceId).SetAcceptingOrders(false));

        using var response = await CheckoutAsync(shop.Client, cart.Id, "closed");

        await AssertProblemAsync(response, HttpStatusCode.Conflict, "This place is not accepting orders right now.");
        Assert.Equal(2, (await shop.Client.GetFromJsonAsync<CartResponse>($"/api/carts/{cart.Id}"))!.Lines.Count);
    }

    [Fact]
    public async Task Checkout_UnavailableItemReturnsConflictAndKeepsCart()
    {
        await using var shop = await StartAsync();
        var cart = await FilledCartAsync(shop.Client, shop.Menu);
        await ChangeAsync(shop.Factory, db => db.OptionChoices.Single(c => c.Id == shop.Menu.Cheese).SetAvailability(false));

        using var response = await CheckoutAsync(shop.Client, cart.Id, "sold-out");

        await AssertProblemAsync(response, HttpStatusCode.Conflict, "Margherita: 'Cheese' is currently not available.");
        Assert.Equal(2, (await shop.Client.GetFromJsonAsync<CartResponse>($"/api/carts/{cart.Id}"))!.Lines.Count);
        Assert.Equal(0, await CountOrdersAsync(shop.Factory));
    }

    [Fact]
    public async Task Checkout_BelowMinimumReturnsConflict()
    {
        await using var shop = await StartAsync();
        var cart = await CartAsync(shop.Client, shop.Menu.PlaceId);
        await AddAsync(shop.Client, cart.Id, shop.Menu.WaterId, 2);

        using var response = await CheckoutAsync(shop.Client, cart.Id, "too-small");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("The minimum order of 15.00 EUR is not reached; 10.00 EUR are missing.",
            problem.RootElement.GetProperty("detail").GetString());
        Assert.Equal(1000, problem.RootElement.GetProperty("amountToMinimumInCents").GetInt64());
        Assert.Equal(1500, problem.RootElement.GetProperty("minimumOrderInCents").GetInt64());
        Assert.Single((await shop.Client.GetFromJsonAsync<CartResponse>($"/api/carts/{cart.Id}"))!.Lines);
    }

    // ---------- Reading orders ----------

    [Fact]
    public async Task Orders_AreOnlyVisibleToTheirOwner()
    {
        await using var shop = await StartAsync();
        using var other = await shop.Factory.CreateAuthenticatedClientAsync("other@example.com");

        using var first = await CheckoutAsync(shop.Client, (await FilledCartAsync(shop.Client, shop.Menu)).Id, "first");
        using var second = await CheckoutAsync(shop.Client, (await FilledCartAsync(shop.Client, shop.Menu)).Id, "second");
        using var othersOrder = await CheckoutAsync(other, (await FilledCartAsync(other, shop.Menu)).Id, "others");
        var firstOrder = await ReadOrderAsync(first);
        var secondOrder = await ReadOrderAsync(second);

        var mine = await shop.Client.GetFromJsonAsync<List<OrderResponse>>("/api/orders", Json);

        Assert.Equal([secondOrder.Id, firstOrder.Id], mine!.Select(o => o.Id));
        using var foreign = await other.GetAsync($"/api/orders/{firstOrder.Id}");
        await AssertProblemAsync(foreign, HttpStatusCode.NotFound, "Order not found.");
        Assert.Single((await other.GetFromJsonAsync<List<OrderResponse>>("/api/orders", Json))!);
    }

    [Fact]
    public async Task OrderEndpoints_WithoutLoginReturnUnauthorized()
    {
        await using var factory = new ShopApiFactory();
        await factory.StartDatabaseAsync();
        using var client = factory.CreateClient();

        using var checkout = await CheckoutAsync(client, Guid.NewGuid(), "anonymous");
        using var list = await client.GetAsync("/api/orders");
        using var single = await client.GetAsync($"/api/orders/{Guid.NewGuid()}");

        Assert.All(new[] { checkout, list, single }, r => Assert.Equal(HttpStatusCode.Unauthorized, r.StatusCode));
    }
}
