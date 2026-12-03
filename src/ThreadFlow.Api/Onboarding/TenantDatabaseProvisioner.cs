using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using ThreadFlow.Api.Tenancy;
using ThreadFlow.Infrastructure.data.Tenant;

namespace ThreadFlow.Api.Onboarding;

public sealed class TenantDatabaseProvisioner(IConfiguration configuration)
    : ITenantDatabaseProvisioner
{
    public async Task ProvisionAsync(
        string connectionStringName,
        string databaseName,
        CancellationToken cancellationToken)
    {
        var serverConnection = configuration.GetConnectionString(connectionStringName)
            ?? throw new InvalidOperationException(
                $"Tenant SQL Server connection '{connectionStringName}' is not configured.");

        var databaseConnection = new SqlConnectionStringBuilder(serverConnection)
        {
            InitialCatalog = databaseName
        }.ConnectionString;

        var options = new DbContextOptionsBuilder<TenantDbContext>()
            .UseSqlServer(databaseConnection)
            .Options;

        await using var tenantDb = new TenantDbContext(options);
        await tenantDb.Database.MigrateAsync(cancellationToken);

        await TenantBranchDefaults.EnsureMainBranchAsync(tenantDb, cancellationToken);
    }
}
