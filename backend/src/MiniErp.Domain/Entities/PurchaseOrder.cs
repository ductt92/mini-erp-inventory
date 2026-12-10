using MiniErp.Domain.Common;
using MiniErp.Domain.Enums;

namespace MiniErp.Domain.Entities;

/// <summary>
/// Đơn mua hàng với quy trình duyệt nhiều cấp và nhập kho nhiều đợt:
/// Draft --Submit--> Submitted --Approve--> Approved                         (đơn ≤ ngưỡng)
///                   Submitted --Approve--> AwaitingFinalApproval --Approve(Admin)--> Approved   (đơn &gt; ngưỡng)
/// Approved/PartiallyReceived --Receive(một phần)--> PartiallyReceived --Receive(phần còn lại)--> Received
/// PartiallyReceived --CloseShort--> Received (NCC không giao nốt, chốt đơn thiếu)
/// Submitted/AwaitingFinalApproval --Reject--> Rejected --Reopen--> Draft
/// Draft/Submitted/AwaitingFinalApproval/Approved --Cancel--> Cancelled
/// </summary>
public class PurchaseOrder : AuditableEntity
{
    /// <summary>Đơn có tổng tiền lớn hơn ngưỡng này cần thêm Admin duyệt cấp 2.</summary>
    public const decimal SecondApprovalThreshold = 50_000_000m;

    public string Code { get; set; } = default!;
    public int SupplierId { get; set; }
    public Supplier? Supplier { get; set; }
    public int WarehouseId { get; set; }
    public Warehouse? Warehouse { get; set; }
    public DateTime OrderDate { get; set; }
    public DateTime? ExpectedDate { get; set; }
    public PurchaseOrderStatus Status { get; private set; } = PurchaseOrderStatus.Draft;
    public decimal TotalAmount { get; private set; }
    public string? Note { get; set; }

    public string? SubmittedBy { get; private set; }
    public DateTime? SubmittedAt { get; private set; }
    public string? FirstApprovedBy { get; private set; }
    public DateTime? FirstApprovedAt { get; private set; }
    public string? ApprovedBy { get; private set; }
    public DateTime? ApprovedAt { get; private set; }
    public string? RejectReason { get; private set; }
    /// <summary>Người / lúc nhập đợt cuối.</summary>
    public string? ReceivedBy { get; private set; }
    public DateTime? ReceivedAt { get; private set; }
    public string? ShortCloseReason { get; private set; }

    public List<PurchaseOrderLine> Lines { get; private set; } = new();

    public bool IsEditable => Status == PurchaseOrderStatus.Draft;
    public bool RequiresSecondApproval => TotalAmount > SecondApprovalThreshold;
    public decimal ReceivedAmount => Lines.Sum(l => l.ReceivedQuantity * l.UnitPrice);

    public void SetLines(IEnumerable<PurchaseOrderLine> lines)
    {
        EnsureStatus("sửa", PurchaseOrderStatus.Draft);
        var list = lines.ToList();
        if (list.GroupBy(l => l.ProductId).Any(g => g.Count() > 1))
            throw new DomainException("Mỗi sản phẩm chỉ được xuất hiện 1 lần trong đơn.");
        Lines.Clear();
        Lines.AddRange(list);
        Recalculate();
    }

    public void Recalculate() => TotalAmount = Lines.Sum(l => l.LineTotal);

    public void Submit(string user, DateTime now)
    {
        EnsureStatus("gửi duyệt", PurchaseOrderStatus.Draft);
        if (Lines.Count == 0) throw new DomainException("Đơn phải có ít nhất 1 dòng hàng.");
        Status = PurchaseOrderStatus.Submitted;
        SubmittedBy = user;
        SubmittedAt = now;
        RejectReason = null;
        FirstApprovedBy = null;
        FirstApprovedAt = null;
    }

