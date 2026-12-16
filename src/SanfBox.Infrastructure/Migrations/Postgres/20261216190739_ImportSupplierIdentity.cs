using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SanfBox.Infrastructure.Migrations.Postgres
{
    /// <inheritdoc />
    public partial class ImportSupplierIdentity : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ImportRuns_AccountId_Digest",
                table: "ImportRuns");

            migrationBuilder.AddColumn<string>(
                name: "SupplierScope",
                table: "ImportRuns",
                type: "character varying(64)",
                maxLength: 64,
                nullable: false,
                defaultValue: "");

            migrationBuilder.CreateIndex(
                name: "IX_ImportRuns_AccountId_Digest_SupplierScope",
                table: "ImportRuns",
                columns: new[] { "AccountId", "Digest", "SupplierScope" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ImportRuns_AccountId_Digest_SupplierScope",
                table: "ImportRuns");

            migrationBuilder.DropColumn(
                name: "SupplierScope",
                table: "ImportRuns");

            migrationBuilder.CreateIndex(
                name: "IX_ImportRuns_AccountId_Digest",
                table: "ImportRuns",
                columns: new[] { "AccountId", "Digest" },
                unique: true);
        }
    }
}
