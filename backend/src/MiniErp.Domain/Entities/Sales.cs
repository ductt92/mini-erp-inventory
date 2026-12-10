using MiniErp.Domain.Common;
using MiniErp.Domain.Enums;

namespace MiniErp.Domain.Entities;

public class Customer : AuditableEntity
{
    public string Code { get; set; } = default!;
    public string Name { get; set; } = default!;
    public string? TaxCode { get; set; }
    public string? Phone { get; set; }
    public string? Email { get; set; }
    public string? Address { get; set; }
    /// <summary>Mức giá P áp cho khách (null = giá niêm yết).</summary>
    public int? PriceLevelId { get; set; }
    public PriceLevel? PriceLevel { get; set; }
    public int PaymentTermDays { get; set; } = 30;
    /// <summary>Hạn mức công nợ; 0 = không giới hạn.</summary>
    public decimal CreditLimit { get; set; }
    public bool IsActive { get; set; } = true;
}

/// <summary>Mức giá P: chiết khấu % trên giá niêm yết, gán cho từng khách.</summary>
public class PriceLevel : AuditableEntity
{
    public string Code { get; set; } = default!;
    public string Name { get; set; } = default!;
    public decimal DiscountPercent { get; set; }
    public string? Description { get; set; }
}

/// <summary>
/// Quy tắc giá: giá ưu tiên KH, giá hợp đồng, khuyến mại. Áp theo sản phẩm (ưu tiên) hoặc cả danh mục,
/// có thể có số lượng tối thiểu và thời hạn hiệu lực. Giá = FixedPrice, hoặc giá niêm yết − DiscountPercent.
/// </summary>
public class PriceRule : AuditableEntity
{
    public PriceRuleKind Kind { get; set; }
    public string? Name { get; set; }
    public int? CustomerId { get; set; }
    public Customer? Customer { get; set; }
    public int? ProductId { get; set; }
    public Product? Product { get; set; }
    public int? CategoryId { get; set; }
    public Category? Category { get; set; }
    public decimal? FixedPrice { get; set; }
    public decimal? DiscountPercent { get; set; }
    public int MinQuantity { get; set; } = 1;
    public DateTime? ValidFrom { get; set; }
    public DateTime? ValidTo { get; set; }
    public bool IsActive { get; set; } = true;

    public bool IsValidOn(DateTime date) =>
        IsActive && (ValidFrom == null || ValidFrom.Value.Date <= date.Date) && (ValidTo == null || ValidTo.Value.Date >= date.Date);

    /// <summary>Kiểm tra cấu hình hợp lệ trước khi lưu.</summary>
    public void Validate()
    {
        if (FixedPrice == null && DiscountPercent == null) throw new DomainException("Phải nhập giá cố định hoặc % chiết khấu.");
        if (FixedPrice != null && DiscountPercent != null) throw new DomainException("Chỉ nhập một trong hai: giá cố định hoặc % chiết khấu.");
        if (FixedPrice < 0) throw new DomainException("Giá không được âm.");
        if (DiscountPercent is < 0 or >= 100) throw new DomainException("% chiết khấu phải từ 0 tới dưới 100.");
        if (ProductId == null && CategoryId == null) throw new DomainException("Phải chọn sản phẩm hoặc danh mục.");
        if (ValidFrom != null && ValidTo != null && ValidTo < ValidFrom) throw new DomainException("Ngày hết hạn phải sau ngày bắt đầu.");
        if (MinQuantity < 1) throw new DomainException("Số lượng tối thiểu phải từ 1.");
        switch (Kind)
        {
            case PriceRuleKind.CustomerPrice when CustomerId == null || ProductId == null || FixedPrice == null:
                throw new DomainException("Giá ưu tiên KH cần khách, sản phẩm và giá cố định.");
            case PriceRuleKind.Contract when CustomerId == null:
                throw new DomainException("Giá hợp đồng phải gắn với một khách hàng.");
        }
    }
}

/// <summary>Phí cố định theo đơn (phí giao hàng, phí xử lý...). CustomerId null = áp cho mọi khách; phí riêng cùng tên của khách sẽ thay phí chung.</summary>
public class CustomerFee : AuditableEntity
{
    public int? CustomerId { get; set; }
    public Customer? Customer { get; set; }
    public string Name { get; set; } = default!;
    public CustomerFeeKind Kind { get; set; } = CustomerFeeKind.PerOrder;
    public decimal Value { get; set; }
    /// <summary>Miễn phí khi tiền hàng từ mức này trở lên.</summary>
    public decimal? WaiveFromSubtotal { get; set; }
    public DateTime? ValidFrom { get; set; }
    public DateTime? ValidTo { get; set; }
    public bool IsActive { get; set; } = true;

