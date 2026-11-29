using B2BShop.Api.Auth;
using B2BShop.Api.Contracts;
using B2BShop.Api.Services;

namespace B2BShop.Api.Endpoints;

public static class PlaceEndpoints
{
    public static IEndpointRouteBuilder MapPlaceEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/places").WithTags("Places");

        group.MapGet("/", async (PlaceService service) => await service.GetAllAsync());

        group.MapGet("/{id:int}", async (int id, PlaceService service) =>
            await service.GetByIdAsync(id) is { } place
                ? Results.Ok(place)
                : ApiProblems.NotFound("Place not found."));

        group.MapGet("/{id:int}/menu", async (int id, MenuService service) =>
            await service.GetMenuAsync(id) is { } menu
                ? Results.Ok(menu)
                : ApiProblems.NotFound("Place not found."));

        group.MapPost("/", async (CreatePlaceRequest request, PlaceService service) =>
                await service.CreateAsync(request) switch
                {
                    CreatePlaceResult.Created created =>
                        Results.Created($"/api/places/{created.Place.Id}", created.Place),
                    CreatePlaceResult.Invalid invalid => ApiProblems.BadRequest(invalid.Detail),
                    CreatePlaceResult.DuplicateName => ApiProblems.Conflict("A place with this name already exists."),
                    var other => throw new InvalidOperationException($"Unhandled result {other}.")
                })
            .RequireAuthorization(Policies.Admin);

        return app;
    }
}
