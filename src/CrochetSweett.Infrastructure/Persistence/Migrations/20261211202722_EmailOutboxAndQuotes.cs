using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CrochetSweett.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class EmailOutboxAndQuotes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ProtectedAccessToken",
                table: "Orders",
                type: "varchar(500)",
                unicode: false,
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsQuotePaid",
                table: "CustomRequests",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "OrderId",
                table: "CustomRequests",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ProtectedQuoteToken",
                table: "CustomRequests",
                type: "varchar(500)",
                unicode: false,
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "QuoteAmount",
                table: "CustomRequests",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "QuoteCurrency",
                table: "CustomRequests",
                type: "varchar(3)",
                unicode: false,
                maxLength: 3,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "QuoteMessage",
                table: "CustomRequests",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "QuoteProductionDays",
                table: "CustomRequests",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "QuoteTokenHash",
                table: "CustomRequests",
                type: "char(64)",
                unicode: false,
                fixedLength: true,
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "QuotedAt",
                table: "CustomRequests",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "OutboxEmails",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Kind = table.Column<string>(type: "varchar(40)", unicode: false, maxLength: 40, nullable: false),
                    ReferenceId = table.Column<int>(type: "int", nullable: false),
                    Culture = table.Column<string>(type: "varchar(5)", unicode: false, maxLength: 5, nullable: false),
                    Recipient = table.Column<string>(type: "nvarchar(254)", maxLength: 254, nullable: true),
                    Status = table.Column<string>(type: "varchar(20)", unicode: false, maxLength: 20, nullable: false),
                    Attempts = table.Column<int>(type: "int", nullable: false),
                    LastError = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    DueAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    SentAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OutboxEmails", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_CustomRequests_OrderId",
                table: "CustomRequests",
                column: "OrderId",
                filter: "[OrderId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_OutboxEmails_CreatedAt",
                table: "OutboxEmails",
                column: "CreatedAt");

            migrationBuilder.CreateIndex(
                name: "IX_OutboxEmails_Status_DueAt",
                table: "OutboxEmails",
                columns: new[] { "Status", "DueAt" });

            migrationBuilder.AddForeignKey(
                name: "FK_CustomRequests_Orders_OrderId",
                table: "CustomRequests",
                column: "OrderId",
                principalTable: "Orders",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_CustomRequests_Orders_OrderId",
                table: "CustomRequests");

            migrationBuilder.DropTable(
                name: "OutboxEmails");

            migrationBuilder.DropIndex(
                name: "IX_CustomRequests_OrderId",
                table: "CustomRequests");

            migrationBuilder.DropColumn(
                name: "ProtectedAccessToken",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "IsQuotePaid",
                table: "CustomRequests");

            migrationBuilder.DropColumn(
                name: "OrderId",
                table: "CustomRequests");

            migrationBuilder.DropColumn(
                name: "ProtectedQuoteToken",
                table: "CustomRequests");

            migrationBuilder.DropColumn(
                name: "QuoteAmount",
                table: "CustomRequests");

            migrationBuilder.DropColumn(
                name: "QuoteCurrency",
                table: "CustomRequests");

            migrationBuilder.DropColumn(
                name: "QuoteMessage",
                table: "CustomRequests");

            migrationBuilder.DropColumn(
                name: "QuoteProductionDays",
                table: "CustomRequests");

            migrationBuilder.DropColumn(
                name: "QuoteTokenHash",
                table: "CustomRequests");

            migrationBuilder.DropColumn(
                name: "QuotedAt",
                table: "CustomRequests");
        }
    }
}
