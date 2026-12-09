namespace MiniErp.Application.Common.Exceptions;

public class NotFoundException(string entity, object key) : Exception($"{entity} '{key}' không tồn tại.");

/// <summary>Xung đột dữ liệu: trùng mã, xoá bản ghi đang được dùng, ...</summary>
public class ConflictException(string message) : Exception(message);

public class ForbiddenAccessException(string message = "Bạn không có quyền thực hiện thao tác này.") : Exception(message);
