using MiniErp.Domain.Common;

namespace MiniErp.Domain.Entities;

public class Category : AuditableEntity
{
    public string Code { get; set; } = default!;
    public string Name { get; set; } = default!;
    public string? Description { get; set; }
    public ICollection<Product> Products { get; set; } = new List<Product>();
}

public class Supplier : AuditableEntity
{
    public string Code { get; set; } = default!;
    public string Name { get; set; } = default!;
    public string? TaxCode { get; set; }
    public string? Phone { get; set; }
    public string? Email { get; set; }
    public string? Address { get; set; }
    /// <summary>Số ngày được nợ (dùng để tính công nợ quá hạn).</summary>
    public int PaymentTermDays { get; set; } = 30;
    public bool IsActive { get; set; } = true;
}

public class Warehouse : AuditableEntity
{
    public string Code { get; set; } = default!;
    public string Name { get; set; } = default!;
    public string? Address { get; set; }
    public bool IsActive { get; set; } = true;
}

public class Product : AuditableEntity
{
    public string Sku { get; set; } = default!;
    public string Name { get; set; } = default!;
    public int CategoryId { get; set; }
    public Category? Category { get; set; }
    public string Unit { get; set; } = "pcs";
    public decimal CostPrice { get; set; }
    public decimal SalePrice { get; set; }
    /// <summary>Ngưỡng tồn tối thiểu: tồn &lt;= ngưỡng thì cảnh báo hết hàng.</summary>
    public int ReorderLevel { get; set; }
    public bool IsActive { get; set; } = true;
}

public class AppUser : AuditableEntity
{
    public string Username { get; set; } = default!;
    public string PasswordHash { get; set; } = default!;
    public string FullName { get; set; } = default!;
    public string? Email { get; set; }
    public MiniErp.Domain.Enums.UserRole Role { get; set; }
    public bool IsActive { get; set; } = true;
}

/// <summary>Phiếu chi trả nhà cung cấp – dùng để tính công nợ phải trả.</summary>
public class SupplierPayment : AuditableEntity
{
    public string Code { get; set; } = default!;
    public int SupplierId { get; set; }
    public Supplier? Supplier { get; set; }
    public decimal Amount { get; set; }
    public DateTime PaidAt { get; set; }
    public string? Method { get; set; }
    public string? Note { get; set; }
}
