using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SettleDesk.Infrastructure.Persistence.Migrations.SqlServer
{
    /// <inheritdoc />
    public partial class QualityTerms : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "PriceAdjustmentPerUnit",
                table: "discrepancies",
                type: "decimal(18,4)",
                precision: 18,
                scale: 4,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "RealizedDockagePercent",
                table: "deliveries",
                type: "decimal(5,2)",
                precision: 5,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RealizedGrade",
                table: "deliveries",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "DockageAllowancePercent",
                table: "contracts",
                type: "decimal(5,2)",
                precision: 5,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Grade",
                table: "contracts",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "PriceAdjustmentPerUnit",
                table: "discrepancies");

            migrationBuilder.DropColumn(
                name: "RealizedDockagePercent",
                table: "deliveries");

            migrationBuilder.DropColumn(
                name: "RealizedGrade",
                table: "deliveries");

            migrationBuilder.DropColumn(
                name: "DockageAllowancePercent",
                table: "contracts");

            migrationBuilder.DropColumn(
                name: "Grade",
                table: "contracts");
        }
    }
}
