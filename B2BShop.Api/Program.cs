using System.Text.Json.Serialization;
using B2BShop.Api.Auth;
using B2BShop.Api.Data;
using B2BShop.Api.Endpoints;
using B2BShop.Api.Models;
using B2BShop.Api.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddDbContext<ShopDbContext>(options =>
    options.UseNpgsql(builder.Configuration.GetConnectionString("ShopDatabase")));

builder.Services.AddScoped<CartService>();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<PlaceService>();
builder.Services.AddScoped<MenuService>();
builder.Services.AddScoped<OrderService>();

builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));

builder.Services.AddProblemDetails();
builder.Services.AddOpenApi();

builder.Services.AddAuthorizationBuilder()
    .AddPolicy(Policies.Admin, policy => policy.RequireRole(Roles.Admin));

builder.Services.AddIdentityApiEndpoints<ApplicationUser>(options =>
    {
        options.User.RequireUniqueEmail = true;
    })
    .AddRoles<IdentityRole>()
    .AddEntityFrameworkStores<ShopDbContext>();

var app = builder.Build();

app.UseExceptionHandler();
app.UseStatusCodePages();

app.UseAuthentication();
app.UseAuthorization();

if (!app.Environment.IsProduction())
{
    app.MapOpenApi();
}

if (app.Environment.IsDevelopment())
{
    using var scope = app.Services.CreateScope();
    var services = scope.ServiceProvider;
    await DbInitializer.SeedAsync(services.GetRequiredService<ShopDbContext>());
    await DevelopmentAdmin.EnsureAsync(services, app.Configuration);
}

app.MapGet("/", () => "Hello World!").ExcludeFromDescription();

app.MapAuthEndpoints();
app.MapCartEndpoints();
app.MapPlaceEndpoints();
app.MapOrderEndpoints();

app.Run();
