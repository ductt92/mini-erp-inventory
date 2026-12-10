using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using MiniErp.Application.Common.Interfaces;
using MiniErp.Application.Common.Models;
using MiniErp.Domain.Enums;
using MiniErp.Infrastructure.Persistence;

namespace MiniErp.Infrastructure.Reports;

/// <summary>
/// Báo cáo trên SQL Server: gọi stored procedure / view (định nghĩa trong migration AddReportingObjects).
/// Khi chạy SQLite (test) thì tính bằng LINQ để giữ cùng kết quả.
/// </summary>
public class ReportService(AppDbContext db) : IReportService
{
    private bool IsSqlServer => db.Database.IsSqlServer();

    public async Task<IReadOnlyList<InventoryValuationRow>> GetInventoryValuationAsync(int? warehouseId, CancellationToken ct = default)
    {
        if (IsSqlServer)
            return await db.Database.SqlQueryRaw<InventoryValuationRow>("EXEC dbo.sp_GetInventoryValuation @WarehouseId",
                new SqlParameter("@WarehouseId", (object?)warehouseId ?? DBNull.Value)).ToListAsync(ct);

        var rows = await db.StockItems.AsNoTracking()
            .Where(s => warehouseId == null || s.WarehouseId == warehouseId)
            .Select(s => new { s.WarehouseId, W = s.Warehouse!.Name, s.ProductId, s.Product!.Sku, P = s.Product.Name,
                C = s.Product.Category!.Name, s.Quantity, s.Product.CostPrice, s.Product.ReorderLevel })
            .ToListAsync(ct);
        return rows.Select(r => new InventoryValuationRow(r.WarehouseId, r.W, r.ProductId, r.Sku, r.P, r.C, r.Quantity,
                r.CostPrice, r.Quantity * r.CostPrice, r.ReorderLevel, r.Quantity <= r.ReorderLevel))
            .OrderBy(r => r.WarehouseName).ThenBy(r => r.Sku).ToList();
    }

    public async Task<IReadOnlyList<SupplierDebtRow>> GetSupplierDebtAsync(DateTime asOf, CancellationToken ct = default)
    {
        if (IsSqlServer)
            return await db.Database.SqlQueryRaw<SupplierDebtRow>("EXEC dbo.sp_GetSupplierDebt @AsOf",
                new SqlParameter("@AsOf", asOf)).ToListAsync(ct);

        var suppliers = await db.Suppliers.AsNoTracking().ToListAsync(ct);
        var receipts = await db.GoodsReceipts.AsNoTracking().Where(g => g.ReceivedAt <= asOf)
            .Select(g => new { g.Id, g.SupplierId, g.TotalAmount, g.ReceivedAt, g.DueDate }).ToListAsync(ct);
        var pays = await db.SupplierPayments.AsNoTracking().Where(p => p.PaidAt <= asOf)
            .Select(p => new { p.SupplierId, p.Amount }).ToListAsync(ct);
        var allocated = (await db.PaymentAllocations.AsNoTracking()
                .Join(db.SupplierPayments.Where(p => p.PaidAt <= asOf), a => a.SupplierPaymentId, p => p.Id, (a, p) => new { a.GoodsReceiptId, a.Amount })
                .ToListAsync(ct))
            .GroupBy(a => a.GoodsReceiptId).ToDictionary(g => g.Key, g => g.Sum(x => x.Amount));
        return suppliers.Select(s =>
        {
            var mine = receipts.Where(g => g.SupplierId == s.Id).ToList();
            var purchased = mine.Sum(g => g.TotalAmount);
            var paid = pays.Where(p => p.SupplierId == s.Id).Sum(p => p.Amount);
            var overdue = mine.Where(g => g.DueDate < asOf).Sum(g => g.TotalAmount - allocated.GetValueOrDefault(g.Id));
            return new SupplierDebtRow(s.Id, s.Code, s.Name, purchased, paid, purchased - paid, overdue, mine.Max(g => (DateTime?)g.ReceivedAt));
        }).Where(r => r.TotalPurchased != 0 || r.TotalPaid != 0).OrderByDescending(r => r.Balance).ToList();
    }

    public async Task<IReadOnlyList<LowStockRow>> GetLowStockAsync(CancellationToken ct = default)
    {
        if (IsSqlServer)
            return await db.Database.SqlQueryRaw<LowStockRow>(
                "SELECT ProductId, Sku, ProductName, TotalQuantity, ReorderLevel, Shortage FROM dbo.vw_LowStockProducts ORDER BY Shortage DESC")
                .ToListAsync(ct);

        var rows = await db.Products.AsNoTracking().Where(p => p.IsActive)
            .Select(p => new { p.Id, p.Sku, p.Name, p.ReorderLevel,
                Qty = db.StockItems.Where(s => s.ProductId == p.Id).Sum(s => (int?)s.Quantity) ?? 0 })
            .ToListAsync(ct);
        return rows.Where(r => r.Qty <= r.ReorderLevel)
            .Select(r => new LowStockRow(r.Id, r.Sku, r.Name, r.Qty, r.ReorderLevel, r.ReorderLevel - r.Qty))
            .OrderByDescending(r => r.Shortage).ToList();
    }

    public async Task<DashboardSummary> GetDashboardAsync(CancellationToken ct = default)
    {
        if (IsSqlServer)
            return (await db.Database.SqlQueryRaw<DashboardSummary>("EXEC dbo.sp_GetDashboardSummary").ToListAsync(ct)).Single();

        var valuation = await GetInventoryValuationAsync(null, ct);
        var debt = await GetSupplierDebtAsync(DateTime.UtcNow, ct);
        var monthStart = new DateTime(DateTime.UtcNow.Year, DateTime.UtcNow.Month, 1);
        var received = await db.GoodsReceipts.AsNoTracking().Where(g => g.ReceivedAt >= monthStart).Select(g => g.TotalAmount).ToListAsync(ct);
        return new DashboardSummary(
            await db.Products.CountAsync(p => p.IsActive, ct),
            await db.Suppliers.CountAsync(s => s.IsActive, ct),
            await db.Warehouses.CountAsync(w => w.IsActive, ct),
            await db.PurchaseOrders.CountAsync(p => p.Status == PurchaseOrderStatus.Submitted || p.Status == PurchaseOrderStatus.AwaitingFinalApproval, ct),
            (await GetLowStockAsync(ct)).Count,
            valuation.Sum(v => v.StockValue), debt.Sum(d => d.Balance), received.Sum());
    }
}
