using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ThreadFlow.Infrastructure.Migrations.Tenant
{
    /// <inheritdoc />
    public partial class AddSalePromotionSnapshots : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "PromotionDiscountAmount", table: "Sales", type: "decimal(18,2)",
                precision: 18, scale: 2, nullable: false, defaultValue: 0m);
            migrationBuilder.AddColumn<Guid>(
                name: "PromotionId", table: "SaleLines", type: "uniqueidentifier", nullable: true);
            migrationBuilder.AddColumn<string>(
                name: "PromotionName", table: "SaleLines", type: "nvarchar(120)", maxLength: 120, nullable: true);
            migrationBuilder.AddColumn<decimal>(
                name: "PromotionDiscountAmount", table: "SaleLines", type: "decimal(18,2)",
                precision: 18, scale: 2, nullable: false, defaultValue: 0m);
            migrationBuilder.AddColumn<decimal>(
                name: "PromotionDiscountPerUnit", table: "SaleLines", type: "decimal(18,2)",
                precision: 18, scale: 2, nullable: false, defaultValue: 0m);
            migrationBuilder.CreateIndex(
                name: "IX_SaleLines_PromotionId", table: "SaleLines", column: "PromotionId");
            migrationBuilder.AddForeignKey(
                name: "FK_SaleLines_Promotions_PromotionId", table: "SaleLines", column: "PromotionId",
                principalTable: "Promotions", principalColumn: "Id", onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(name: "FK_SaleLines_Promotions_PromotionId", table: "SaleLines");
            migrationBuilder.DropIndex(name: "IX_SaleLines_PromotionId", table: "SaleLines");
            migrationBuilder.DropColumn(name: "PromotionDiscountAmount", table: "Sales");
            migrationBuilder.DropColumn(name: "PromotionId", table: "SaleLines");
            migrationBuilder.DropColumn(name: "PromotionName", table: "SaleLines");
            migrationBuilder.DropColumn(name: "PromotionDiscountAmount", table: "SaleLines");
            migrationBuilder.DropColumn(name: "PromotionDiscountPerUnit", table: "SaleLines");
        }
    }
}
