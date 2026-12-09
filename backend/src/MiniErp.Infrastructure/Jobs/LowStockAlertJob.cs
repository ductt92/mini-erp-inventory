using Microsoft.Extensions.Logging;
using MiniErp.Application.Common.Interfaces;
using MiniErp.Application.Common.Models;

namespace MiniErp.Infrastructure.Jobs;

/// <summary>Hangfire recurring job (mỗi sáng 7h): quét sản phẩm dưới ngưỡng tồn và ghi cảnh báo vào audit log (MongoDB).</summary>
public class LowStockAlertJob(IReportService reports, IAuditLogService audit, IDateTimeProvider clock, ILogger<LowStockAlertJob> logger)
{
    public async Task<int> RunAsync()
    {
        var rows = await reports.GetLowStockAsync();
        if (rows.Count > 0)
        {
            await audit.WriteManyAsync(rows.Select(r => new AuditLogEntry
            {
                Entity = "Product", EntityId = r.ProductId.ToString(), Action = "LowStockAlert", UserName = "hangfire",
                Timestamp = clock.UtcNow,
                Changes = new() { ["Sku"] = r.Sku, ["TotalQuantity"] = r.TotalQuantity.ToString(), ["ReorderLevel"] = r.ReorderLevel.ToString() }
            }));
        }
        logger.LogInformation("LowStockAlertJob: {Count} sản phẩm dưới ngưỡng tồn", rows.Count);
        return rows.Count;
    }
}
