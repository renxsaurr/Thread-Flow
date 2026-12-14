using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ThreadFlow.Api.Authentication;
using ThreadFlow.Api.Modules.PlatformAdministration;
using ThreadFlow.Infrastructure.data.Master;

namespace ThreadFlow.Api.Controllers;

[ApiController]
[Authorize(Roles = ThreadFlowRoles.PlatformAdmin)]
[Route("api/platform/audit-logs")]
public sealed class PlatformAuditLogsController(MasterDbContext masterDb) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<PlatformAuditLogResponse>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<PlatformAuditLogResponse>>> Get(
        [FromQuery] int take = 100,
        CancellationToken cancellationToken = default)
    {
        take = Math.Clamp(take, 1, 500);
        var entries = await masterDb.PlatformAuditEntries
            .AsNoTracking()
            .OrderByDescending(entry => entry.OccurredAtUtc)
            .Take(take)
            .ToListAsync(cancellationToken);

        return Ok(await PlatformAuditLogReader.DescribeAsync(masterDb, entries, cancellationToken));
    }
}

public sealed record PlatformAuditLogResponse(
    Guid Id,
    Guid? ActorUserId,
    string? ActorEmail,
    string Tenant,
    string Action,
    string EntityType,
    string EntityId,
    string Summary,
    DateTime OccurredAtUtc);
