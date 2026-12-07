using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Happymeal.Infrastructure.Database.Migrations
{
    /// <inheritdoc />
    public partial class StoreIntegrationEventsInOutbox : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "SchemaVersion",
                schema: "Happymeal",
                table: "OutboxMessages",
                type: "integer",
                nullable: false,
                // No integration event has version 0: the dispatcher never publishes a row left with it.
                defaultValue: 0);

            // Every row stored until now holds a domain event. The pending ones are closed, because they must
            // not be published as messages. A resend of all recipes replaces them.
            migrationBuilder.Sql("""
                UPDATE "Happymeal"."OutboxMessages"
                SET "ProcessedOn" = now(),
                    "DeadLetteredOn" = now(),
                    "Error" = 'Closed by migration: it holds a domain event, which the outbox no longer delivers.'
                WHERE "ProcessedOn" IS NULL;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "SchemaVersion",
                schema: "Happymeal",
                table: "OutboxMessages");
        }
    }
}