    /// <summary>
    /// Duyệt. Đơn vượt ngưỡng: lần duyệt đầu (Manager/Admin) chỉ là cấp 1, cần thêm 1 Admin khác duyệt cấp 2.
    /// Người gửi không được tự duyệt; người duyệt cấp 2 phải khác người duyệt cấp 1.
    /// </summary>
    public void Approve(string user, DateTime now, bool isAdmin = false)
    {
        EnsureStatus("duyệt", PurchaseOrderStatus.Submitted, PurchaseOrderStatus.AwaitingFinalApproval);
        if (Same(user, SubmittedBy))
            throw new DomainException("Người gửi duyệt không được tự duyệt đơn của mình.");

        if (Status == PurchaseOrderStatus.Submitted && RequiresSecondApproval)
        {
            Status = PurchaseOrderStatus.AwaitingFinalApproval;
            FirstApprovedBy = user;
            FirstApprovedAt = now;
            return;
        }
        if (Status == PurchaseOrderStatus.AwaitingFinalApproval)
        {
            if (!isAdmin)
                throw new DomainException($"Đơn trên {SecondApprovalThreshold:N0} ₫ cần Admin duyệt cấp 2.");
            if (Same(user, FirstApprovedBy))
                throw new DomainException("Người duyệt cấp 2 phải khác người đã duyệt cấp 1.");
        }
        Status = PurchaseOrderStatus.Approved;
        ApprovedBy = user;
        ApprovedAt = now;
    }

    public void Reject(string user, string reason, DateTime now)
    {
        EnsureStatus("từ chối", PurchaseOrderStatus.Submitted, PurchaseOrderStatus.AwaitingFinalApproval);
        if (string.IsNullOrWhiteSpace(reason)) throw new DomainException("Phải nhập lý do từ chối.");
        Status = PurchaseOrderStatus.Rejected;
        ApprovedBy = user;
        ApprovedAt = now;
        RejectReason = reason.Trim();
    }

    public void Reopen()
    {
        EnsureStatus("mở lại", PurchaseOrderStatus.Rejected);
        Status = PurchaseOrderStatus.Draft;
        ApprovedBy = null;
        ApprovedAt = null;
        FirstApprovedBy = null;
        FirstApprovedAt = null;
    }

