using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Dawi.Migrations
{
    /// <inheritdoc />
    public partial class AddGovernorateFlatShipping : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Governorate",
                table: "Requests",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "ShippingFee",
                table: "Requests",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "Governorate",
                table: "Products",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "Governorate",
                table: "Pharmacies",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: false,
                defaultValue: "");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Governorate",
                table: "Requests");

            migrationBuilder.DropColumn(
                name: "ShippingFee",
                table: "Requests");

            migrationBuilder.DropColumn(
                name: "Governorate",
                table: "Products");

            migrationBuilder.DropColumn(
                name: "Governorate",
                table: "Pharmacies");
        }
    }
}
