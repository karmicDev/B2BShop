using B2BShop.Api.Auth;
using B2BShop.Api.Data;
using B2BShop.Api.Models;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Authentication.BearerToken;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace B2BShop.Api.Tests;

public class ShopApiFactory : WebApplicationFactory<Program>
{
    private string? _connectionString;

    /// <summary>
    /// Creates this test's own database on the shared test server (see <see cref="TestDatabaseServer"/>).
    /// </summary>
    /// <param name="migrated">
    /// True (default): all migrations are already applied. False: an empty database, for migration tests.
    /// </param>
    public async Task StartDatabaseAsync(bool migrated = true)
    {
        _connectionString = await TestDatabaseServer.CreateDatabaseAsync(migrated);
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");

        builder.ConfigureServices(services =>
        {
            services.RemoveAll<ShopDbContext>();
            services.RemoveAll<DbContextOptions<ShopDbContext>>();
            services.RemoveAll<
                IDbContextOptionsConfiguration<ShopDbContext>>();

            services.AddDbContext<ShopDbContext>(options =>
                options.UseNpgsql(_connectionString
                    ?? throw new InvalidOperationException("Call StartDatabaseAsync before using the factory.")));
        });
    }

    /// <summary>ID of the place that <see cref="InitializeDatabaseAsync"/> puts its products into.</summary>
    public int TestPlaceId { get; private set; }

    /// <summary>
    /// Applies all migrations. Products passed in are put into a test place
    /// ("Test Place", category "Test Category"), because every product needs a category.
    /// </summary>
    public async Task InitializeDatabaseAsync(params Product[] products)
    {
        using var scope = Services.CreateScope();

        var context = scope.ServiceProvider
            .GetRequiredService<ShopDbContext>();

        await context.Database.MigrateAsync();

        if (products.Length == 0)
        {
            return;
        }

        var place = new Place("Test Place", TestData.Address(), PlaceType.Restaurant);
        var category = new MenuCategory(place, "Test Category");
        context.Places.Add(place);
        context.MenuCategories.Add(category);
        foreach (var product in products)
        {
            product.AssignTo(category);
        }

        context.Products.AddRange(products);
        await context.SaveChangesAsync();
        TestPlaceId = place.Id;
    }

    /// <summary>Runs code against the test database, e.g. to build a menu, and saves the changes.</summary>
    public async Task SeedAsync(Action<ShopDbContext> seed)
    {
        using var scope = Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<ShopDbContext>();
        seed(context);
        await context.SaveChangesAsync();
    }

    /// <summary>
    /// Registers a user and returns a client that is logged in with a cookie.
    /// Call <see cref="InitializeDatabaseAsync"/> first so the schema exists.
    /// With <paramref name="role"/>, the user is added to that role before logging in,
    /// so the cookie contains the role claim.
    /// </summary>
    public async Task<HttpClient> CreateAuthenticatedClientAsync(
        string email = "buyer@example.com",
        string password = "Learning-Shop-42!",
        string? role = null)
    {
        var client = CreateClient();
        var credentials = new { email, password };

        using var registerResponse = await client.PostAsJsonAsync(
            "/api/auth/register", credentials);
        registerResponse.EnsureSuccessStatusCode();

        if (role is not null)
        {
            await AddToRoleAsync(email, role);
        }

        using var loginResponse = await client.PostAsJsonAsync(
            "/api/auth/login?useCookies=true", credentials);
        loginResponse.EnsureSuccessStatusCode();

        return client;
    }

    public Task<HttpClient> CreateAdminClientAsync(string email = "admin@example.com") =>
        CreateAuthenticatedClientAsync(email, role: Roles.Admin);

    /// <summary>
    /// Registers a user, logs in with bearer tokens (as the iOS app does) and returns
    /// the tokens. The returned client sends no credentials by itself.
    /// </summary>
    public async Task<(HttpClient Client, AccessTokenResponse Tokens)> CreateBearerClientAsync(
        string email = "ios-user@example.com",
        string password = "Learning-Shop-42!")
    {
        var client = CreateClient();
        var credentials = new { email, password };

        using var registerResponse = await client.PostAsJsonAsync(
            "/api/auth/register", credentials);
        registerResponse.EnsureSuccessStatusCode();

        using var loginResponse = await client.PostAsJsonAsync("/api/auth/login", credentials);
        loginResponse.EnsureSuccessStatusCode();

        var tokens = await loginResponse.Content.ReadFromJsonAsync<AccessTokenResponse>();
        return (client, tokens!);
    }

    private async Task AddToRoleAsync(string email, string role)
    {
        using var scope = Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = await userManager.FindByEmailAsync(email)
                   ?? throw new InvalidOperationException($"User {email} not found.");
        var result = await userManager.AddToRoleAsync(user, role);
        if (!result.Succeeded)
        {
            throw new InvalidOperationException(string.Join(", ", result.Errors.Select(e => e.Description)));
        }
    }

    public override async ValueTask DisposeAsync()
    {
        try
        {
            await base.DisposeAsync();
        }
        finally
        {
            if (_connectionString is not null)
            {
                await TestDatabaseServer.DropDatabaseAsync(_connectionString);
            }
        }
    }
}