namespace MiniErp.Application.Common.Interfaces;

public interface IAppDbContext
{
    DbSet<Category> Categories { get; }
    DbSet<Supplier> Suppliers { get; }
    DbSet<Warehouse> Warehouses { get; }
    DbSet<Product> Products { get; }
    DbSet<StockItem> StockItems { get; }
    DbSet<StockTransaction> StockTransactions { get; }
    DbSet<PurchaseOrder> PurchaseOrders { get; }
    DbSet<PurchaseOrderLine> PurchaseOrderLines { get; }
    DbSet<SupplierPayment> SupplierPayments { get; }
    DbSet<GoodsReceipt> GoodsReceipts { get; }
    DbSet<GoodsReceiptLine> GoodsReceiptLines { get; }
    DbSet<PaymentAllocation> PaymentAllocations { get; }
    DbSet<Customer> Customers { get; }
    DbSet<PriceLevel> PriceLevels { get; }
    DbSet<PriceRule> PriceRules { get; }
    DbSet<CustomerFee> CustomerFees { get; }
    DbSet<SalesOrder> SalesOrders { get; }
    DbSet<SalesOrderLine> SalesOrderLines { get; }
    DbSet<SalesOrderFee> SalesOrderFees { get; }
    DbSet<CustomerReceipt> CustomerReceipts { get; }
    DbSet<ReceiptAllocation> ReceiptAllocations { get; }
    DbSet<Account> Accounts { get; }
    DbSet<JournalEntry> JournalEntries { get; }
    DbSet<JournalLine> JournalLines { get; }
    DbSet<AccountingPeriod> AccountingPeriods { get; }
    DbSet<AppUser> Users { get; }

    Task<int> SaveChangesAsync(CancellationToken ct = default);

    /// <summary>Chạy action trong 1 DB transaction (kèm retry strategy của SQL Server). Lỗi giữa chừng thì rollback toàn bộ.</summary>
    Task<T> ExecuteInTransactionAsync<T>(Func<CancellationToken, Task<T>> action, CancellationToken ct = default);
}

public interface ICurrentUser
{
    int? UserId { get; }
    string UserName { get; }
    bool IsInRole(UserRole role);
}

public interface IDateTimeProvider
{
    DateTime UtcNow { get; }
}

public interface IPasswordHasher
{
    string Hash(string password);
    bool Verify(string password, string hash);
}

public interface IJwtTokenService
{
    (string Token, DateTime ExpiresAt) CreateToken(AppUser user);
}

/// <summary>Cache phân vùng theo "area"; Invalidate(area) làm mọi key của area hết hiệu lực (dùng version key trên Redis).</summary>
public interface ICacheService
{
    Task<T> GetOrCreateAsync<T>(string area, string key, Func<Task<T>> factory, TimeSpan? ttl = null, CancellationToken ct = default);
    Task InvalidateAsync(string area, CancellationToken ct = default);
}

public static class CacheAreas
{
    public const string Products = "products";
    public const string Dashboard = "dashboard";
}

/// <summary>Nhật ký thao tác lưu trên MongoDB.</summary>
public interface IAuditLogService
{
    Task WriteManyAsync(IEnumerable<AuditLogEntry> entries, CancellationToken ct = default);
    Task<PagedResult<AuditLogEntry>> QueryAsync(AuditLogQuery query, CancellationToken ct = default);
    /// <summary>Thống kê số thao tác theo entity/hành động/người dùng (MongoDB aggregation pipeline).</summary>
    Task<AuditStats> GetStatsAsync(int days, CancellationToken ct = default);
}

/// <summary>Báo cáo chạy bằng stored procedure / view trên SQL Server.</summary>
public interface IReportService
{
    Task<IReadOnlyList<InventoryValuationRow>> GetInventoryValuationAsync(int? warehouseId, CancellationToken ct = default);
    Task<IReadOnlyList<SupplierDebtRow>> GetSupplierDebtAsync(DateTime asOf, CancellationToken ct = default);
    Task<IReadOnlyList<LowStockRow>> GetLowStockAsync(CancellationToken ct = default);
    Task<DashboardSummary> GetDashboardAsync(CancellationToken ct = default);
}
