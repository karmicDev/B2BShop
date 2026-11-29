using B2BShop.Api.Services;

namespace B2BShop.Api.Endpoints;

public static class ProductEndpoints
{
    public static IEndpointRouteBuilder MapProductEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/products").WithTags("Products");

        group.MapGet("/", async (ProductService service) => await service.GetAllAsync());

        group.MapGet("/{id:int}", async (int id, ProductService service) =>
            await service.GetByIdAsync(id) is { } product
                ? Results.Ok(product)
                : Results.NotFound());

        return app;
    }
}
