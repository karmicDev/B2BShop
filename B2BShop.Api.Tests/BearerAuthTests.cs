using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using B2BShop.Api.Auth;
using B2BShop.Api.Contracts;
using B2BShop.Api.Models;
using Microsoft.AspNetCore.Authentication.BearerToken;

namespace B2BShop.Api.Tests;

/// <summary>Native clients (the iOS app) authenticate with bearer tokens, not cookies.</summary>
public class BearerAuthTests
{
    private record CurrentUser(string Id, string Email, List<string> Roles);

    [Fact]
    public async Task BearerLogin_AccessTokenAuthenticatesRequests()
    {
        await using var factory = new ShopApiFactory();
        await factory.StartDatabaseAsync();
        await factory.InitializeDatabaseAsync(new Product(1, "Water", 250));
        var (client, tokens) = await factory.CreateBearerClientAsync();
        using var _ = client;

        Assert.Equal("Bearer", tokens.TokenType);
        Assert.False(string.IsNullOrWhiteSpace(tokens.AccessToken));
        Assert.False(string.IsNullOrWhiteSpace(tokens.RefreshToken));
        Assert.True(tokens.ExpiresIn > 0);

        using var withoutToken = await client.GetAsync("/api/auth/me");
        Assert.Equal(HttpStatusCode.Unauthorized, withoutToken.StatusCode);

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokens.AccessToken);
        var me = await client.GetFromJsonAsync<CurrentUser>("/api/auth/me");

        Assert.NotNull(me);
        Assert.Equal("ios-user@example.com", me.Email);
        Assert.Empty(me.Roles);

        using var cart = await client.PostAsJsonAsync("/api/carts", new CreateCartRequest(factory.TestPlaceId));
        Assert.Equal(HttpStatusCode.Created, cart.StatusCode);
    }

    [Fact]
    public async Task Refresh_ReturnsNewAccessTokenThatWorks()
    {
        await using var factory = new ShopApiFactory();
        await factory.StartDatabaseAsync();
        await factory.InitializeDatabaseAsync();
        var (client, tokens) = await factory.CreateBearerClientAsync();
        using var _ = client;

        using var refreshResponse = await client.PostAsJsonAsync(
            "/api/auth/refresh", new { refreshToken = tokens.RefreshToken });

        Assert.Equal(HttpStatusCode.OK, refreshResponse.StatusCode);
        var refreshed = await refreshResponse.Content.ReadFromJsonAsync<AccessTokenResponse>();
        Assert.NotNull(refreshed);
        Assert.False(string.IsNullOrWhiteSpace(refreshed.AccessToken));

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", refreshed.AccessToken);
        using var me = await client.GetAsync("/api/auth/me");
        Assert.Equal(HttpStatusCode.OK, me.StatusCode);
    }

    [Fact]
    public async Task InvalidTokens_AreRejected()
    {
        await using var factory = new ShopApiFactory();
        await factory.StartDatabaseAsync();
        await factory.InitializeDatabaseAsync();
        using var client = factory.CreateClient();

        using var refresh = await client.PostAsJsonAsync(
            "/api/auth/refresh", new { refreshToken = "not-a-refresh-token" });
        Assert.Equal(HttpStatusCode.Unauthorized, refresh.StatusCode);

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "not-an-access-token");
        using var me = await client.GetAsync("/api/auth/me");
        Assert.Equal(HttpStatusCode.Unauthorized, me.StatusCode);
        // Even responses produced by the auth middleware use Problem Details (BS-002).
        Assert.Equal("application/problem+json", me.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task CurrentUser_ListsRoles()
    {
        await using var factory = new ShopApiFactory();
        await factory.StartDatabaseAsync();
        await factory.InitializeDatabaseAsync();
        using var admin = await factory.CreateAdminClientAsync();

        var me = await admin.GetFromJsonAsync<CurrentUser>("/api/auth/me");

        Assert.NotNull(me);
        Assert.Equal([Roles.Admin], me.Roles);
    }
}
