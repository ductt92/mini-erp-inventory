using MiniErp.Domain.Common;
using MiniErp.Domain.Enums;

namespace MiniErp.Domain.Entities;

/// <summary>
/// Đơn mua hàng với quy trình duyệt:
/// Draft --Submit--> Submitted --Approve--> Approved --Receive--> Received
///                   Submitted --Reject--> Rejected --Reopen--> Draft
/// Draft/Submitted/Approved --Cancel--> Cancelled
/// </summary>
public class PurchaseOrder : AuditableEntity
{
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
    public string? ApprovedBy { get; private set; }
    public DateTime? ApprovedAt { get; private set; }
    public string? RejectReason { get; private set; }
    public string? ReceivedBy { get; private set; }
    public DateTime? ReceivedAt { get; private set; }

    public List<PurchaseOrderLine> Lines { get; private set; } = new();

    public bool IsEditable => Status == PurchaseOrderStatus.Draft;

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
    }

    public void Approve(string user, DateTime now)
    {
        EnsureStatus("duyệt", PurchaseOrderStatus.Submitted);
        if (string.Equals(user, SubmittedBy, StringComparison.OrdinalIgnoreCase))
            throw new DomainException("Người gửi duyệt không được tự duyệt đơn của mình.");
        Status = PurchaseOrderStatus.Approved;
        ApprovedBy = user;
        ApprovedAt = now;
    }

    public void Reject(string user, string reason, DateTime now)
    {
        EnsureStatus("từ chối", PurchaseOrderStatus.Submitted);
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
    }

    public void MarkReceived(string user, DateTime now)
    {
        EnsureStatus("nhập kho", PurchaseOrderStatus.Approved);
        Status = PurchaseOrderStatus.Received;
        ReceivedBy = user;
        ReceivedAt = now;
    }

    public void Cancel()
    {
        EnsureStatus("huỷ", PurchaseOrderStatus.Draft, PurchaseOrderStatus.Submitted, PurchaseOrderStatus.Approved);
        Status = PurchaseOrderStatus.Cancelled;
    }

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
    public decimal UnitPrice { get; set; }
    public decimal LineTotal => Quantity * UnitPrice;

    public static PurchaseOrderLine Create(int productId, int quantity, decimal unitPrice)
    {
        if (quantity <= 0) throw new DomainException("Số lượng phải lớn hơn 0.");
        if (unitPrice < 0) throw new DomainException("Đơn giá không được âm.");
        return new PurchaseOrderLine { ProductId = productId, Quantity = quantity, UnitPrice = unitPrice };
    }
}
