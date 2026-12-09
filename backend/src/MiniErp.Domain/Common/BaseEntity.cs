namespace MiniErp.Domain.Common;

public abstract class BaseEntity
{
    public int Id { get; set; }
}

/// <summary>Entity có thông tin người tạo / sửa, được điền tự động bởi EF interceptor.</summary>
public abstract class AuditableEntity : BaseEntity
{
    public DateTime CreatedAt { get; set; }
    public string? CreatedBy { get; set; }
    public DateTime? UpdatedAt { get; set; }
    public string? UpdatedBy { get; set; }
}
