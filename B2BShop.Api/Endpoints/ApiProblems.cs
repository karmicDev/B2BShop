using System.Security.Claims;

namespace B2BShop.Api.Endpoints;

/// <summary>Problem Details (RFC 9457) responses with a human-readable detail.</summary>
public static class ApiProblems
{
    public static IResult BadRequest(string detail) =>
        Results.Problem(statusCode: StatusCodes.Status400BadRequest, detail: detail);

    public static IResult NotFound(string detail) =>
        Results.Problem(statusCode: StatusCodes.Status404NotFound, detail: detail);

    public static IResult Conflict(string detail) =>
        Results.Problem(statusCode: StatusCodes.Status409Conflict, detail: detail);
}

public static class ClaimsPrincipalExtensions
{
    /// <summary>
    /// The signed-in user's ID. Only call this on endpoints that require authorization;
    /// there a missing ID is a programming error, not a client error.
    /// </summary>
    public static string RequiredUserId(this ClaimsPrincipal principal) =>
        principal.FindFirstValue(ClaimTypes.NameIdentifier)
        ?? throw new InvalidOperationException("Authorized request without a user ID.");
}
