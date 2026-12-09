namespace MiniErp.Domain.Common;

/// <summary>Vi phạm quy tắc nghiệp vụ (ví dụ: duyệt đơn không ở trạng thái Submitted, xuất kho vượt tồn).</summary>
public class DomainException(string message) : Exception(message);
