namespace MiniErp.Domain.Enums;

public enum UserRole
{
    Admin = 1,
    Manager = 2,
    Staff = 3,
    Warehouse = 4
}

/// <summary>Vòng đời đơn mua hàng: Draft → Submitted → Approved → Received (hoặc Rejected / Cancelled).</summary>
public enum PurchaseOrderStatus
{
    Draft = 1,
    Submitted = 2,
    Approved = 3,
    Rejected = 4,
    Received = 5,
    Cancelled = 6
}

public enum StockTransactionType
{
    PurchaseReceipt = 1,
    Issue = 2,
    TransferIn = 3,
    TransferOut = 4,
    AdjustIncrease = 5,
    AdjustDecrease = 6
}
