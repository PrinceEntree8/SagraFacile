using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SagraFacile.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class SingleActiveEvent : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Older versions could leave several events active, which would make the index creation fail.
            // Keep only the most recent one.
            migrationBuilder.Sql("""
                UPDATE "Events" SET "IsActive" = FALSE
                WHERE "IsActive" AND "Id" <> (
                    SELECT "Id" FROM "Events" WHERE "IsActive"
                    ORDER BY "Date" DESC, "Id" DESC LIMIT 1);
                """);

            migrationBuilder.CreateIndex(
                name: "IX_Events_SingleActive",
                table: "Events",
                column: "IsActive",
                unique: true,
                filter: "\"IsActive\"");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Events_SingleActive",
                table: "Events");
        }
    }
}
