using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SanfBox.Infrastructure.Migrations.Postgres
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
                    Id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    AccountId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    SupplierId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    SupplierKey = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Formats = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    RowCap = table.Column<int>(type: "integer", nullable: true),
                    Version = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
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
                name: "IX_PackageDrafts_AccountId_SupplierKey_Version",
                table: "PackageDrafts",
                columns: new[] { "AccountId", "SupplierKey", "Version" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "PackageDrafts");
        }
    }
}
