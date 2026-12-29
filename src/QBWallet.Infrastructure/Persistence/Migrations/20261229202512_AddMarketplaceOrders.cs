using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace QBWallet.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261229202512_AddMarketplaceOrders : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "MarketplaceOrders",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                RequestId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                BuyerId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                SellerId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                StoreId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                StoreName = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                SubtotalCents = table.Column<long>(type: "bigint", nullable: false),
                PlatformFeeCents = table.Column<long>(type: "bigint", nullable: false),
                Status = table.Column<int>(type: "int", nullable: false),
                CreatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                UpdatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_MarketplaceOrders", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "MarketplaceOrderLine",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                OrderId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                ProductId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                ProductName = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                UnitPriceCents = table.Column<long>(type: "bigint", nullable: false),
                Quantity = table.Column<int>(type: "int", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_MarketplaceOrderLine", x => x.Id);
                table.ForeignKey(
                    name: "FK_MarketplaceOrderLine_MarketplaceOrders_OrderId",
                    column: x => x.OrderId,
                    principalTable: "MarketplaceOrders",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_MarketplaceOrderLine_OrderId",
            table: "MarketplaceOrderLine",
            column: "OrderId");

        migrationBuilder.CreateIndex(
            name: "IX_MarketplaceOrders_BuyerId_RequestId_StoreId",
            table: "MarketplaceOrders",
            columns: new[] { "BuyerId", "RequestId", "StoreId" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_MarketplaceOrders_SellerId",
            table: "MarketplaceOrders",
            column: "SellerId");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "MarketplaceOrderLine");

        migrationBuilder.DropTable(
            name: "MarketplaceOrders");
    }
}
