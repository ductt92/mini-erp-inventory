namespace MiniErp.Infrastructure.Persistence;

/// <summary>
/// Bản 2 của stored procedure báo cáo (migration AccountingAndSales): công nợ NCC tính theo phiếu nhập (nhập nhiều đợt)
/// và phân bổ phiếu chi, quá hạn = phần chưa trả của từng phiếu nhập đã qua hạn. Down khôi phục bản 1.
/// </summary>
public static class ReportingSqlV2
{
    public const string Up = """
CREATE OR ALTER PROCEDURE dbo.sp_GetSupplierDebt
    @AsOf DATETIME2
AS
BEGIN
    SET NOCOUNT ON;
    WITH purchased AS (
        SELECT g.SupplierId, SUM(g.TotalAmount) AS TotalPurchased, MAX(g.ReceivedAt) AS LastReceiptDate
        FROM dbo.GoodsReceipts g
        WHERE g.ReceivedAt <= @AsOf
        GROUP BY g.SupplierId
    ), paid AS (
        SELECT SupplierId, SUM(Amount) AS TotalPaid
        FROM dbo.SupplierPayments WHERE PaidAt <= @AsOf GROUP BY SupplierId
    ), overdue AS (
        -- phần chưa trả (tính tới @AsOf) của các phiếu nhập đã quá hạn
        SELECT g.SupplierId, SUM(g.TotalAmount - ISNULL(a.Paid, 0)) AS OverdueAmount
        FROM dbo.GoodsReceipts g
        OUTER APPLY (
            SELECT SUM(pa.Amount) AS Paid
            FROM dbo.PaymentAllocations pa
            JOIN dbo.SupplierPayments p ON p.Id = pa.SupplierPaymentId
            WHERE pa.GoodsReceiptId = g.Id AND p.PaidAt <= @AsOf
        ) a
        WHERE g.ReceivedAt <= @AsOf AND g.DueDate < @AsOf
        GROUP BY g.SupplierId
    )
    SELECT s.Id AS SupplierId, s.Code AS SupplierCode, s.Name AS SupplierName,
           CAST(ISNULL(pu.TotalPurchased, 0) AS DECIMAL(18,2)) AS TotalPurchased,
           CAST(ISNULL(pa.TotalPaid, 0) AS DECIMAL(18,2)) AS TotalPaid,
           CAST(ISNULL(pu.TotalPurchased, 0) - ISNULL(pa.TotalPaid, 0) AS DECIMAL(18,2)) AS Balance,
           CAST(ISNULL(o.OverdueAmount, 0) AS DECIMAL(18,2)) AS OverdueAmount,
           pu.LastReceiptDate
    FROM dbo.Suppliers s
    LEFT JOIN purchased pu ON pu.SupplierId = s.Id
    LEFT JOIN paid pa ON pa.SupplierId = s.Id
    LEFT JOIN overdue o ON o.SupplierId = s.Id
    WHERE pu.SupplierId IS NOT NULL OR pa.SupplierId IS NOT NULL
    ORDER BY Balance DESC;
END
GO
CREATE OR ALTER PROCEDURE dbo.sp_GetDashboardSummary
AS
BEGIN
    SET NOCOUNT ON;
    DECLARE @Now DATETIME2 = SYSUTCDATETIME();
    DECLARE @MonthStart DATETIME2 = DATEFROMPARTS(YEAR(@Now), MONTH(@Now), 1);
    SELECT
        (SELECT COUNT(*) FROM dbo.Products WHERE IsActive = 1) AS ProductCount,
        (SELECT COUNT(*) FROM dbo.Suppliers WHERE IsActive = 1) AS SupplierCount,
        (SELECT COUNT(*) FROM dbo.Warehouses WHERE IsActive = 1) AS WarehouseCount,
        (SELECT COUNT(*) FROM dbo.PurchaseOrders WHERE Status IN (2, 8)) AS PendingApprovalCount,
        (SELECT COUNT(*) FROM dbo.vw_LowStockProducts) AS LowStockCount,
        CAST(ISNULL((SELECT SUM(si.Quantity * p.CostPrice) FROM dbo.StockItems si JOIN dbo.Products p ON p.Id = si.ProductId), 0) AS DECIMAL(18,2)) AS StockValue,
        CAST(ISNULL((SELECT SUM(TotalAmount - PaidAmount) FROM dbo.GoodsReceipts), 0) AS DECIMAL(18,2)) AS PayableBalance,
        CAST(ISNULL((SELECT SUM(TotalAmount) FROM dbo.GoodsReceipts WHERE ReceivedAt >= @MonthStart), 0) AS DECIMAL(18,2)) AS PurchasedThisMonth;
END
""";

    /// <summary>Quay về bản 1 (tính theo đơn mua Status = 5).</summary>
    public static string Down => ReportingSql.Up;
}
