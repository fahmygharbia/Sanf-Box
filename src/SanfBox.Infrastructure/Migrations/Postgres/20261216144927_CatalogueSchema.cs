using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SanfBox.Infrastructure.Migrations.Postgres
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
                    Id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    AccountId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    IdentityKey = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: false),
                    Title = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: true),
                    TitleInferred = table.Column<bool>(type: "boolean", nullable: false),
                    SourceCategory = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    ApprovedCategory = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    FirstObservedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CatalogueProducts", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "FieldEvidence",
                columns: table => new
                {
                    Id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    AccountId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    OfferId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    ProductId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    Field = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    Value = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: true),
                    Source = table.Column<int>(type: "integer", nullable: false),
                    Excerpt = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    Region = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    Confidence = table.Column<double>(type: "double precision", nullable: true),
                    Review = table.Column<int>(type: "integer", nullable: false),
                    ObservedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FieldEvidence", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Offers",
                columns: table => new
                {
                    Id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    AccountId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    SupplierId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    ProductId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    SourceSku = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    VariantName = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    SaleUnit = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    UnitsPerCarton = table.Column<int>(type: "integer", nullable: true),
                    MinimumOrderQuantity = table.Column<int>(type: "integer", nullable: false),
                    StockState = table.Column<int>(type: "integer", nullable: false),
                    StockQuantity = table.Column<int>(type: "integer", nullable: true),
                    SourceUpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Offers", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "CatalogueVariants",
                columns: table => new
                {
                    ProductId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false)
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
                    Id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    OfferId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    EffectiveAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ObservedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Source = table.Column<int>(type: "integer", nullable: false),
                    SourceReference = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: true)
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
                    Id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    RevisionId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Kind = table.Column<int>(type: "integer", nullable: false),
                    Amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    Currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: true),
                    MinimumQuantity = table.Column<int>(type: "integer", nullable: false),
                    MaximumQuantity = table.Column<int>(type: "integer", nullable: true),
                    Audience = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    SaleUnit = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    Calculated = table.Column<bool>(type: "boolean", nullable: false)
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
