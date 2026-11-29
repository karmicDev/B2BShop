using B2BShop.Api.Models;
using Microsoft.AspNetCore.Identity;

namespace B2BShop.Api.Auth;

/// <summary>
/// Creates the first administrator in Development from configuration
/// (DevelopmentAdmin:Email and DevelopmentAdmin:Password, e.g. in User Secrets).
/// There is deliberately no endpoint that grants the Admin role.
/// </summary>
public static class DevelopmentAdmin
{
    public static async Task EnsureAsync(IServiceProvider services, IConfiguration configuration)
    {
        var email = configuration["DevelopmentAdmin:Email"];
        var password = configuration["DevelopmentAdmin:Password"];
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
        {
            return;
        }

        var userManager = services.GetRequiredService<UserManager<ApplicationUser>>();
        var user = await userManager.FindByEmailAsync(email);
        if (user is null)
        {
            user = new ApplicationUser { UserName = email, Email = email };
            var created = await userManager.CreateAsync(user, password);
            if (!created.Succeeded)
            {
                throw new InvalidOperationException(
                    "Could not create the development admin: " +
                    string.Join(", ", created.Errors.Select(error => error.Description)));
            }
        }

        if (!await userManager.IsInRoleAsync(user, Roles.Admin))
        {
            await userManager.AddToRoleAsync(user, Roles.Admin);
        }
    }
}
