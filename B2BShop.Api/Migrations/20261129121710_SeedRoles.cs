using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace B2BShop.Api.Migrations
{
    /// <inheritdoc />
    public partial class SeedRoles : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.InsertData(
                table: "AspNetRoles",
                columns: new[] { "Id", "ConcurrencyStamp", "Name", "NormalizedName" },
                values: new object[,]
                {
                    { "a1f0c3c2-5d1b-4e6e-9a51-0d0e3c1b7a01", "a1f0c3c2-5d1b-4e6e-9a51-0d0e3c1b7a01", "Admin", "ADMIN" },
                    { "b2e1d4d3-6e2c-4f7f-8b62-1e1f4d2c8b02", "b2e1d4d3-6e2c-4f7f-8b62-1e1f4d2c8b02", "PlaceManager", "PLACEMANAGER" }
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DeleteData(
                table: "AspNetRoles",
                keyColumn: "Id",
                keyValue: "a1f0c3c2-5d1b-4e6e-9a51-0d0e3c1b7a01");

            migrationBuilder.DeleteData(
                table: "AspNetRoles",
                keyColumn: "Id",
                keyValue: "b2e1d4d3-6e2c-4f7f-8b62-1e1f4d2c8b02");
        }
    }
}
