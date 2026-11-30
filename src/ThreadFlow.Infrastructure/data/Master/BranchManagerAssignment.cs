namespace ThreadFlow.Infrastructure.data.Master;

/// <summary>
/// The auditable record of which employee managed which branch, and when. Branches live in each
/// tenant's business database while accounts live here, so BranchId is stored as a value with no
/// cross-database foreign key. A filtered unique index keeps at most one open assignment per
/// branch and per manager.
/// </summary>
public sealed class BranchManagerAssignment
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TenantId { get; set; }
    public Guid BranchId { get; set; }
    public Guid ManagerUserId { get; set; }
    public DateTime AssignedAtUtc { get; set; } = DateTime.UtcNow;
    public Guid? AssignedByUserId { get; set; }
    public DateTime? EndedAtUtc { get; set; }
    public Guid? EndedByUserId { get; set; }
    public string? EndReason { get; set; }
}
