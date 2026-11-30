using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ThreadFlow.Infrastructure.Migrations.Tenant
{
    /// <inheritdoc />
    public partial class AddPurchaseOrderApprovalWorkflow : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "Revision",
                table: "PurchaseOrders",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "Revision",
                table: "MaterialPurchaseOrders",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "ApprovedRevision",
                table: "BranchOperationalRequests",
                type: "int",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_BranchOperationalRequests_RelatedRecordId",
                table: "BranchOperationalRequests",
                column: "RelatedRecordId");

            migrationBuilder.CreateIndex(
                name: "IX_BranchOperationalRequests_RelatedRecordId_RequestType",
                table: "BranchOperationalRequests",
                columns: new[] { "RelatedRecordId", "RequestType" },
                unique: true,
                filter: "[Status] = 'Pending' AND [RequestType] IN ('PurchaseOrderApproval', 'MaterialOrderApproval')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_BranchOperationalRequests_RelatedRecordId",
                table: "BranchOperationalRequests");

            migrationBuilder.DropIndex(
                name: "IX_BranchOperationalRequests_RelatedRecordId_RequestType",
                table: "BranchOperationalRequests");

            migrationBuilder.DropColumn(
                name: "Revision",
                table: "PurchaseOrders");

            migrationBuilder.DropColumn(
                name: "Revision",
                table: "MaterialPurchaseOrders");

            migrationBuilder.DropColumn(
                name: "ApprovedRevision",
                table: "BranchOperationalRequests");
        }
    }
}