    public bool IsValidOn(DateTime date) =>
        IsActive && (ValidFrom == null || ValidFrom.Value.Date <= date.Date) && (ValidTo == null || ValidTo.Value.Date >= date.Date);
}

/// <summary>
/// Đơn bán hàng: Draft --Confirm--> Confirmed (hoặc PendingApproval khi bán dưới giá vốn / vượt hạn mức / sửa giá thấp hơn chính sách)
/// PendingApproval --Approve--> Confirmed, --Reject--> Draft. Confirmed --Deliver--> Delivered (xuất kho, ghi giá vốn, sinh công nợ phải thu).
/// </summary>
public class SalesOrder : AuditableEntity
{
    public const decimal FeeVatRate = 10m;

    public string Code { get; set; } = default!;
    public int CustomerId { get; set; }
    public Customer? Customer { get; set; }
    public int WarehouseId { get; set; }
    public Warehouse? Warehouse { get; set; }
    public DateTime OrderDate { get; set; }
    public SalesOrderStatus Status { get; private set; } = SalesOrderStatus.Draft;
    public decimal Subtotal { get; private set; }
    public decimal FeeAmount { get; private set; }
    public decimal VatAmount { get; private set; }
    public decimal TotalAmount { get; private set; }
    public decimal CostAmount { get; private set; }
    public decimal PaidAmount { get; private set; }
    public DateTime? DueDate { get; private set; }
    public string? Note { get; set; }
    public string? ApprovalReason { get; private set; }
    public string? RejectReason { get; private set; }
    public string? ConfirmedBy { get; private set; }
    public DateTime? ConfirmedAt { get; private set; }
    public string? ApprovedBy { get; private set; }
    public DateTime? ApprovedAt { get; private set; }
    public string? DeliveredBy { get; private set; }
    public DateTime? DeliveredAt { get; private set; }
    public List<SalesOrderLine> Lines { get; private set; } = new();
    public List<SalesOrderFee> Fees { get; private set; } = new();

    public decimal OpenAmount => Status == SalesOrderStatus.Delivered ? TotalAmount - PaidAmount : 0;
    public decimal GrossProfit => Subtotal + FeeAmount - CostAmount;

    public void SetContent(IEnumerable<SalesOrderLine> lines, IEnumerable<SalesOrderFee> fees)
    {
        EnsureStatus("sửa", SalesOrderStatus.Draft);
        var list = lines.ToList();
        if (list.GroupBy(l => l.ProductId).Any(g => g.Count() > 1))
            throw new DomainException("Mỗi sản phẩm chỉ được xuất hiện 1 lần trong đơn.");
        Lines.Clear(); Lines.AddRange(list);
        Fees.Clear(); Fees.AddRange(fees.Where(f => f.Amount > 0));
        Subtotal = Lines.Sum(l => l.LineTotal);
        FeeAmount = Fees.Sum(f => f.Amount);
        VatAmount = Lines.Sum(l => l.VatAmount) + Math.Round(FeeAmount * FeeVatRate / 100m, 0);
        TotalAmount = Subtotal + FeeAmount + VatAmount;
    }

    /// <summary>Xác nhận đơn. Có vi phạm chính sách (do tầng ứng dụng kiểm tra) thì chuyển chờ quản lý duyệt.</summary>
    public void Confirm(string user, DateTime now, IReadOnlyCollection<string> policyIssues)
    {
        EnsureStatus("xác nhận", SalesOrderStatus.Draft);
        if (Lines.Count == 0) throw new DomainException("Đơn phải có ít nhất 1 dòng hàng.");
        ConfirmedBy = user;
        ConfirmedAt = now;
        RejectReason = null;
        if (policyIssues.Count > 0)
        {
            Status = SalesOrderStatus.PendingApproval;
            ApprovalReason = string.Join("; ", policyIssues);
        }
        else
        {
            Status = SalesOrderStatus.Confirmed;
            ApprovalReason = null;
        }
    }

    public void Approve(string user, DateTime now)
    {
        EnsureStatus("duyệt", SalesOrderStatus.PendingApproval);
        if (string.Equals(user, ConfirmedBy, StringComparison.OrdinalIgnoreCase))
            throw new DomainException("Người lập đơn không được tự duyệt ngoại lệ của mình.");
        Status = SalesOrderStatus.Confirmed;
        ApprovedBy = user;
        ApprovedAt = now;
    }

    public void Reject(string user, string reason, DateTime now)
    {
        EnsureStatus("từ chối", SalesOrderStatus.PendingApproval);
        if (string.IsNullOrWhiteSpace(reason)) throw new DomainException("Phải nhập lý do từ chối.");
        Status = SalesOrderStatus.Draft;
        RejectReason = reason.Trim();
        ApprovedBy = user;
        ApprovedAt = now;
    }

