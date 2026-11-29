using System.Net;
using System.Text.Json;

namespace B2BShop.Api.Tests;

public class OpenApiTests
{
    [Fact]
    public async Task OpenApiDocument_DescribesTheApi()
    {
        await using var factory = new ShopApiFactory();
        await factory.StartDatabaseAsync();
        using var client = factory.CreateClient();

        using var response = await client.GetAsync("/openapi/v1.json");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var paths = document.RootElement.GetProperty("paths");
        foreach (var path in new[] { "/api/places", "/api/places/{id}", "/api/places/{id}/menu", "/api/carts", "/api/auth/login" })
        {
            Assert.True(paths.TryGetProperty(path, out _), $"OpenAPI document is missing {path}.");
        }
    }
}
