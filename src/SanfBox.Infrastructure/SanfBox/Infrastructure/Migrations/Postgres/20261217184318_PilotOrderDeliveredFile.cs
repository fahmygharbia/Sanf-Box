using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SanfBox.Infrastructure.Migrations.Postgres
{
    /// <inheritdoc />
    public partial class PilotOrderDeliveredFile : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "DeliveredAttachedAt",
                table: "PilotOrders",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<byte[]>(
                name: "DeliveredBytes",
                table: "PilotOrders",
                type: "bytea",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DeliveredFileName",
                table: "PilotOrders",
                type: "character varying(256)",
                maxLength: 256,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DeliveredFormat",
                table: "PilotOrders",
                type: "character varying(16)",
                maxLength: 16,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "DeliveredAttachedAt",
                table: "PilotOrders");

            migrationBuilder.DropColumn(
                name: "DeliveredBytes",
                table: "PilotOrders");

            migrationBuilder.DropColumn(
                name: "DeliveredFileName",
                table: "PilotOrders");

            migrationBuilder.DropColumn(
                name: "DeliveredFormat",
                table: "PilotOrders");
        }
    }
}
