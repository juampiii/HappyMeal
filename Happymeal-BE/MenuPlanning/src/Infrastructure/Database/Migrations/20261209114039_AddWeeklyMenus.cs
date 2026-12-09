using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Happymeal.MenuPlanning.Infrastructure.Database.Migrations
{
    /// <inheritdoc />
    public partial class AddWeeklyMenus : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "WeeklyMenus",
                schema: "MenuPlanning",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    HouseholdId = table.Column<Guid>(type: "uuid", nullable: false),
                    WeekStart = table.Column<DateOnly>(type: "date", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WeeklyMenus", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Meals",
                schema: "MenuPlanning",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    WeeklyMenuId = table.Column<Guid>(type: "uuid", nullable: false),
                    Day = table.Column<int>(type: "integer", nullable: false),
                    MealType = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Meals", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Meals_WeeklyMenus_WeeklyMenuId",
                        column: x => x.WeeklyMenuId,
                        principalSchema: "MenuPlanning",
                        principalTable: "WeeklyMenus",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "PlannedRecipes",
                schema: "MenuPlanning",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    MealId = table.Column<Guid>(type: "uuid", nullable: false),
                    RecipeId = table.Column<Guid>(type: "uuid", nullable: false),
                    Servings = table.Column<int>(type: "integer", nullable: false),
                    Position = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PlannedRecipes", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PlannedRecipes_Meals_MealId",
                        column: x => x.MealId,
                        principalSchema: "MenuPlanning",
                        principalTable: "Meals",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Meals_WeeklyMenuId_Day_MealType",
                schema: "MenuPlanning",
                table: "Meals",
                columns: new[] { "WeeklyMenuId", "Day", "MealType" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PlannedRecipes_MealId_RecipeId",
                schema: "MenuPlanning",
                table: "PlannedRecipes",
                columns: new[] { "MealId", "RecipeId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_WeeklyMenus_HouseholdId_WeekStart",
                schema: "MenuPlanning",
                table: "WeeklyMenus",
                columns: new[] { "HouseholdId", "WeekStart" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "PlannedRecipes",
                schema: "MenuPlanning");

            migrationBuilder.DropTable(
                name: "Meals",
                schema: "MenuPlanning");

            migrationBuilder.DropTable(
                name: "WeeklyMenus",
                schema: "MenuPlanning");
        }
    }
}
