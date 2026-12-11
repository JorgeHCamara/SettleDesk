using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SettleDesk.Infrastructure.Persistence.Migrations.SqlServer
{
    /// <inheritdoc />
    public partial class ReconciliationReports : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "reconciliation_reports",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RunId = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    Status = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    StartedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    ComparedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    CompletedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    InvoicesChecked = table.Column<int>(type: "int", nullable: false),
                    DeliveriesChecked = table.Column<int>(type: "int", nullable: false),
                    SettlementLinesChecked = table.Column<int>(type: "int", nullable: false),
                    DocumentsChecked = table.Column<int>(type: "int", nullable: false),
                    LeftoverCount = table.Column<int>(type: "int", nullable: false),
                    Leftovers = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    FailureReason = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_reconciliation_reports", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_reconciliation_reports_RunId",
                table: "reconciliation_reports",
                column: "RunId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_reconciliation_reports_StartedAt",
                table: "reconciliation_reports",
                column: "StartedAt");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "reconciliation_reports");
        }
    }
}
