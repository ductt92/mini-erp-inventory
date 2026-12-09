namespace MiniErp.Infrastructure.Persistence;

/// <summary>Function / view / stored procedure cho báo cáo. Được tạo bởi migration AddReportingObjects.</summary>
public static class ReportingSql
{
    public const string Up = """
CREATE OR ALTER FUNCTION dbo.fn_GetStockQuantity (@ProductId INT, @WarehouseId INT = NULL)
RETURNS INT
AS
BEGIN
    RETURN ISNULL((SELECT SUM(Quantity) FROM dbo.StockItems
                   WHERE ProductId = @ProductId AND (@WarehouseId IS NULL OR WarehouseId = @WarehouseId)), 0);
END
GO
CREATE OR ALTER VIEW dbo.vw_LowStockProducts
AS
SELECT p.Id AS ProductId, p.Sku, p.Name AS ProductName,
       ISNULL(s.TotalQuantity, 0) AS TotalQuantity, p.ReorderLevel,
       p.ReorderLevel - ISNULL(s.TotalQuantity, 0) AS Shortage
FROM dbo.Products p
LEFT JOIN (SELECT ProductId, SUM(Quantity) AS TotalQuantity FROM dbo.StockItems GROUP BY ProductId) s ON s.ProductId = p.Id
WHERE p.IsActive = 1 AND ISNULL(s.TotalQuantity, 0) <= p.ReorderLevel;
GO
CREATE OR ALTER PROCEDURE dbo.sp_GetInventoryValuation
    @WarehouseId INT = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SELECT si.WarehouseId, w.Name AS WarehouseName, si.ProductId, p.Sku, p.Name AS ProductName,
           c.Name AS CategoryName, si.Quantity, p.CostPrice,
           CAST(si.Quantity * p.CostPrice AS DECIMAL(18,2)) AS StockValue,
           p.ReorderLevel, CAST(CASE WHEN si.Quantity <= p.ReorderLevel THEN 1 ELSE 0 END AS BIT) AS IsLowStock
    FROM dbo.StockItems si
    JOIN dbo.Products p ON p.Id = si.ProductId
    JOIN dbo.Categories c ON c.Id = p.CategoryId
    JOIN dbo.Warehouses w ON w.Id = si.WarehouseId
    WHERE @WarehouseId IS NULL OR si.WarehouseId = @WarehouseId
    ORDER BY w.Name, p.Sku;
END
GO
CREATE OR ALTER PROCEDURE dbo.sp_GetSupplierDebt
    @AsOf DATETIME2
AS
BEGIN
    SET NOCOUNT ON;
    -- Công nợ phải trả = tổng giá trị đơn đã nhập kho - tổng đã chi; quá hạn = phần đến hạn (ReceivedAt + PaymentTermDays) chưa trả.
    WITH purchased AS (
        SELECT po.SupplierId,
               SUM(po.TotalAmount) AS TotalPurchased,
               SUM(CASE WHEN DATEADD(DAY, s.PaymentTermDays, po.ReceivedAt) < @AsOf THEN po.TotalAmount ELSE 0 END) AS DueAmount,
               MAX(po.ReceivedAt) AS LastReceiptDate
        FROM dbo.PurchaseOrders po
        JOIN dbo.Suppliers s ON s.Id = po.SupplierId
        WHERE po.Status = 5 AND po.ReceivedAt <= @AsOf
        GROUP BY po.SupplierId
    ), paid AS (
        SELECT SupplierId, SUM(Amount) AS TotalPaid
        FROM dbo.SupplierPayments WHERE PaidAt <= @AsOf GROUP BY SupplierId
    )
    SELECT s.Id AS SupplierId, s.Code AS SupplierCode, s.Name AS SupplierName,
           CAST(ISNULL(pu.TotalPurchased, 0) AS DECIMAL(18,2)) AS TotalPurchased,
           CAST(ISNULL(pa.TotalPaid, 0) AS DECIMAL(18,2)) AS TotalPaid,
           CAST(ISNULL(pu.TotalPurchased, 0) - ISNULL(pa.TotalPaid, 0) AS DECIMAL(18,2)) AS Balance,
           CAST(CASE WHEN ISNULL(pu.DueAmount, 0) - ISNULL(pa.TotalPaid, 0) > 0
                     THEN ISNULL(pu.DueAmount, 0) - ISNULL(pa.TotalPaid, 0) ELSE 0 END AS DECIMAL(18,2)) AS OverdueAmount,
           pu.LastReceiptDate
    FROM dbo.Suppliers s
    LEFT JOIN purchased pu ON pu.SupplierId = s.Id
    LEFT JOIN paid pa ON pa.SupplierId = s.Id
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
        (SELECT COUNT(*) FROM dbo.PurchaseOrders WHERE Status = 2) AS PendingApprovalCount,
        (SELECT COUNT(*) FROM dbo.vw_LowStockProducts) AS LowStockCount,
        CAST(ISNULL((SELECT SUM(si.Quantity * p.CostPrice) FROM dbo.StockItems si JOIN dbo.Products p ON p.Id = si.ProductId), 0) AS DECIMAL(18,2)) AS StockValue,
        CAST(ISNULL((SELECT SUM(TotalAmount) FROM dbo.PurchaseOrders WHERE Status = 5), 0)
             - ISNULL((SELECT SUM(Amount) FROM dbo.SupplierPayments), 0) AS DECIMAL(18,2)) AS PayableBalance,
        CAST(ISNULL((SELECT SUM(TotalAmount) FROM dbo.PurchaseOrders WHERE Status = 5 AND ReceivedAt >= @MonthStart), 0) AS DECIMAL(18,2)) AS PurchasedThisMonth;
END
""";

    public const string Down = """
DROP PROCEDURE IF EXISTS dbo.sp_GetDashboardSummary;
GO
DROP PROCEDURE IF EXISTS dbo.sp_GetSupplierDebt;
GO
DROP PROCEDURE IF EXISTS dbo.sp_GetInventoryValuation;
GO
DROP VIEW IF EXISTS dbo.vw_LowStockProducts;
GO
DROP FUNCTION IF EXISTS dbo.fn_GetStockQuantity;
""";

    /// <summary>EF migrationBuilder.Sql không hiểu "GO" nên tách thành từng batch.</summary>
    public static IEnumerable<string> Batches(string script) =>
        System.Text.RegularExpressions.Regex.Split(script, @"^\s*GO\s*$", System.Text.RegularExpressions.RegexOptions.Multiline)
            .Select(s => s.Trim()).Where(s => s.Length > 0);
}
