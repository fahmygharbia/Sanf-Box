using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SanfBox.Infrastructure.Migrations.Postgres
{
    /// <inheritdoc />
    public partial class PackCacheOnDisk : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "DocxPath",
                table: "PackCache",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PdfPath",
                table: "PackCache",
                type: "text",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "DocxPath",
                table: "PackCache");

            migrationBuilder.DropColumn(
                name: "PdfPath",
                table: "PackCache");
        }
    }
}
