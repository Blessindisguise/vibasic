using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Vibasic.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class PurchaseOrderReport : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "ReportId",
                table: "PurchaseOrder",
                type: "int",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_PurchaseOrder_ReportId",
                table: "PurchaseOrder",
                column: "ReportId");

            migrationBuilder.AddForeignKey(
                name: "FK_PurchaseOrder_ReplenishmentReport_ReportId",
                table: "PurchaseOrder",
                column: "ReportId",
                principalTable: "ReplenishmentReport",
                principalColumn: "ReportId",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_PurchaseOrder_ReplenishmentReport_ReportId",
                table: "PurchaseOrder");

            migrationBuilder.DropIndex(
                name: "IX_PurchaseOrder_ReportId",
                table: "PurchaseOrder");

            migrationBuilder.DropColumn(
                name: "ReportId",
                table: "PurchaseOrder");
        }
    }
}
