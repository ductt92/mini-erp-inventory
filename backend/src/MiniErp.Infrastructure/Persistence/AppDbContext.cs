using Microsoft.EntityFrameworkCore;
using MiniErp.Application.Common.Interfaces;
using MiniErp.Domain.Entities;

namespace MiniErp.Infrastructure.Persistence;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options), IAppDbContext
{
    public DbSet<Category> Categories => Set<Category>();
    public DbSet<Supplier> Suppliers => Set<Supplier>();
    public DbSet<Warehouse> Warehouses => Set<Warehouse>();
    public DbSet<Product> Products => Set<Product>();
    public DbSet<StockItem> StockItems => Set<StockItem>();
    public DbSet<StockTransaction> StockTransactions => Set<StockTransaction>();
    public DbSet<PurchaseOrder> PurchaseOrders => Set<PurchaseOrder>();
    public DbSet<PurchaseOrderLine> PurchaseOrderLines => Set<PurchaseOrderLine>();
    public DbSet<SupplierPayment> SupplierPayments => Set<SupplierPayment>();
    public DbSet<GoodsReceipt> GoodsReceipts => Set<GoodsReceipt>();
    public DbSet<GoodsReceiptLine> GoodsReceiptLines => Set<GoodsReceiptLine>();
    public DbSet<PaymentAllocation> PaymentAllocations => Set<PaymentAllocation>();
    public DbSet<Customer> Customers => Set<Customer>();
    public DbSet<PriceLevel> PriceLevels => Set<PriceLevel>();
    public DbSet<PriceRule> PriceRules => Set<PriceRule>();
    public DbSet<CustomerFee> CustomerFees => Set<CustomerFee>();
    public DbSet<SalesOrder> SalesOrders => Set<SalesOrder>();
    public DbSet<SalesOrderLine> SalesOrderLines => Set<SalesOrderLine>();
    public DbSet<SalesOrderFee> SalesOrderFees => Set<SalesOrderFee>();
    public DbSet<CustomerReceipt> CustomerReceipts => Set<CustomerReceipt>();
    public DbSet<ReceiptAllocation> ReceiptAllocations => Set<ReceiptAllocation>();
    public DbSet<Account> Accounts => Set<Account>();
    public DbSet<JournalEntry> JournalEntries => Set<JournalEntry>();
    public DbSet<JournalLine> JournalLines => Set<JournalLine>();
    public DbSet<AccountingPeriod> AccountingPeriods => Set<AccountingPeriod>();
    public DbSet<AppUser> Users => Set<AppUser>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);

        // rowversion chỉ có trên SQL Server; SQLite (dùng cho test) bỏ qua concurrency token.
        if (Database.IsSqlServer())
            modelBuilder.Entity<StockItem>().Property(s => s.RowVersion).IsRowVersion();
        else
        {
            modelBuilder.Entity<StockItem>().Ignore(s => s.RowVersion);
            // SQLite lưu decimal dạng TEXT nên so sánh trong CHECK là so chuỗi ("9000.00" > "10000.00"): bỏ các ràng buộc
            // so sánh tiền, domain đã chặn. Trên SQL Server chúng vẫn được tạo qua migration.
            foreach (var entity in modelBuilder.Model.GetEntityTypes())
                foreach (var ck in entity.GetCheckConstraints().Where(c => c.Name is "CK_GoodsReceipts_Paid" or "CK_SalesOrders_Paid" or "CK_JournalLines_OneSide").ToList())
                    entity.RemoveCheckConstraint(ck.ModelName);
        }
    }

    public async Task<T> ExecuteInTransactionAsync<T>(Func<CancellationToken, Task<T>> action, CancellationToken ct = default)
    {
        if (Database.CurrentTransaction != null) return await action(ct);
        var strategy = Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async () =>
        {
            await using var tx = await Database.BeginTransactionAsync(ct);
            try
            {
                var result = await action(ct);
                await tx.CommitAsync(ct);
                return result;
            }
            catch
            {
                await tx.RollbackAsync(ct);
                ChangeTracker.Clear();
                throw;
            }
        });
    }
}
