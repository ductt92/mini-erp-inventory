using MiniErp.Domain.Common;
using MiniErp.Domain.Enums;

namespace MiniErp.Domain.Entities;

/// <summary>Tồn kho hiện tại của 1 sản phẩm tại 1 kho. RowVersion chống ghi đè khi nhiều người cùng xuất/nhập.</summary>
public class StockItem : BaseEntity
{
    public int WarehouseId { get; set; }
    public Warehouse? Warehouse { get; set; }
    public int ProductId { get; set; }
    public Product? Product { get; set; }
    public int Quantity { get; private set; }
    public byte[]? RowVersion { get; set; }

    public static StockItem Create(int warehouseId, int productId) =>
        new() { WarehouseId = warehouseId, ProductId = productId, Quantity = 0 };

    public void Increase(int quantity)
    {
        if (quantity <= 0) throw new DomainException("Số lượng nhập phải lớn hơn 0.");
        Quantity += quantity;
    }

    public void Decrease(int quantity)
    {
        if (quantity <= 0) throw new DomainException("Số lượng xuất phải lớn hơn 0.");
        if (quantity > Quantity)
            throw new DomainException($"Không đủ tồn kho: còn {Quantity}, yêu cầu {quantity}.");
        Quantity -= quantity;
    }
}

/// <summary>Sổ kho: mọi biến động tồn đều ghi 1 dòng (không sửa, không xoá).</summary>
public class StockTransaction : BaseEntity
{
    public int WarehouseId { get; set; }
    public Warehouse? Warehouse { get; set; }
    public int ProductId { get; set; }
    public Product? Product { get; set; }
    public StockTransactionType Type { get; set; }
    /// <summary>Số lượng có dấu: dương = vào kho, âm = ra kho.</summary>
    public int Quantity { get; set; }
    public int BalanceAfter { get; set; }
    /// <summary>Giá vốn đơn vị tại thời điểm ghi sổ (bình quân gia quyền, hoặc giá nhập với phiếu nhập).</summary>
    public decimal UnitCost { get; set; }
    /// <summary>Giá trị có dấu = Quantity × UnitCost.</summary>
    public decimal Value { get; set; }
    public string? ReferenceCode { get; set; }
    public string? Note { get; set; }
    public DateTime CreatedAt { get; set; }
    public string? CreatedBy { get; set; }
}
