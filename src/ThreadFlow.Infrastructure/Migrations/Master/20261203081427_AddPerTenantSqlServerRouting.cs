using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ThreadFlow.Infrastructure.Migrations.Master
{
    /// <inheritdoc />
    public partial class AddPerTenantSqlServerRouting : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "CloudConnectionStringName",
                table: "Tenants",
                type: "nvarchar(64)",
                maxLength: 64,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "LocalConnectionStringName",
                table: "Tenants",
                type: "nvarchar(64)",
                maxLength: 64,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "CloudConnectionStringName",
                table: "TenantDatabaseGroups",
                type: "nvarchar(64)",
                maxLength: 64,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "LocalConnectionStringName",
                table: "TenantDatabaseGroups",
                type: "nvarchar(64)",
                maxLength: 64,
                nullable: false,
                defaultValue: "");

            migrationBuilder.UpdateData(
                table: "TenantDatabaseGroups",
                keyColumn: "Id",
                keyValue: new Guid("20000000-0000-0000-0000-000000000001"),
                columns: new[] { "CloudConnectionStringName", "LocalConnectionStringName" },
                values: new object[] { "TenantCloudServerA", "TenantServerA" });

            migrationBuilder.UpdateData(
                table: "TenantDatabaseGroups",
                keyColumn: "Id",
                keyValue: new Guid("20000000-0000-0000-0000-000000000002"),
                columns: new[] { "CloudConnectionStringName", "LocalConnectionStringName" },
                values: new object[] { "TenantCloudServerB", "TenantServerB" });

            migrationBuilder.UpdateData(
                table: "TenantDatabaseGroups",
                keyColumn: "Id",
                keyValue: new Guid("20000000-0000-0000-0000-000000000003"),
                columns: new[] { "CloudConnectionStringName", "LocalConnectionStringName" },
                values: new object[] { "TenantCloudServerC", "TenantServerC" });

            // Existing tenant rows may include companies created after the original seed rows.
            // Copy the host defaults from their group so every tenant is routable after migration.
            migrationBuilder.Sql("""
                UPDATE tenant
                SET LocalConnectionStringName = hostingGroup.LocalConnectionStringName,
                    CloudConnectionStringName = hostingGroup.CloudConnectionStringName
                FROM dbo.Tenants AS tenant
                INNER JOIN dbo.TenantDatabaseGroups AS hostingGroup
                    ON hostingGroup.Id = tenant.DatabaseGroupId;
                """);

            migrationBuilder.UpdateData(
                table: "Tenants",
                keyColumn: "Id",
                keyValue: new Guid("10000000-0000-0000-0000-000000000001"),
                columns: new[] { "CloudConnectionStringName", "LocalConnectionStringName" },
                values: new object[] { "TenantCloudServerA", "TenantServerA" });

            migrationBuilder.UpdateData(
                table: "Tenants",
                keyColumn: "Id",
                keyValue: new Guid("10000000-0000-0000-0000-000000000002"),
                columns: new[] { "CloudConnectionStringName", "LocalConnectionStringName" },
                values: new object[] { "TenantCloudServerB", "TenantServerB" });

            migrationBuilder.UpdateData(
                table: "Tenants",
                keyColumn: "Id",
                keyValue: new Guid("10000000-0000-0000-0000-000000000003"),
                columns: new[] { "CloudConnectionStringName", "LocalConnectionStringName" },
                values: new object[] { "TenantCloudServerC", "TenantServerC" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "CloudConnectionStringName",
                table: "Tenants");

            migrationBuilder.DropColumn(
                name: "LocalConnectionStringName",
                table: "Tenants");

            migrationBuilder.DropColumn(
                name: "CloudConnectionStringName",
                table: "TenantDatabaseGroups");

            migrationBuilder.DropColumn(
                name: "LocalConnectionStringName",
                table: "TenantDatabaseGroups");
        }
    }
}
