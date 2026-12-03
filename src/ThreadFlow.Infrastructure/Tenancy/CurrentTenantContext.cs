namespace ThreadFlow.Infrastructure.Tenancy;

public sealed class CurrentTenantContext : ICurrentTenantContext
{
    public Guid TenantId { get; private set; }
    public string Code { get; private set; } = string.Empty;
    public string CompanySize { get; private set; } = string.Empty;
    public string DatabaseName { get; private set; } = string.Empty;
    public string ConnectionStringName { get; private set; } = string.Empty;
    public bool IsResolved { get; private set; }

    public void Set(
        Guid tenantId,
        string code,
        string companySize,
        string databaseName,
        string connectionStringName)
    {
        TenantId = tenantId;
        Code = code;
        CompanySize = companySize;
        DatabaseName = databaseName;
        ConnectionStringName = connectionStringName;
        IsResolved = true;
    }
}
