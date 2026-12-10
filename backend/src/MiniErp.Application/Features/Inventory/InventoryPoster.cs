using MiniErp.Domain.Services;

namespace MiniErp.Application.Features.Inventory;

/// <summary>
/// Ghi biến động tồn kho: cập nhật StockItem + ghi 1 dòng sổ kho (StockTransaction) kèm giá vốn.
/// Nhập mua (có giá nhập) thì tính lại giá vốn bình quân gia quyền của sản phẩm trước khi cộng tồn;
/// các biến động khác ghi theo giá vốn bình quân hiện tại.
/// Luôn được gọi bên trong ExecuteInTransactionAsync để tồn kho, sổ kho và giá vốn không bao giờ lệch nhau.
/// </summary>
public class InventoryPoster(IAppDbContext db, ICurrentUser user, IDateTimeProvider clock)
{
    public async Task<StockTransaction> PostAsync(int warehouseId, int productId, int signedQuantity,
        StockTransactionType type, string? reference, string? note, CancellationToken ct, decimal? purchaseUnitCost = null)
    {
        var product = await db.Products.FirstOrDefaultAsync(p => p.Id == productId, ct) ?? throw new NotFoundException("Product", productId);
        var item = await db.StockItems.FirstOrDefaultAsync(s => s.WarehouseId == warehouseId && s.ProductId == productId, ct)
                   ?? db.StockItems.Local.FirstOrDefault(s => s.WarehouseId == warehouseId && s.ProductId == productId);
        if (item == null)
        {
            if (signedQuantity < 0) throw new DomainException("Sản phẩm chưa có tồn tại kho này.");
            item = StockItem.Create(warehouseId, productId);
            db.StockItems.Add(item);
        }

        decimal unitCost;
        if (purchaseUnitCost is { } cost && signedQuantity > 0)
        {
            var onHand = await OnHandAsync(productId, ct);
            product.CostPrice = CostCalculator.MovingAverage(onHand, product.CostPrice, signedQuantity, cost);
            unitCost = cost;
        }
        else unitCost = product.CostPrice;

        if (signedQuantity > 0) item.Increase(signedQuantity);
        else item.Decrease(-signedQuantity);

        var tx = new StockTransaction
        {
            WarehouseId = warehouseId, ProductId = productId, Type = type, Quantity = signedQuantity,
            BalanceAfter = item.Quantity, UnitCost = unitCost, Value = signedQuantity * unitCost,
            ReferenceCode = reference, Note = note, CreatedAt = clock.UtcNow, CreatedBy = user.UserName
        };
        db.StockTransactions.Add(tx);
        return tx;
    }

    /// <summary>Tồn toàn công ty, tính cả thay đổi chưa lưu trong cùng transaction.</summary>
    private async Task<int> OnHandAsync(int productId, CancellationToken ct)
    {
        var tracked = await db.StockItems.Where(s => s.ProductId == productId).ToListAsync(ct);
        var added = db.StockItems.Local.Where(s => s.ProductId == productId && !tracked.Contains(s));
        return tracked.Sum(s => s.Quantity) + added.Sum(s => s.Quantity);
    }
}
