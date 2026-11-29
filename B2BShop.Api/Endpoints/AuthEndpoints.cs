using System.Security.Claims;
using B2BShop.Api.Models;
using Microsoft.AspNetCore.Identity;

namespace B2BShop.Api.Endpoints;

public static class AuthEndpoints
{
    public static IEndpointRouteBuilder MapAuthEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/auth").WithTags("Auth");

        // Identity's built-in endpoints: register, login (cookie or bearer), refresh, ...
        group.MapIdentityApi<ApplicationUser>();

        group.MapGet("/me", async (ClaimsPrincipal principal, UserManager<ApplicationUser> userManager) =>
            {
                var user = await userManager.GetUserAsync(principal);
                if (user is null)
                {
                    return Results.Unauthorized();
                }

                var roles = await userManager.GetRolesAsync(user);
                return Results.Ok(new CurrentUserResponse(user.Id, user.Email!, roles.Order().ToList()));
            })
            .RequireAuthorization();

        return app;
    }

    public record CurrentUserResponse(string Id, string Email, IReadOnlyList<string> Roles);
}
