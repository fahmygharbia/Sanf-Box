using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SanfBox.Infrastructure.Migrations.SqlServer
{
    /// <inheritdoc />
    public partial class PackCachePackId : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "PackId",
                table: "PackCache",
                type: "nvarchar(max)",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "PackId",
                table: "PackCache");
        }
    }
}
