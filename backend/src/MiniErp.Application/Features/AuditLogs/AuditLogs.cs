namespace MiniErp.Application.Features.AuditLogs;

public record GetAuditLogsQuery(AuditLogQuery Query) : IRequest<PagedResult<AuditLogEntry>>;
public record GetAuditStatsQuery(int Days = 30) : IRequest<AuditStats>;

public class AuditLogHandlers(IAuditLogService audit) :
    IRequestHandler<GetAuditLogsQuery, PagedResult<AuditLogEntry>>,
    IRequestHandler<GetAuditStatsQuery, AuditStats>
{
    public Task<PagedResult<AuditLogEntry>> Handle(GetAuditLogsQuery r, CancellationToken ct) => audit.QueryAsync(r.Query, ct);
    public Task<AuditStats> Handle(GetAuditStatsQuery r, CancellationToken ct) => audit.GetStatsAsync(Math.Clamp(r.Days, 1, 365), ct);
}
