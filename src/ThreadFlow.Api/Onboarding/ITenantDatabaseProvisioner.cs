namespace ThreadFlow.Api.Onboarding;

public interface ITenantDatabaseProvisioner
{
    Task ProvisionAsync(
        string connectionStringName,
        string databaseName,
        CancellationToken cancellationToken);
}
