using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace QBWallet.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261229203842_AddCommissionsAndLottery : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "CommissionRates",
            columns: table => new
            {
                Feature = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                RateBasisPoints = table.Column<int>(type: "int", nullable: false),
                FlatFee = table.Column<long>(type: "bigint", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_CommissionRates", x => x.Feature);
                table.CheckConstraint("CK_CommissionRates_Range", "[RateBasisPoints] BETWEEN 0 AND 10000 AND [FlatFee] >= 0");
            });

        migrationBuilder.CreateTable(
            name: "Lotteries",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                CreatorId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Title = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                TicketPrice = table.Column<long>(type: "bigint", nullable: false),
                TicketCount = table.Column<int>(type: "int", nullable: false),
                TicketsSold = table.Column<int>(type: "int", nullable: false),
                MaxTicketsPerUser = table.Column<int>(type: "int", nullable: false),
                PrizePercents = table.Column<string>(type: "nvarchar(max)", nullable: false),
                CommissionBasisPoints = table.Column<int>(type: "int", nullable: false),
                CommissionFlatFee = table.Column<long>(type: "bigint", nullable: false),
                SeedHash = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                Seed = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                Status = table.Column<int>(type: "int", nullable: false),
                ClosedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                Revision = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                CreatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                UpdatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Lotteries", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "LotterySettings",
            columns: table => new
            {
                Id = table.Column<int>(type: "int", nullable: false),
                MaxPool = table.Column<long>(type: "bigint", nullable: false),
                StartingCredits = table.Column<long>(type: "bigint", nullable: false),
                ExpiryDays = table.Column<int>(type: "int", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_LotterySettings", x => x.Id);
                table.CheckConstraint("CK_LotterySettings_Range", "[Id] = 1 AND [MaxPool] BETWEEN 2 AND 1000000000 AND [StartingCredits] >= 0 AND [ExpiryDays] >= 1");
            });

        migrationBuilder.CreateTable(
            name: "PracticeAccounts",
            columns: table => new
            {
                UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Balance = table.Column<long>(type: "bigint", nullable: false),
                Revision = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_PracticeAccounts", x => x.UserId);
                table.CheckConstraint("CK_PracticeAccounts_Balance", "[Balance] >= 0");
            });

        migrationBuilder.CreateTable(
            name: "LotteryTickets",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                LotteryId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Number = table.Column<int>(type: "int", nullable: false),
                BuyerId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                RequestId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                DisclaimerVersion = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                PurchasedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                Place = table.Column<int>(type: "int", nullable: true),
                Prize = table.Column<long>(type: "bigint", nullable: false),
                Commission = table.Column<long>(type: "bigint", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_LotteryTickets", x => x.Id);
                table.ForeignKey(
                    name: "FK_LotteryTickets_Lotteries_LotteryId",
                    column: x => x.LotteryId,
                    principalTable: "Lotteries",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.InsertData(
            table: "CommissionRates",
            columns: new[] { "Feature", "FlatFee", "RateBasisPoints" },
            values: new object[,]
            {
                { "LotteryWinnings", 0L, 500 },
                { "MarketplaceSale", 0L, 500 }
            });

        migrationBuilder.InsertData(
            table: "LotterySettings",
            columns: new[] { "Id", "ExpiryDays", "MaxPool", "StartingCredits" },
            values: new object[] { 1, 30, 10000L, 1000L });

        migrationBuilder.CreateIndex(
            name: "IX_Lotteries_Status_CreatedAtUtc",
            table: "Lotteries",
            columns: new[] { "Status", "CreatedAtUtc" });

        migrationBuilder.CreateIndex(
            name: "IX_LotteryTickets_BuyerId",
            table: "LotteryTickets",
            column: "BuyerId");

        migrationBuilder.CreateIndex(
            name: "IX_LotteryTickets_LotteryId_Number",
            table: "LotteryTickets",
            columns: new[] { "LotteryId", "Number" },
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "CommissionRates");

        migrationBuilder.DropTable(
            name: "LotterySettings");

        migrationBuilder.DropTable(
            name: "LotteryTickets");

        migrationBuilder.DropTable(
            name: "PracticeAccounts");

        migrationBuilder.DropTable(
            name: "Lotteries");
    }
}