    /// <summary>
    /// Nhập kho một đợt: mỗi dòng không được nhập vượt số còn thiếu. Trả về phiếu nhập (chưa có số phiếu);
    /// đơn chuyển sang Nhập một phần hoặc Đã nhập kho tuỳ còn thiếu hay không.
    /// </summary>
    public GoodsReceipt Receive(IReadOnlyDictionary<int, int> quantities, string user, DateTime now, int paymentTermDays, string? note = null)
    {
        EnsureStatus("nhập kho", PurchaseOrderStatus.Approved, PurchaseOrderStatus.PartiallyReceived);
        var picked = quantities.Where(kv => kv.Value != 0).ToList();
        if (picked.Count == 0) throw new DomainException("Phải nhập ít nhất 1 dòng hàng với số lượng lớn hơn 0.");

        var receipt = new GoodsReceipt
        {
            PurchaseOrderId = Id, SupplierId = SupplierId, WarehouseId = WarehouseId, ReceivedAt = now, ReceivedBy = user,
            DueDate = now.Date.AddDays(paymentTermDays), Note = note
        };
        foreach (var (productId, qty) in picked)
        {
            var line = Lines.FirstOrDefault(l => l.ProductId == productId)
                ?? throw new DomainException($"Sản phẩm #{productId} không có trong đơn {Code}.");
            if (qty < 0) throw new DomainException("Số lượng nhập phải lớn hơn 0.");
            if (qty > line.RemainingQuantity)
                throw new DomainException($"Dòng {line.Product?.Sku ?? "#" + productId}: còn thiếu {line.RemainingQuantity}, không nhập được {qty}.");
            line.ReceivedQuantity += qty;
            receipt.Lines.Add(new GoodsReceiptLine { ProductId = productId, Quantity = qty, UnitCost = line.UnitPrice });
        }
        receipt.TotalAmount = receipt.Lines.Sum(l => l.Quantity * l.UnitCost);

        Status = Lines.All(l => l.RemainingQuantity == 0) ? PurchaseOrderStatus.Received : PurchaseOrderStatus.PartiallyReceived;
        ReceivedBy = user;
        ReceivedAt = now;
        return receipt;
    }

    /// <summary>Nhập toàn bộ số còn thiếu của mọi dòng.</summary>
    public GoodsReceipt MarkReceived(string user, DateTime now, int paymentTermDays = 0) =>
        Receive(Lines.Where(l => l.RemainingQuantity > 0).ToDictionary(l => l.ProductId, l => l.RemainingQuantity), user, now, paymentTermDays);

    /// <summary>NCC không giao nốt: chốt đơn ở số đã nhận, phần thiếu không còn chờ nữa.</summary>
    public void CloseShort(string user, string reason, DateTime now)
    {
        EnsureStatus("chốt thiếu", PurchaseOrderStatus.PartiallyReceived);
        if (string.IsNullOrWhiteSpace(reason)) throw new DomainException("Phải nhập lý do chốt đơn thiếu.");
        Status = PurchaseOrderStatus.Received;
        ShortCloseReason = reason.Trim();
        ReceivedBy = user;
        ReceivedAt = now;
    }

    public void Cancel()
    {
        EnsureStatus("huỷ", PurchaseOrderStatus.Draft, PurchaseOrderStatus.Submitted, PurchaseOrderStatus.AwaitingFinalApproval, PurchaseOrderStatus.Approved);
        Status = PurchaseOrderStatus.Cancelled;
    }

    private static bool Same(string a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    private void EnsureStatus(string action, params PurchaseOrderStatus[] allowed)
    {
        if (!allowed.Contains(Status))
            throw new DomainException($"Không thể {action} đơn {Code} ở trạng thái {Status}.");
    }
}

public class PurchaseOrderLine : BaseEntity
{
    public int PurchaseOrderId { get; set; }
    public int ProductId { get; set; }
    public Product? Product { get; set; }
    public int Quantity { get; set; }
    public int ReceivedQuantity { get; set; }
    public decimal UnitPrice { get; set; }
    public decimal LineTotal => Quantity * UnitPrice;
    public int RemainingQuantity => Quantity - ReceivedQuantity;

    public static PurchaseOrderLine Create(int productId, int quantity, decimal unitPrice)
    {
        if (quantity <= 0) throw new DomainException("Số lượng phải lớn hơn 0.");
        if (unitPrice < 0) throw new DomainException("Đơn giá không được âm.");
        return new PurchaseOrderLine { ProductId = productId, Quantity = quantity, UnitPrice = unitPrice };
    }
}

/// <summary>Phiếu nhập kho: một đợt nhận hàng của đơn mua. Mỗi phiếu là một khoản nợ NCC có hạn thanh toán riêng.</summary>
public class GoodsReceipt : AuditableEntity
{
    public string Code { get; set; } = default!;
    public int PurchaseOrderId { get; set; }
    public PurchaseOrder? PurchaseOrder { get; set; }
    public int SupplierId { get; set; }
    public Supplier? Supplier { get; set; }
    public int WarehouseId { get; set; }
    public Warehouse? Warehouse { get; set; }
    public DateTime ReceivedAt { get; set; }
    public string? ReceivedBy { get; set; }
    public DateTime DueDate { get; set; }
    public decimal TotalAmount { get; set; }
    /// <summary>Đã được phiếu chi phân bổ vào.</summary>
    public decimal PaidAmount { get; private set; }
    public string? Note { get; set; }
    public List<GoodsReceiptLine> Lines { get; private set; } = new();

    public decimal OpenAmount => TotalAmount - PaidAmount;

    public void Allocate(decimal amount)
    {
        if (amount <= 0) throw new DomainException("Số tiền phân bổ phải lớn hơn 0.");
        if (amount > OpenAmount) throw new DomainException($"Phiếu nhập {Code} chỉ còn nợ {OpenAmount:N0} ₫, không phân bổ được {amount:N0} ₫.");
        PaidAmount += amount;
    }

    public void Unallocate(decimal amount)
    {
        if (amount <= 0 || amount > PaidAmount) throw new DomainException("Số tiền gỡ phân bổ không hợp lệ.");
        PaidAmount -= amount;
    }
}

public class GoodsReceiptLine : BaseEntity
{
    public int GoodsReceiptId { get; set; }
    public int ProductId { get; set; }
    public Product? Product { get; set; }
    public int Quantity { get; set; }
    public decimal UnitCost { get; set; }
}

/// <summary>Phần của một phiếu chi trả cho một phiếu nhập.</summary>
public class PaymentAllocation : BaseEntity
{
    public int SupplierPaymentId { get; set; }
    public int GoodsReceiptId { get; set; }
    public GoodsReceipt? GoodsReceipt { get; set; }
    public decimal Amount { get; set; }
}
