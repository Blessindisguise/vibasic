using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Vibasic.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class PurchaseOrderCancelFromPurchasing : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_PurchaseOrder_User_CancelledBy",
                table: "PurchaseOrder");

            migrationBuilder.DropIndex(
                name: "IX_PurchaseOrder_CancelledBy",
                table: "PurchaseOrder");

            migrationBuilder.DropColumn(
                name: "CancelledBy",
                table: "PurchaseOrder");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "CancelledBy",
                table: "PurchaseOrder",
                type: "int",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_PurchaseOrder_CancelledBy",
                table: "PurchaseOrder",
                column: "CancelledBy");

            migrationBuilder.AddForeignKey(
                name: "FK_PurchaseOrder_User_CancelledBy",
                table: "PurchaseOrder",
                column: "CancelledBy",
                principalTable: "User",
                principalColumn: "UserId",
                onDelete: ReferentialAction.Restrict);
        }
    }
}
