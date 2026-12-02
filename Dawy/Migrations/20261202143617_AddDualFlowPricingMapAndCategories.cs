using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Dawi.Migrations
{
    /// <inheritdoc />
    public partial class AddDualFlowPricingMapAndCategories : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "DeliveryAddress",
                table: "Requests",
                type: "nvarchar(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DeliveryMethod",
                table: "Requests",
                type: "nvarchar(30)",
                maxLength: 30,
                nullable: false,
                defaultValue: "PharmacyPickup");

            migrationBuilder.AddColumn<decimal>(
                name: "FinalBeneficiaryPrice",
                table: "Products",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "ListingFlow",
                table: "Products",
                type: "nvarchar(30)",
                maxLength: 30,
                nullable: false,
                defaultValue: "PharmacyMediated");

            migrationBuilder.AddColumn<decimal>(
                name: "OriginalPharmacyPrice",
                table: "Products",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "PharmacyPurchaseCost",
                table: "Products",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "PlatformFee",
                table: "Products",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "SellerPickupAddress",
                table: "Products",
                type: "nvarchar(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "SellerPrice",
                table: "Products",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "ShippingFee",
                table: "Products",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "SubCategory",
                table: "Products",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TargetAudience",
                table: "Products",
                type: "nvarchar(30)",
                maxLength: 30,
                nullable: false,
                defaultValue: "Human");

            migrationBuilder.AddColumn<double>(
                name: "Latitude",
                table: "Pharmacies",
                type: "float",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "Longitude",
                table: "Pharmacies",
                type: "float",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Products_ListingFlow",
                table: "Products",
                column: "ListingFlow");

            migrationBuilder.CreateIndex(
                name: "IX_Products_TargetAudience_Category",
                table: "Products",
                columns: new[] { "TargetAudience", "Category" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Products_ListingFlow",
                table: "Products");

            migrationBuilder.DropIndex(
                name: "IX_Products_TargetAudience_Category",
                table: "Products");

            migrationBuilder.DropColumn(
                name: "DeliveryAddress",
                table: "Requests");

            migrationBuilder.DropColumn(
                name: "DeliveryMethod",
                table: "Requests");

            migrationBuilder.DropColumn(
                name: "FinalBeneficiaryPrice",
                table: "Products");

            migrationBuilder.DropColumn(
                name: "ListingFlow",
                table: "Products");

            migrationBuilder.DropColumn(
                name: "OriginalPharmacyPrice",
                table: "Products");

            migrationBuilder.DropColumn(
                name: "PharmacyPurchaseCost",
                table: "Products");

            migrationBuilder.DropColumn(
                name: "PlatformFee",
                table: "Products");

            migrationBuilder.DropColumn(
                name: "SellerPickupAddress",
                table: "Products");

            migrationBuilder.DropColumn(
                name: "SellerPrice",
                table: "Products");

            migrationBuilder.DropColumn(
                name: "ShippingFee",
                table: "Products");

            migrationBuilder.DropColumn(
                name: "SubCategory",
                table: "Products");

            migrationBuilder.DropColumn(
                name: "TargetAudience",
                table: "Products");

            migrationBuilder.DropColumn(
                name: "Latitude",
                table: "Pharmacies");

            migrationBuilder.DropColumn(
                name: "Longitude",
                table: "Pharmacies");
        }
    }
}
