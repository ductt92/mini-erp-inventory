namespace MiniErp.Application.Common.Models;

public record PagedResult<T>(IReadOnlyList<T> Items, int Total, int Page, int PageSize)
{
    public int TotalPages => PageSize == 0 ? 0 : (int)Math.Ceiling(Total / (double)PageSize);
}

/// <summary>Tham số chung cho mọi API danh sách: phân trang, tìm kiếm, sắp xếp.</summary>
public abstract record PagedRequest
{
    public int Page { get; init; } = 1;
    public int PageSize { get; init; } = 20;
    public string? Search { get; init; }
    public string? SortBy { get; init; }
    public bool SortDesc { get; init; }
}

public record AuditLogEntry
{
    public string? Id { get; init; }
    public string Entity { get; init; } = default!;
    public string EntityId { get; init; } = default!;
    public string Action { get; init; } = default!;
    public string? UserName { get; init; }
    public DateTime Timestamp { get; init; }
    public Dictionary<string, string?> Changes { get; init; } = new();
}

public record AuditLogQuery
{
    public int Page { get; init; } = 1;
    public int PageSize { get; init; } = 20;
    public string? Entity { get; init; }
    public string? EntityId { get; init; }
    public string? UserName { get; init; }
    public DateTime? From { get; init; }
    public DateTime? To { get; init; }
}

public record AuditStatItem(string Key, long Count);
public record AuditDailyItem(string Date, long Count);
public record AuditStats(IReadOnlyList<AuditStatItem> ByEntity, IReadOnlyList<AuditStatItem> ByAction,
    IReadOnlyList<AuditStatItem> ByUser, IReadOnlyList<AuditDailyItem> ByDay);

public record InventoryValuationRow(int WarehouseId, string WarehouseName, int ProductId, string Sku, string ProductName,
    string CategoryName, int Quantity, decimal CostPrice, decimal StockValue, int ReorderLevel, bool IsLowStock);

public record SupplierDebtRow(int SupplierId, string SupplierCode, string SupplierName, decimal TotalPurchased,
    decimal TotalPaid, decimal Balance, decimal OverdueAmount, DateTime? LastReceiptDate);

public record LowStockRow(int ProductId, string Sku, string ProductName, int TotalQuantity, int ReorderLevel, int Shortage);

public record DashboardSummary(int ProductCount, int SupplierCount, int WarehouseCount, int PendingApprovalCount,
    int LowStockCount, decimal StockValue, decimal PayableBalance, decimal PurchasedThisMonth);
