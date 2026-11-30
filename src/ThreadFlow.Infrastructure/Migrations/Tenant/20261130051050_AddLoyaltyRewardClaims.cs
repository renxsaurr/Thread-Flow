using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ThreadFlow.Infrastructure.Migrations.Tenant
{
    /// <inheritdoc />
    public partial class AddLoyaltyRewardClaims : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "RewardClaimId",
                table: "Sales",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "RewardDiscountAmount",
                table: "Sales",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "RewardName",
                table: "Sales",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "RewardClaimId",
                table: "LoyaltyTransactions",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "DiscountAmount",
                table: "LoyaltyRewards",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.CreateTable(
                name: "LoyaltyRewardClaims",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CustomerId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RewardId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RewardName = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    PointsCost = table.Column<int>(type: "int", nullable: false),
                    DiscountAmount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    Status = table.Column<string>(type: "nvarchar(24)", maxLength: 24, nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    CreatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    UsedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    UsedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    SaleId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ReservationId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ReservedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ReservedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LoyaltyRewardClaims", x => x.Id);
                    table.ForeignKey(
                        name: "FK_LoyaltyRewardClaims_Customers_CustomerId",
                        column: x => x.CustomerId,
                        principalTable: "Customers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_LoyaltyRewardClaims_LoyaltyRewards_RewardId",
                        column: x => x.RewardId,
                        principalTable: "LoyaltyRewards",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Sales_RewardClaimId",
                table: "Sales",
                column: "RewardClaimId");

            migrationBuilder.CreateIndex(
                name: "IX_LoyaltyTransactions_RewardClaimId",
                table: "LoyaltyTransactions",
                column: "RewardClaimId");

            migrationBuilder.CreateIndex(
                name: "IX_LoyaltyRewardClaims_CustomerId_Status_CreatedAtUtc",
                table: "LoyaltyRewardClaims",
                columns: new[] { "CustomerId", "Status", "CreatedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_LoyaltyRewardClaims_RewardId",
                table: "LoyaltyRewardClaims",
                column: "RewardId");

            migrationBuilder.CreateIndex(
                name: "IX_LoyaltyRewardClaims_ReservationId",
                table: "LoyaltyRewardClaims",
                column: "ReservationId");

            migrationBuilder.CreateIndex(
                name: "IX_LoyaltyRewardClaims_SaleId",
                table: "LoyaltyRewardClaims",
                column: "SaleId");

            migrationBuilder.AddForeignKey(
                name: "FK_LoyaltyTransactions_LoyaltyRewardClaims_RewardClaimId",
                table: "LoyaltyTransactions",
                column: "RewardClaimId",
                principalTable: "LoyaltyRewardClaims",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_LoyaltyTransactions_LoyaltyRewardClaims_RewardClaimId",
                table: "LoyaltyTransactions");

            migrationBuilder.DropTable(name: "LoyaltyRewardClaims");

            migrationBuilder.DropIndex(name: "IX_Sales_RewardClaimId", table: "Sales");
            migrationBuilder.DropIndex(name: "IX_LoyaltyTransactions_RewardClaimId", table: "LoyaltyTransactions");

            migrationBuilder.DropColumn(name: "RewardClaimId", table: "Sales");
            migrationBuilder.DropColumn(name: "RewardDiscountAmount", table: "Sales");
            migrationBuilder.DropColumn(name: "RewardName", table: "Sales");
            migrationBuilder.DropColumn(name: "RewardClaimId", table: "LoyaltyTransactions");
            migrationBuilder.DropColumn(name: "DiscountAmount", table: "LoyaltyRewards");
        }
    }
}
