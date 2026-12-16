using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SanfBox.Infrastructure.Migrations.Postgres
{
    /// <inheritdoc />
    public partial class PackCacheOwner : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_PackCache_Kind_Value",
                table: "PackCache");

            migrationBuilder.AddColumn<string>(
                name: "AccountId",
                table: "PackCache",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_PackCache_AccountId_Kind_Value",
                table: "PackCache",
                columns: new[] { "AccountId", "Kind", "Value" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_PackCache_AccountId_Kind_Value",
                table: "PackCache");

            migrationBuilder.DropColumn(
                name: "AccountId",
                table: "PackCache");

            migrationBuilder.CreateIndex(
                name: "IX_PackCache_Kind_Value",
                table: "PackCache",
                columns: new[] { "Kind", "Value" },
                unique: true);
        }
    }
}
