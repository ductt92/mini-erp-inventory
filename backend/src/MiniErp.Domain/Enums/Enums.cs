namespace MiniErp.Domain.Enums;

public enum UserRole
{
    Admin = 1,
    Manager = 2,
    Staff = 3,
    Warehouse = 4
}

/// <summary>
/// Vòng đời đơn mua hàng: Draft → Submitted → (AwaitingFinalApproval) → Approved → PartiallyReceived → Received
/// (hoặc Rejected / Cancelled). Giá trị số giữ nguyên vì stored procedure so sánh theo số.
/// </summary>
public enum PurchaseOrderStatus
{
    Draft = 1,
    Submitted = 2,
    Approved = 3,
    Rejected = 4,
    Received = 5,
    Cancelled = 6,
    PartiallyReceived = 7,
    /// <summary>Đơn vượt ngưỡng đã qua duyệt cấp 1, chờ Admin duyệt cấp 2.</summary>
    AwaitingFinalApproval = 8
}

public enum StockTransactionType
{
    PurchaseReceipt = 1,
    Issue = 2,
    TransferIn = 3,
    TransferOut = 4,
    AdjustIncrease = 5,
    AdjustDecrease = 6,
    SalesDelivery = 7
}

/// <summary>Đơn bán: Draft → Confirmed → Delivered; vi phạm chính sách (dưới giá vốn, vượt hạn mức) thì qua PendingApproval.</summary>
public enum SalesOrderStatus
{
    Draft = 1,
    PendingApproval = 2,
    Confirmed = 3,
    Delivered = 4,
    Cancelled = 5
}

/// <summary>Loại quy tắc giá (giống các tab giá của ACF).</summary>
public enum PriceRuleKind
{
    /// <summary>Giá ưu tiên KH: giá cố định của 1 khách cho 1 sản phẩm, thay cho giá theo mức P.</summary>
    CustomerPrice = 1,
    /// <summary>Giá hợp đồng: giá riêng có thời hạn của 1 khách, theo sản phẩm hoặc cả danh mục.</summary>
    Contract = 2,
    /// <summary>Khuyến mại: áp cho mọi khách (hoặc 1 khách) trong khoảng thời gian.</summary>
    Promotion = 3
}

public enum CustomerFeeKind
{
    PerOrder = 1,
    PercentOfSubtotal = 2
}

public enum AccountType
{
    Asset = 1,
    Liability = 2,
    Equity = 3,
    Revenue = 4,
    Expense = 5
}

/// <summary>Chứng từ gốc sinh ra bút toán.</summary>
public enum JournalSource
{
    Manual = 0,
    GoodsReceipt = 1,
    SupplierPayment = 2,
    SalesDelivery = 3,
    CustomerReceipt = 4,
    StockIssue = 5,
    StockAdjust = 6,
    Opening = 7
}
