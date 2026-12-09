namespace MiniErp.Application.Features.Reports;

public record GetInventoryValuationQuery(int? WarehouseId) : IRequest<IReadOnlyList<InventoryValuationRow>>;
public record GetSupplierDebtQuery(DateTime? AsOf) : IRequest<IReadOnlyList<SupplierDebtRow>>;
public record GetLowStockQuery : IRequest<IReadOnlyList<LowStockRow>>;
public record GetDashboardQuery : IRequest<DashboardSummary>;

public class ReportHandlers(IReportService reports, ICacheService cache, IDateTimeProvider clock) :
    IRequestHandler<GetInventoryValuationQuery, IReadOnlyList<InventoryValuationRow>>,
    IRequestHandler<GetSupplierDebtQuery, IReadOnlyList<SupplierDebtRow>>,
    IRequestHandler<GetLowStockQuery, IReadOnlyList<LowStockRow>>,
    IRequestHandler<GetDashboardQuery, DashboardSummary>
{
    public Task<IReadOnlyList<InventoryValuationRow>> Handle(GetInventoryValuationQuery r, CancellationToken ct) =>
        reports.GetInventoryValuationAsync(r.WarehouseId, ct);

    public Task<IReadOnlyList<SupplierDebtRow>> Handle(GetSupplierDebtQuery r, CancellationToken ct) =>
        reports.GetSupplierDebtAsync(r.AsOf ?? clock.UtcNow, ct);

    public Task<IReadOnlyList<LowStockRow>> Handle(GetLowStockQuery r, CancellationToken ct) => reports.GetLowStockAsync(ct);

    /// <summary>Dashboard cache 5 phút trên Redis; bị xoá khi có duyệt đơn / nhập xuất kho / thanh toán.</summary>
    public Task<DashboardSummary> Handle(GetDashboardQuery r, CancellationToken ct) =>
        cache.GetOrCreateAsync(CacheAreas.Dashboard, "summary", () => reports.GetDashboardAsync(ct), TimeSpan.FromMinutes(5), ct);
}
