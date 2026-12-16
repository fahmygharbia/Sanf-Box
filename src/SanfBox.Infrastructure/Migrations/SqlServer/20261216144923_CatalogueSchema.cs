using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SanfBox.Infrastructure.Migrations.SqlServer
{
    /// <inheritdoc />
    public partial class CatalogueSchema : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "CatalogueProducts",
                columns: table => new
                {
                    Id = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    AccountId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    IdentityKey = table.Column<string>(type: "nvarchar(400)", maxLength: 400, nullable: false),
                    Title = table.Column<string>(type: "nvarchar(400)", maxLength: 400, nullable: true),
                    TitleInferred = table.Column<bool>(type: "bit", nullable: false),
                    SourceCategory = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    ApprovedCategory = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    FirstObservedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CatalogueProducts", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "FieldEvidence",
                columns: table => new
                {
                    Id = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    AccountId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    OfferId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    ProductId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    Field = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    Value = table.Column<string>(type: "nvarchar(400)", maxLength: 400, nullable: true),
                    Source = table.Column<int>(type: "int", nullable: false),
                    Excerpt = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    Region = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: true),
                    Confidence = table.Column<double>(type: "float", nullable: true),
                    Review = table.Column<int>(type: "int", nullable: false),
                    ObservedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FieldEvidence", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Offers",
                columns: table => new
                {
                    Id = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    AccountId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    SupplierId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    ProductId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    SourceSku = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: true),
                    VariantName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    SaleUnit = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: true),
                    UnitsPerCarton = table.Column<int>(type: "int", nullable: true),
                    MinimumOrderQuantity = table.Column<int>(type: "int", nullable: false),
                    StockState = table.Column<int>(type: "int", nullable: false),
                    StockQuantity = table.Column<int>(type: "int", nullable: true),
                    SourceUpdatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Offers", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "CatalogueVariants",
                columns: table => new
                {
                    ProductId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CatalogueVariants", x => new { x.ProductId, x.Name });
                    table.ForeignKey(
                        name: "FK_CatalogueVariants_CatalogueProducts_ProductId",
                        column: x => x.ProductId,
                        principalTable: "CatalogueProducts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "OfferPriceRevisions",
                columns: table => new
                {
                    Id = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    OfferId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    EffectiveAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    ObservedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Source = table.Column<int>(type: "int", nullable: false),
                    SourceReference = table.Column<string>(type: "nvarchar(400)", maxLength: 400, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OfferPriceRevisions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_OfferPriceRevisions_Offers_OfferId",
                        column: x => x.OfferId,
                        principalTable: "Offers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "OfferPriceTiers",
                columns: table => new
                {
                    Id = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    RevisionId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    Kind = table.Column<int>(type: "int", nullable: false),
                    Amount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    Currency = table.Column<string>(type: "nvarchar(3)", maxLength: 3, nullable: true),
                    MinimumQuantity = table.Column<int>(type: "int", nullable: false),
                    MaximumQuantity = table.Column<int>(type: "int", nullable: true),
                    Audience = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: true),
                    SaleUnit = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: true),
                    Calculated = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OfferPriceTiers", x => x.Id);
                    table.ForeignKey(
                        name: "FK_OfferPriceTiers_OfferPriceRevisions_RevisionId",
                        column: x => x.RevisionId,
                        principalTable: "OfferPriceRevisions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_CatalogueProducts_AccountId_IdentityKey",
                table: "CatalogueProducts",
                columns: new[] { "AccountId", "IdentityKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FieldEvidence_AccountId_OfferId",
                table: "FieldEvidence",
                columns: new[] { "AccountId", "OfferId" });

            migrationBuilder.CreateIndex(
                name: "IX_FieldEvidence_AccountId_ProductId",
                table: "FieldEvidence",
                columns: new[] { "AccountId", "ProductId" });

            migrationBuilder.CreateIndex(
                name: "IX_OfferPriceRevisions_OfferId_EffectiveAt",
                table: "OfferPriceRevisions",
                columns: new[] { "OfferId", "EffectiveAt" });

            migrationBuilder.CreateIndex(
                name: "IX_OfferPriceTiers_RevisionId",
                table: "OfferPriceTiers",
                column: "RevisionId");

            migrationBuilder.CreateIndex(
                name: "IX_Offers_AccountId_ProductId",
                table: "Offers",
                columns: new[] { "AccountId", "ProductId" });

            migrationBuilder.CreateIndex(
                name: "IX_Offers_AccountId_SupplierId_SourceSku",
                table: "Offers",
                columns: new[] { "AccountId", "SupplierId", "SourceSku" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CatalogueVariants");

            migrationBuilder.DropTable(
                name: "FieldEvidence");

            migrationBuilder.DropTable(
                name: "OfferPriceTiers");

            migrationBuilder.DropTable(
                name: "CatalogueProducts");

            migrationBuilder.DropTable(
                name: "OfferPriceRevisions");

            migrationBuilder.DropTable(
                name: "Offers");
        }
    }
}