    /// <summary>Giao hàng: ghi giá vốn bình quân tại thời điểm xuất cho từng dòng và hạn thanh toán.</summary>
    public void Deliver(string user, DateTime now, int paymentTermDays, IReadOnlyDictionary<int, decimal> unitCostByProduct)
    {
        EnsureStatus("giao hàng", SalesOrderStatus.Confirmed);
        foreach (var l in Lines)
            l.UnitCost = unitCostByProduct.TryGetValue(l.ProductId, out var c) ? c : throw new DomainException($"Thiếu giá vốn sản phẩm #{l.ProductId}.");
        CostAmount = Lines.Sum(l => l.CostTotal);
        Status = SalesOrderStatus.Delivered;
        DeliveredBy = user;
        DeliveredAt = now;
        DueDate = now.Date.AddDays(paymentTermDays);
    }

    public void Cancel()
    {
        EnsureStatus("huỷ", SalesOrderStatus.Draft, SalesOrderStatus.PendingApproval, SalesOrderStatus.Confirmed);
        Status = SalesOrderStatus.Cancelled;
    }

    public void Allocate(decimal amount)
    {
        if (Status != SalesOrderStatus.Delivered) throw new DomainException($"Đơn {Code} chưa giao nên chưa phát sinh công nợ.");
        if (amount <= 0) throw new DomainException("Số tiền phân bổ phải lớn hơn 0.");
        if (amount > OpenAmount) throw new DomainException($"Đơn {Code} chỉ còn phải thu {OpenAmount:N0} ₫, không phân bổ được {amount:N0} ₫.");
        PaidAmount += amount;
    }

    public void Unallocate(decimal amount)
    {
        if (amount <= 0 || amount > PaidAmount) throw new DomainException("Số tiền gỡ phân bổ không hợp lệ.");
        PaidAmount -= amount;
    }

    private void EnsureStatus(string action, params SalesOrderStatus[] allowed)
    {
        if (!allowed.Contains(Status))
            throw new DomainException($"Không thể {action} đơn {Code} ở trạng thái {Status}.");
    }
}

public class SalesOrderLine : BaseEntity
{
    public int SalesOrderId { get; set; }
    public int ProductId { get; set; }
    public Product? Product { get; set; }
    public int Quantity { get; set; }
    /// <summary>Giá niêm yết lúc lập đơn.</summary>
    public decimal ListPrice { get; set; }
    /// <summary>Giá theo chính sách (bộ tính giá) lúc lập đơn.</summary>
    public decimal PolicyPrice { get; set; }
    /// <summary>Giá bán thực tế (= giá chính sách, trừ khi sửa tay).</summary>
    public decimal UnitPrice { get; set; }
    public int VatRate { get; set; }
    /// <summary>Diễn giải các bước tính giá.</summary>
    public string? PricingNote { get; set; }
    /// <summary>Giá vốn bình quân lúc xuất kho.</summary>
    public decimal UnitCost { get; set; }

    public decimal LineTotal => Quantity * UnitPrice;
    public decimal VatAmount => Math.Round(LineTotal * VatRate / 100m, 0);
    public decimal CostTotal => Quantity * UnitCost;

    public static SalesOrderLine Create(int productId, int quantity, decimal listPrice, decimal policyPrice, decimal unitPrice, int vatRate, string? note)
    {
        if (quantity <= 0) throw new DomainException("Số lượng phải lớn hơn 0.");
        if (unitPrice < 0) throw new DomainException("Đơn giá không được âm.");
        return new SalesOrderLine { ProductId = productId, Quantity = quantity, ListPrice = listPrice, PolicyPrice = policyPrice,
            UnitPrice = unitPrice, VatRate = vatRate, PricingNote = note };
    }
}

public class SalesOrderFee : BaseEntity
{
    public int SalesOrderId { get; set; }
    public string Name { get; set; } = default!;
    public decimal Amount { get; set; }
    public string? Note { get; set; }
}

/// <summary>Phiếu thu tiền khách hàng, phân bổ vào các đơn đã giao.</summary>
public class CustomerReceipt : AuditableEntity
{
    public string Code { get; set; } = default!;
    public int CustomerId { get; set; }
    public Customer? Customer { get; set; }
    public decimal Amount { get; set; }
    public DateTime ReceivedAt { get; set; }
    public string? Method { get; set; }
    public string? Note { get; set; }
    public List<ReceiptAllocation> Allocations { get; private set; } = new();
}

public class ReceiptAllocation : BaseEntity
{
    public int CustomerReceiptId { get; set; }
    public int SalesOrderId { get; set; }
    public SalesOrder? SalesOrder { get; set; }
    public decimal Amount { get; set; }
}
