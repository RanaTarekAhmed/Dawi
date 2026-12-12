using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Dawi.Migrations
{
    /// <inheritdoc />
    public partial class AddMultiGatewayPaymentFieldsToRequest : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "PaidAt",
                table: "Requests",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PaymentProvider",
                table: "Requests",
                type: "nvarchar(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PaymentRejectionReason",
                table: "Requests",
                type: "nvarchar(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PaymentStatus",
                table: "Requests",
                type: "nvarchar(30)",
                maxLength: 30,
                nullable: false,
                defaultValue: "Unpaid");

            migrationBuilder.AddColumn<string>(
                name: "SenderPaymentAccount",
                table: "Requests",
                type: "nvarchar(120)",
                maxLength: 120,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "StripePaymentIntentId",
                table: "Requests",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "StripeSessionId",
                table: "Requests",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TransferReceiptPath",
                table: "Requests",
                type: "nvarchar(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TransferReference",
                table: "Requests",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Requests_PaymentStatus",
                table: "Requests",
                column: "PaymentStatus");

            migrationBuilder.Sql("UPDATE Requests SET PaymentStatus = 'Paid' WHERE IsPaid = 1;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Requests_PaymentStatus",
                table: "Requests");

            migrationBuilder.DropColumn(
                name: "PaidAt",
                table: "Requests");

            migrationBuilder.DropColumn(
                name: "PaymentProvider",
                table: "Requests");

            migrationBuilder.DropColumn(
                name: "PaymentRejectionReason",
                table: "Requests");

            migrationBuilder.DropColumn(
                name: "PaymentStatus",
                table: "Requests");

            migrationBuilder.DropColumn(
                name: "SenderPaymentAccount",
                table: "Requests");

            migrationBuilder.DropColumn(
                name: "StripePaymentIntentId",
                table: "Requests");

            migrationBuilder.DropColumn(
                name: "StripeSessionId",
                table: "Requests");

            migrationBuilder.DropColumn(
                name: "TransferReceiptPath",
                table: "Requests");

            migrationBuilder.DropColumn(
                name: "TransferReference",
                table: "Requests");
        }
    }
}
