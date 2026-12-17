using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SanfBox.Infrastructure.Migrations.SqlServer
{
    /// <inheritdoc />
    public partial class PackageDrafts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "PackageDrafts",
                columns: table => new
                {
                    Id = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    AccountId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    SupplierId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    Formats = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    RowCap = table.Column<int>(type: "int", nullable: true),
                    Version = table.Column<int>(type: "int", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PackageDrafts", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_PackageDrafts_AccountId_CreatedAt",
                table: "PackageDrafts",
                columns: new[] { "AccountId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_PackageDrafts_AccountId_SupplierId_Version",
                table: "PackageDrafts",
                columns: new[] { "AccountId", "SupplierId", "Version" },
                unique: true,
                filter: "[SupplierId] IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "PackageDrafts");
        }
    }
}
