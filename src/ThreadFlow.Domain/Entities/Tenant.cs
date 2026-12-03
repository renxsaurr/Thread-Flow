namespace ThreadFlow.Domain.Modules.TenantAdministration;

/// <summary>Platform-level record used to locate a tenant's separate business databases.</summary>
public sealed class Tenant
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string CompanySize { get; set; } = "Micro";
    public Guid DatabaseGroupId { get; set; }
    public bool IsActive { get; set; } = true;
    public string LocalDatabaseName { get; set; } = string.Empty;
    public string CloudDatabaseName { get; set; } = string.Empty;
    /// <summary>Configuration key for this tenant's local SQL Server connection.</summary>
    public string LocalConnectionStringName { get; set; } = string.Empty;
    /// <summary>Configuration key for this tenant's cloud SQL Server connection.</summary>
    public string CloudConnectionStringName { get; set; } = string.Empty;
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}
