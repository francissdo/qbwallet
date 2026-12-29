using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace QBWallet.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261229183113_AddMarketplaceAttachments : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "MarketplaceAttachments",
            columns: table => new
            {
                ProductId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                FileName = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                Content = table.Column<byte[]>(type: "varbinary(max)", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_MarketplaceAttachments", x => x.ProductId);
                table.ForeignKey(
                    name: "FK_MarketplaceAttachments_MarketplaceProducts_ProductId",
                    column: x => x.ProductId,
                    principalTable: "MarketplaceProducts",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "MarketplaceAttachments");
    }
}
