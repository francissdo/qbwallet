using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace QBWallet.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261229205042_AddAdminModule : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>(
            name: "IsSuspended",
            table: "AspNetUsers",
            type: "bit",
            nullable: false,
            defaultValue: false);

        migrationBuilder.CreateTable(
            name: "AdminAuditEntries",
            columns: table => new
            {
                Id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("SqlServer:Identity", "1, 1"),
                AtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                AdminId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Action = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                TargetType = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                TargetId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                Details = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: false),
                Reason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AdminAuditEntries", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "AppSettings",
            columns: table => new
            {
                Id = table.Column<int>(type: "int", nullable: false),
                AppName = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                Theme = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                AccentColor = table.Column<string>(type: "nvarchar(7)", maxLength: 7, nullable: true),
                Announcement = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                MarketplaceEnabled = table.Column<bool>(type: "bit", nullable: false),
                LotteryEnabled = table.Column<bool>(type: "bit", nullable: false),
                RegistrationOpen = table.Column<bool>(type: "bit", nullable: false),
                Revision = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AppSettings", x => x.Id);
                table.CheckConstraint("CK_AppSettings_Singleton", "[Id] = 1");
            });

        migrationBuilder.InsertData(
            table: "AppSettings",
            columns: new[] { "Id", "AccentColor", "Announcement", "AppName", "LotteryEnabled", "MarketplaceEnabled", "RegistrationOpen", "Revision", "Theme" },
            values: new object[] { 1, null, "", "QBWallet", true, true, true, new Guid("00000000-0000-0000-0000-000000000000"), "midnight" });

        migrationBuilder.InsertData(
            table: "AspNetRoles",
            columns: new[] { "Id", "ConcurrencyStamp", "Name", "NormalizedName" },
            values: new object[] { new Guid("7f3a1c52-9d4e-4b6a-8f21-5c0e2b7a9d10"), "7f3a1c52-9d4e-4b6a-8f21-5c0e2b7a9d10", "Admin", "ADMIN" });

        migrationBuilder.CreateIndex(
            name: "IX_AdminAuditEntries_AtUtc",
            table: "AdminAuditEntries",
            column: "AtUtc");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "AdminAuditEntries");

        migrationBuilder.DropTable(
            name: "AppSettings");

        migrationBuilder.DeleteData(
            table: "AspNetRoles",
            keyColumn: "Id",
            keyValue: new Guid("7f3a1c52-9d4e-4b6a-8f21-5c0e2b7a9d10"));

        migrationBuilder.DropColumn(
            name: "IsSuspended",
            table: "AspNetUsers");
    }
}
