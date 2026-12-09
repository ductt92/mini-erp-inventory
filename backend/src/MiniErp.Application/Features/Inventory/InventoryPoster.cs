namespace MiniErp.Application.Features.Inventory;

/// <summary>
/// Ghi biến động tồn kho: cập nhật StockItem + ghi 1 dòng sổ kho (StockTransaction).
/// Luôn được gọi bên trong ExecuteInTransactionAsync để tồn kho và sổ kho không bao giờ lệch nhau.
/// </summary>
public class InventoryPoster(IAppDbContext db, ICurrentUser user, IDateTimeProvider clock)
{
    public async Task<StockTransaction> PostAsync(int warehouseId, int productId, int signedQuantity,
        StockTransactionType type, string? reference, string? note, CancellationToken ct)
    {
        var item = await db.StockItems.FirstOrDefaultAsync(s => s.WarehouseId == warehouseId && s.ProductId == productId, ct);
        if (item == null)
        {
            if (signedQuantity < 0) throw new DomainException("Sản phẩm chưa có tồn tại kho này.");
            item = StockItem.Create(warehouseId, productId);
            db.StockItems.Add(item);
        }

        if (signedQuantity > 0) item.Increase(signedQuantity);
        else item.Decrease(-signedQuantity);

        var tx = new StockTransaction
        {
            WarehouseId = warehouseId, ProductId = productId, Type = type, Quantity = signedQuantity,
            BalanceAfter = item.Quantity, ReferenceCode = reference, Note = note,
            CreatedAt = clock.UtcNow, CreatedBy = user.UserName
        };
        db.StockTransactions.Add(tx);
        return tx;
    }
}
