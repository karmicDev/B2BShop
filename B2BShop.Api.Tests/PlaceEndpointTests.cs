using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using B2BShop.Api.Contracts;
using B2BShop.Api.Models;
using Microsoft.AspNetCore.Mvc;

namespace B2BShop.Api.Tests;

public class PlaceEndpointTests
{
    // The API sends PlaceType as text ("Restaurant"); the test must read it the same way.
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private static CreatePlaceRequest ValidRequest(string name = "  Pizza Roma  ") =>
        new(name, PlaceType.Restaurant,
            new CreateAddressRequest("Berliner Str.", "100", "12049", "Berlin", 52.52, 13.405));

    [Fact]
    public async Task CreatePlace_AsAdmin_ReturnsCreatedPlaceWithTrimmedName()
    {
        // Arrange
        await using var factory = new ShopApiFactory();
        await factory.StartDatabaseAsync();
        await factory.InitializeDatabaseAsync();
        using var client = await factory.CreateAdminClientAsync();

        // Act
        using var createResponse = await client.PostAsJsonAsync("/api/places", ValidRequest(), Json);

        // Assert
        Assert.Equal(HttpStatusCode.Created, createResponse.StatusCode);

        var location = createResponse.Headers.Location;
        Assert.NotNull(location);

        using var getResponse = await client.GetAsync(location);
        Assert.Equal(HttpStatusCode.OK, getResponse.StatusCode);

        var place = await getResponse.Content.ReadFromJsonAsync<PlaceResponse>(Json);
        Assert.NotNull(place);
        Assert.Equal("Pizza Roma", place.Name);
        Assert.Equal(PlaceType.Restaurant, place.Type);

        Assert.NotNull(place.Address);
        Assert.Equal("12049", place.Address.PostalCode);
        Assert.Equal("DE", place.Address.CountryCode);
        Assert.Equal(52.52, place.Address.Latitude);
        Assert.Equal(13.405, place.Address.Longitude);
    }

    [Fact]
    public async Task CreatePlace_WithoutLogin_ReturnsUnauthorized()
    {
        await using var factory = new ShopApiFactory();
        await factory.StartDatabaseAsync();
        await factory.InitializeDatabaseAsync();
        using var client = factory.CreateClient();

        using var response = await client.PostAsJsonAsync("/api/places", ValidRequest(), Json);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task CreatePlace_AsCustomer_ReturnsForbiddenAndStoresNothing()
    {
        await using var factory = new ShopApiFactory();
        await factory.StartDatabaseAsync();
        await factory.InitializeDatabaseAsync();
        using var client = await factory.CreateAuthenticatedClientAsync();

        using var response = await client.PostAsJsonAsync("/api/places", ValidRequest(), Json);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        var places = await client.GetFromJsonAsync<List<PlaceResponse>>("/api/places", Json);
        Assert.NotNull(places);
        Assert.Empty(places);
    }

    [Fact]
    public async Task CreatePlace_WithInvalidInput_ReturnsBadRequestProblemAndStoresNothing()
    {
        await using var factory = new ShopApiFactory();
        await factory.StartDatabaseAsync();
        await factory.InitializeDatabaseAsync();
        using var client = await factory.CreateAdminClientAsync();

        var address = new CreateAddressRequest("Berliner Str.", "100", "12049", "Berlin", 52.52, 13.405);
        CreatePlaceRequest[] invalidRequests =
        [
            new("Missing Address", PlaceType.Restaurant, null),
            new("   ", PlaceType.Restaurant, address),
            new("Bad Postal Code", PlaceType.Restaurant, address with { PostalCode = "1204" }),
            new("Letters In Postal Code", PlaceType.Restaurant, address with { PostalCode = "12a49" }),
            new("Bad Latitude", PlaceType.Restaurant, address with { Latitude = 91 }),
            new("Bad Longitude", PlaceType.Restaurant, address with { Longitude = -180.5 }),
            new("Blank Street", PlaceType.Restaurant, address with { Street = " " })
        ];

        foreach (var request in invalidRequests)
        {
            using var response = await client.PostAsJsonAsync("/api/places", request, Json);

            Assert.True(response.StatusCode == HttpStatusCode.BadRequest,
                $"'{request.Name}' returned {(int)response.StatusCode}, expected 400.");
            Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
            var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>();
            Assert.False(string.IsNullOrWhiteSpace(problem?.Detail));
        }

        var places = await client.GetFromJsonAsync<List<PlaceResponse>>("/api/places", Json);
        Assert.NotNull(places);
        Assert.Empty(places);
    }

    [Fact]
    public async Task CreatePlace_WithNameThatNormalizesToExistingName_ReturnsConflict()
    {
        await using var factory = new ShopApiFactory();
        await factory.StartDatabaseAsync();
        await factory.InitializeDatabaseAsync();
        using var client = await factory.CreateAdminClientAsync();

        using var first = await client.PostAsJsonAsync("/api/places", ValidRequest("Pizza Roma"), Json);
        using var duplicate = await client.PostAsJsonAsync("/api/places", ValidRequest("  PIZZA roma "), Json);

        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
        var places = await client.GetFromJsonAsync<List<PlaceResponse>>("/api/places", Json);
        Assert.Single(places!);
    }

    [Fact]
    public async Task ListPlaces_IsPublicAndSortedByName()
    {
        await using var factory = new ShopApiFactory();
        await factory.StartDatabaseAsync();
        await factory.InitializeDatabaseAsync();
        using var admin = await factory.CreateAdminClientAsync();
        using var anonymous = factory.CreateClient();

        var empty = await anonymous.GetFromJsonAsync<List<PlaceResponse>>("/api/places", Json);
        Assert.NotNull(empty);
        Assert.Empty(empty);

        foreach (var name in new[] { "Zeit für Brot", "Ali Baba", "mustafa's" })
        {
            using var response = await admin.PostAsJsonAsync("/api/places", ValidRequest(name), Json);
            Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        }

        var places = await anonymous.GetFromJsonAsync<List<PlaceResponse>>("/api/places", Json);
        Assert.NotNull(places);
        Assert.Equal(["Ali Baba", "mustafa's", "Zeit für Brot"], places.Select(place => place.Name));
    }

    [Fact]
    public async Task GetPlace_WithUnknownId_ReturnsNotFoundProblem()
    {
        await using var factory = new ShopApiFactory();
        await factory.StartDatabaseAsync();
        await factory.InitializeDatabaseAsync();
        using var client = factory.CreateClient();

        using var response = await client.GetAsync("/api/places/4711");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>();
        Assert.Equal("Place not found.", problem?.Detail);
    }
}
