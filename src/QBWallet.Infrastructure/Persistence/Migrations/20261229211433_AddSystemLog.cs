using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace QBWallet.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261229211433_AddSystemLog : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "LogEntries",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                AtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                Level = table.Column<int>(type: "int", nullable: false),
                Category = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                Message = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: false),
                Exception = table.Column<string>(type: "nvarchar(max)", nullable: true),
                EventId = table.Column<int>(type: "int", nullable: false),
                TraceId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                Path = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                Server = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_LogEntries", x => x.Id)
                    .Annotation("SqlServer:Clustered", false);
            });

        migrationBuilder.CreateIndex(
            name: "IX_LogEntries_AtUtc",
            table: "LogEntries",
            column: "AtUtc")
            .Annotation("SqlServer:Clustered", true);

        migrationBuilder.CreateIndex(
            name: "IX_LogEntries_Level_AtUtc",
            table: "LogEntries",
            columns: new[] { "Level", "AtUtc" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "LogEntries");
    }
}
