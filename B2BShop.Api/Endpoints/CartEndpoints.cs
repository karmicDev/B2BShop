using System.Security.Claims;
using B2BShop.Api.Contracts;
using B2BShop.Api.Models;
using B2BShop.Api.Services;

namespace B2BShop.Api.Endpoints;

public static class CartEndpoints
{
    public static IEndpointRouteBuilder MapCartEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/carts")
            .WithTags("Carts")
            .RequireAuthorization();

        group.MapPost("/", async (CreateCartRequest request, ClaimsPrincipal user, CartService service) =>
            ToHttpResult(await service.GetOrCreateAsync(user.RequiredUserId(), request.PlaceId)));

        group.MapGet("/", async (int placeId, ClaimsPrincipal user, CartService service) =>
            await service.GetForPlaceAsync(user.RequiredUserId(), placeId) is { } cart
                ? Results.Ok(cart)
                : ApiProblems.NotFound("Cart not found."));

        group.MapGet("/{id:guid}", async (Guid id, ClaimsPrincipal user, CartService service) =>
            await service.GetByIdAsync(id, user.RequiredUserId()) is { } cart
                ? Results.Ok(cart)
                : ApiProblems.NotFound("Cart not found."));

        group.MapPost("/{id:guid}/lines",
            async (Guid id, AddCartLineRequest request, ClaimsPrincipal user, CartService service) =>
                ToHttpResult(await service.AddLineAsync(id, user.RequiredUserId(), request)));

        group.MapPut("/{id:guid}/lines/{lineId:guid}",
            async (Guid id, Guid lineId, UpdateCartLineRequest request, ClaimsPrincipal user, CartService service) =>
                ToHttpResult(await service.UpdateLineAsync(id, user.RequiredUserId(), lineId, request)));

        group.MapDelete("/{id:guid}/lines/{lineId:guid}",
            async (Guid id, Guid lineId, ClaimsPrincipal user, CartService service) =>
                ToHttpResult(await service.DeleteLineAsync(id, user.RequiredUserId(), lineId)));

        return app;
    }

    private static IResult ToHttpResult(CartResult result) => result switch
    {
        CartResult.Ok ok => Results.Ok(ok.Cart),
        CartResult.Created created => Results.Created($"/api/carts/{created.Cart.Id}", created.Cart),
        CartResult.Deleted => Results.NoContent(),
        CartResult.CartNotFound => ApiProblems.NotFound("Cart not found."),
        CartResult.PlaceNotFound => ApiProblems.NotFound("Place not found."),
        CartResult.ProductNotFound => ApiProblems.NotFound("Product not found."),
        CartResult.LineNotFound => ApiProblems.NotFound("Cart line not found."),
        CartResult.InvalidQuantity => ApiProblems.BadRequest(
            $"Quantity must be between {CartLine.MinQuantity} and {CartLine.MaxQuantity}."),
        CartResult.Invalid invalid => ApiProblems.BadRequest(invalid.Detail),
        CartResult.PlaceNotAcceptingOrders => ApiProblems.Conflict("This place is not accepting orders right now."),
        CartResult.Conflict => ApiProblems.Conflict("The cart is busy. Please retry the request."),
        _ => throw new ArgumentOutOfRangeException(nameof(result), result, null)
    };
}
