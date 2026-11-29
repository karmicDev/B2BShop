using System.Security.Claims;
using B2BShop.Api.Contracts;
using B2BShop.Api.Services;

namespace B2BShop.Api.Endpoints;

public static class CartEndpoints
{
    public static IEndpointRouteBuilder MapCartEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/carts")
            .WithTags("Carts")
            .RequireAuthorization();

        group.MapPost("/", async (ClaimsPrincipal user, CartService service) =>
        {
            var cartId = await service.CreateAsync(user.RequiredUserId());
            return Results.Created($"/api/carts/{cartId}", new { id = cartId });
        });

        group.MapGet("/{id:guid}", async (Guid id, ClaimsPrincipal user, CartService service) =>
            await service.GetByIdAsync(id, user.RequiredUserId()) is { } cart
                ? Results.Ok(cart)
                : ApiProblems.NotFound("Cart not found."));

        group.MapPut("/{cartId:guid}/items/{productId:int}",
            async (Guid cartId, int productId, SetCartItemRequest request, ClaimsPrincipal user, CartService service) =>
                ToHttpResult(await service.SetItemAsync(cartId, user.RequiredUserId(), productId, request.Quantity)));

        group.MapPost("/{cartId:guid}/items/{productId:int}/increment",
            async (Guid cartId, int productId, ClaimsPrincipal user, CartService service) =>
                ToHttpResult(await service.IncrementItemAsync(cartId, user.RequiredUserId(), productId)));

        group.MapPost("/{cartId:guid}/items/{productId:int}/decrement",
            async (Guid cartId, int productId, ClaimsPrincipal user, CartService service) =>
                ToHttpResult(await service.DecrementItemAsync(cartId, user.RequiredUserId(), productId)));

        group.MapDelete("/{cartId:guid}/items/{productId:int}",
            async (Guid cartId, int productId, ClaimsPrincipal user, CartService service) =>
                ToHttpResult(await service.RemoveItemAsync(cartId, user.RequiredUserId(), productId)));

        return app;
    }

    private static IResult ToHttpResult(SetCartItemResult result) => result switch
    {
        SetCartItemResult.Success => Results.NoContent(),
        SetCartItemResult.InvalidQuantity => ApiProblems.BadRequest("Quantity must be between 1 and 99."),
        SetCartItemResult.CartNotFound => ApiProblems.NotFound("Cart not found."),
        SetCartItemResult.ProductNotFound => ApiProblems.NotFound("Product not found."),
        SetCartItemResult.Conflict => ApiProblems.Conflict("The cart is busy. Please retry the request."),
        _ => throw new ArgumentOutOfRangeException(nameof(result), result, null)
    };
}
