using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Dawi.Migrations
{
    /// <inheritdoc />
    public partial class DiscountedPricingAndSolidarityFund : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "PharmacyCommission",
                table: "Products",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            // Round the two commissions separately and round the caps down to whole piastres.
            // Retain the amount actually charged on historical orders.
            migrationBuilder.Sql("""
                UPDATE p
                SET SellerPrice = price.Seller, PharmacyCommission = CASE WHEN price.Seller > 0 THEN fee.Amount ELSE 0 END,
                    PlatformFee = CASE WHEN price.Seller > 0 THEN fee.Amount ELSE 0 END, ShippingFee = 0,
                    PharmacyPurchaseCost = CASE WHEN price.Seller > 0 THEN price.Seller + 2 * fee.Amount ELSE 0 END,
                    FinalBeneficiaryPrice = CASE WHEN price.Seller > 0 THEN price.Seller + 2 * fee.Amount ELSE 0 END
                FROM Products p
                CROSS APPLY (VALUES (ROUND(p.OriginalPharmacyPrice * 0.05, 2))) fee(Amount)
                CROSS APPLY (SELECT MIN(v) FROM (VALUES (p.SellerPrice), (ROUND(p.OriginalPharmacyPrice * 0.40, 2, 1)),
                    (ROUND(p.OriginalPharmacyPrice * 0.50, 2, 1) - 2 * fee.Amount)) caps(v)) price(Seller)
                WHERE p.ListingFlow = 'PharmacyMediated';

                UPDATE r SET FeeAmount = p.FinalBeneficiaryPrice * r.RequestedQuantity + r.ShippingFee
                FROM Requests r JOIN Products p ON p.ProductId = r.ProductId
                WHERE p.ListingFlow = 'PharmacyMediated' AND r.IsPaid = 0 AND r.CollectedAt IS NULL
                    AND r.Status IN ('Pending','Approved');
                """);

            migrationBuilder.CreateTable(
                name: "AidRequests",
                columns: table => new
                {
                    AidRequestId = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ReferenceNumber = table.Column<string>(type: "nvarchar(17)", maxLength: 17, nullable: false),
                    UserId = table.Column<int>(type: "int", nullable: true),
                    FullName = table.Column<string>(type: "nvarchar(160)", maxLength: 160, nullable: false),
                    Email = table.Column<string>(type: "nvarchar(254)", maxLength: 254, nullable: false),
                    PhoneNumber = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Governorate = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Address = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    RequestedProductName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    ProductId = table.Column<int>(type: "int", nullable: true),
                    RequestId = table.Column<int>(type: "int", nullable: true),
                    PrescriptionUrl = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                    FinancialNotes = table.Column<string>(type: "nvarchar(3000)", maxLength: 3000, nullable: false),
                    Status = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    SupportType = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    DiscountPercent = table.Column<int>(type: "int", nullable: false),
                    SubsidyAmount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    AdminNote = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    ReviewedByAdminId = table.Column<int>(type: "int", nullable: true),
                    ReviewedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AidRequests", x => x.AidRequestId);
                    table.ForeignKey(
                        name: "FK_AidRequests_Products_ProductId",
                        column: x => x.ProductId,
                        principalTable: "Products",
                        principalColumn: "ProductId");
                    table.ForeignKey(
                        name: "FK_AidRequests_Requests_RequestId",
                        column: x => x.RequestId,
                        principalTable: "Requests",
                        principalColumn: "RequestId");
                    table.ForeignKey(
                        name: "FK_AidRequests_Users_ReviewedByAdminId",
                        column: x => x.ReviewedByAdminId,
                        principalTable: "Users",
                        principalColumn: "UserId");
                    table.ForeignKey(
                        name: "FK_AidRequests_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "UserId");
                });

            migrationBuilder.CreateIndex(
                name: "IX_AidRequests_ProductId",
                table: "AidRequests",
                column: "ProductId");

            migrationBuilder.CreateIndex(
                name: "IX_AidRequests_ReferenceNumber",
                table: "AidRequests",
                column: "ReferenceNumber",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AidRequests_RequestId",
                table: "AidRequests",
                column: "RequestId",
                unique: true,
                filter: "[RequestId] IS NOT NULL AND [Status] = 'Approved'");

            migrationBuilder.CreateIndex(
                name: "IX_AidRequests_ReviewedByAdminId",
                table: "AidRequests",
                column: "ReviewedByAdminId");

            migrationBuilder.CreateIndex(
                name: "IX_AidRequests_UserId",
                table: "AidRequests",
                column: "UserId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AidRequests");

            migrationBuilder.DropColumn(
                name: "PharmacyCommission",
                table: "Products");
        }
    }
}
