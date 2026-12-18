using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SanfBox.Infrastructure.Migrations.Postgres
{
    /// <inheritdoc />
    public partial class PilotOrderGrants : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "GrantIssuedAt",
                table: "PilotOrders",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "GrantToken",
                table: "PilotOrders",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "GrantUsedAt",
                table: "PilotOrders",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_PilotOrders_GrantToken",
                table: "PilotOrders",
                column: "GrantToken");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_PilotOrders_GrantToken",
                table: "PilotOrders");

            migrationBuilder.DropColumn(
                name: "GrantIssuedAt",
                table: "PilotOrders");

            migrationBuilder.DropColumn(
                name: "GrantToken",
                table: "PilotOrders");

            migrationBuilder.DropColumn(
                name: "GrantUsedAt",
                table: "PilotOrders");
        }
    }
}
