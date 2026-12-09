using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Happymeal.Infrastructure.Database.Migrations
{
    /// <inheritdoc />
    public partial class AddRecipeChangeCounter : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "ChangeCounter",
                schema: "Happymeal",
                table: "Recipes",
                type: "integer",
                nullable: false,
                // Existing recipes start where a new one does.
                defaultValue: 1);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ChangeCounter",
                schema: "Happymeal",
                table: "Recipes");
        }
    }
}
