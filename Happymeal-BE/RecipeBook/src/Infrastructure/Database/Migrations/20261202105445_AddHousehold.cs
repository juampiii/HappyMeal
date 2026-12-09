using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Happymeal.Infrastructure.Database.Migrations
{
    /// <inheritdoc />
    public partial class AddHousehold : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Households",
                schema: "Happymeal",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    CreatedOn = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    ModifiedOn = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ModifiedBy = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Households", x => x.Id);
                });

            // The single household. Its id is Household.DefaultId, written out so this migration never changes.
            migrationBuilder.Sql("""
                INSERT INTO "Happymeal"."Households" ("Id", "Name", "CreatedOn", "CreatedBy")
                VALUES ('019b2f4e-7c1a-7d3b-9e52-4a8f6c0d1b27', 'Home', now(), 'system');
                """);

            // Added as optional so the existing rows can be assigned before the column becomes required.
            // A column default would stay in the database and assign a household silently.
            migrationBuilder.AddColumn<Guid>(
                name: "HouseholdId",
                schema: "Happymeal",
                table: "Recipes",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "HouseholdId",
                schema: "Happymeal",
                table: "HouseholdMembers",
                type: "uuid",
                nullable: true);

            migrationBuilder.Sql("""
                UPDATE "Happymeal"."Recipes" SET "HouseholdId" = '019b2f4e-7c1a-7d3b-9e52-4a8f6c0d1b27';
                UPDATE "Happymeal"."HouseholdMembers" SET "HouseholdId" = '019b2f4e-7c1a-7d3b-9e52-4a8f6c0d1b27';
                """);

            migrationBuilder.AlterColumn<Guid>(
                name: "HouseholdId",
                schema: "Happymeal",
                table: "Recipes",
                type: "uuid",
                nullable: false,
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);

            migrationBuilder.AlterColumn<Guid>(
                name: "HouseholdId",
                schema: "Happymeal",
                table: "HouseholdMembers",
                type: "uuid",
                nullable: false,
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);

            migrationBuilder.DropIndex(
                name: "IX_Recipes_Name",
                schema: "Happymeal",
                table: "Recipes");

            migrationBuilder.CreateIndex(
                name: "IX_Recipes_HouseholdId_Name",
                schema: "Happymeal",
                table: "Recipes",
                columns: new[] { "HouseholdId", "Name" },
                unique: true,
                filter: "\"IsHidden\" = FALSE");

            migrationBuilder.CreateIndex(
                name: "IX_HouseholdMembers_HouseholdId",
                schema: "Happymeal",
                table: "HouseholdMembers",
                column: "HouseholdId");

            migrationBuilder.AddForeignKey(
                name: "FK_HouseholdMembers_Households_HouseholdId",
                schema: "Happymeal",
                table: "HouseholdMembers",
                column: "HouseholdId",
                principalSchema: "Happymeal",
                principalTable: "Households",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Recipes_Households_HouseholdId",
                schema: "Happymeal",
                table: "Recipes",
                column: "HouseholdId",
                principalSchema: "Happymeal",
                principalTable: "Households",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_HouseholdMembers_Households_HouseholdId",
                schema: "Happymeal",
                table: "HouseholdMembers");

            migrationBuilder.DropForeignKey(
                name: "FK_Recipes_Households_HouseholdId",
                schema: "Happymeal",
                table: "Recipes");

            migrationBuilder.DropTable(
                name: "Households",
                schema: "Happymeal");

            migrationBuilder.DropIndex(
                name: "IX_Recipes_HouseholdId_Name",
                schema: "Happymeal",
                table: "Recipes");

            migrationBuilder.DropIndex(
                name: "IX_HouseholdMembers_HouseholdId",
                schema: "Happymeal",
                table: "HouseholdMembers");

            migrationBuilder.DropColumn(
                name: "HouseholdId",
                schema: "Happymeal",
                table: "Recipes");

            migrationBuilder.DropColumn(
                name: "HouseholdId",
                schema: "Happymeal",
                table: "HouseholdMembers");

            migrationBuilder.CreateIndex(
                name: "IX_Recipes_Name",
                schema: "Happymeal",
                table: "Recipes",
                column: "Name",
                unique: true,
                filter: "\"IsHidden\" = FALSE");
        }
    }
}
