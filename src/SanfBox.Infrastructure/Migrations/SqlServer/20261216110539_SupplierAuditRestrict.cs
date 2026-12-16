using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SanfBox.Infrastructure.Migrations.SqlServer
{
    /// <inheritdoc />
    public partial class SupplierAuditRestrict : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_SupplierAudits_Suppliers_SupplierId",
                table: "SupplierAudits");

            migrationBuilder.AddForeignKey(
                name: "FK_SupplierAudits_Suppliers_SupplierId",
                table: "SupplierAudits",
                column: "SupplierId",
                principalTable: "Suppliers",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_SupplierAudits_Suppliers_SupplierId",
                table: "SupplierAudits");

            migrationBuilder.AddForeignKey(
                name: "FK_SupplierAudits_Suppliers_SupplierId",
                table: "SupplierAudits",
                column: "SupplierId",
                principalTable: "Suppliers",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }
    }
}
