using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SanfBox.Infrastructure.Migrations.Postgres
{
    /// <inheritdoc />
    public partial class PackImageCount : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Nullable with no default: a row written before this column existed must read as "nobody recorded it", not as zero pictures,
            // because the image ceiling refuses an unrecorded count and allows a recorded zero.
            migrationBuilder.AddColumn<int>(
                name: "ImageCount",
                table: "PackCache",
                type: "integer",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ImageCount",
                table: "PackCache");
        }
    }
}
