namespace B2BShop.Api.Auth;

/// <summary>Role names. The roles themselves are created by a migration (seed data).</summary>
public static class Roles
{
    public const string Admin = "Admin";
    public const string PlaceManager = "PlaceManager";

    // Fixed IDs so the seed data in the migration stays stable.
    public const string AdminId = "a1f0c3c2-5d1b-4e6e-9a51-0d0e3c1b7a01";
    public const string PlaceManagerId = "b2e1d4d3-6e2c-4f7f-8b62-1e1f4d2c8b02";
}

public static class Policies
{
    public const string Admin = "AdminOnly";
}
