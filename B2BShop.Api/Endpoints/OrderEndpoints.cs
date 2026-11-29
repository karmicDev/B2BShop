using System.Security.Claims;
using B2BShop.Api.Contracts;
using B2BShop.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace B2BShop.Api.Endpoints;

public static class OrderEndpoints
{
    public const string IdempotencyKeyHeader = "Idempotency-Key";

    public static IEndpointRouteBuilder MapOrderEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/orders")
            .WithTags("Orders")
            .RequireAuthorization();

        group.MapPost("/", async (
                [FromHeader(Name = IdempotencyKeyHeader)] string? idempotencyKey,
                CheckoutRequest request,
                ClaimsPrincipal user,
                OrderService service) =>
            await service.CheckoutAsync(user.RequiredUserId(), idempotencyKey, request) switch
            {
                CheckoutResult.Created created => Results.Created($"/api/orders/{created.Order.Id}", created.Order),
                CheckoutResult.AlreadyPlaced placed => Results.Ok(placed.Order),
                CheckoutResult.KeyReusedForDifferentRequest => Results.Problem(
                    statusCode: StatusCodes.Status422UnprocessableEntity,
                    detail: "This Idempotency-Key was already used for a different request."),
                CheckoutResult.InvalidKey => ApiProblems.BadRequest(
                    $"The {IdempotencyKeyHeader} header is required (1 to 100 characters)."),
                CheckoutResult.Invalid invalid => ApiProblems.BadRequest(invalid.Detail),
                CheckoutResult.CartNotFound => ApiProblems.NotFound("Cart not found."),
                CheckoutResult.CartEmpty => ApiProblems.BadRequest("The cart is empty."),
                CheckoutResult.PlaceNotAcceptingOrders => ApiProblems.Conflict("This place is not accepting orders right now."),
                CheckoutResult.LineNoLongerValid line => ApiProblems.Conflict(line.Detail),
                CheckoutResult.BelowMinimumOrder below => Results.Problem(
                    statusCode: StatusCodes.Status409Conflict,
                    detail: $"The minimum order of {OrderService.FormatEuro(below.MinimumOrderInCents)} is not reached; " +
                            $"{OrderService.FormatEuro(below.AmountToMinimumInCents)} are missing.",
                    extensions: new Dictionary<string, object?>
                    {
                        ["minimumOrderInCents"] = below.MinimumOrderInCents,
                        ["amountToMinimumInCents"] = below.AmountToMinimumInCents
                    }),
                var other => throw new InvalidOperationException($"Unhandled result {other}.")
            });

        group.MapGet("/", async (ClaimsPrincipal user, OrderService service) =>
            await service.GetAllAsync(user.RequiredUserId()));

        group.MapGet("/{id:guid}", async (Guid id, ClaimsPrincipal user, OrderService service) =>
            await service.GetByIdAsync(id, user.RequiredUserId()) is { } order
                ? Results.Ok(order)
                : ApiProblems.NotFound("Order not found."));

        return app;
    }
}
