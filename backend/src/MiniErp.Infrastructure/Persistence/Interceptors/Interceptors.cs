using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging;
using MiniErp.Application.Common.Interfaces;
using MiniErp.Application.Common.Models;
using MiniErp.Domain.Common;

namespace MiniErp.Infrastructure.Persistence.Interceptors;

/// <summary>Tự điền CreatedAt/By, UpdatedAt/By cho mọi AuditableEntity (giữ nguyên nếu đã gán sẵn, ví dụ khi seed dữ liệu lịch sử).</summary>
public class AuditableEntityInterceptor(ICurrentUser user, IDateTimeProvider clock) : SaveChangesInterceptor
{
    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData,
        InterceptionResult<int> result, CancellationToken ct = default)
    {
        if (eventData.Context != null)
        {
            foreach (var entry in eventData.Context.ChangeTracker.Entries<AuditableEntity>())
            {
                if (entry.State == EntityState.Added)
                {
                    if (entry.Entity.CreatedAt == default) entry.Entity.CreatedAt = clock.UtcNow;
                    entry.Entity.CreatedBy ??= user.UserName;
                }
                else if (entry.State == EntityState.Modified)
                {
                    entry.Entity.UpdatedAt = clock.UtcNow;
                    entry.Entity.UpdatedBy = user.UserName;
                }
            }
        }
        return base.SavingChangesAsync(eventData, result, ct);
    }
}

/// <summary>
/// Ghi nhật ký thay đổi (ai, lúc nào, sửa trường gì: cũ → mới) sang MongoDB sau khi SaveChanges thành công.
/// Lỗi ghi log không làm hỏng nghiệp vụ chính.
/// </summary>
public class AuditLogInterceptor(ICurrentUser user, IDateTimeProvider clock, IAuditLogService audit,
    ILogger<AuditLogInterceptor> logger) : SaveChangesInterceptor
{
    private static readonly HashSet<string> Masked = ["PasswordHash"];
    private static readonly HashSet<string> Skipped = ["RowVersion", "CreatedAt", "CreatedBy", "UpdatedAt", "UpdatedBy"];
    private readonly List<(EntityEntry Entry, string Action, Dictionary<string, string?> Changes)> _pending = [];

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData,
        InterceptionResult<int> result, CancellationToken ct = default)
    {
        if (eventData.Context != null)
        {
            foreach (var entry in eventData.Context.ChangeTracker.Entries<BaseEntity>())
            {
                if (entry.State is not (EntityState.Added or EntityState.Modified or EntityState.Deleted)) continue;
                var changes = new Dictionary<string, string?>();
                foreach (var p in entry.Properties)
                {
                    var name = p.Metadata.Name;
                    if (Skipped.Contains(name) || p.Metadata.IsPrimaryKey()) continue;
                    var value = Masked.Contains(name) ? "***" : Format(p.CurrentValue);
                    switch (entry.State)
                    {
                        case EntityState.Added: changes[name] = value; break;
                        case EntityState.Deleted: changes[name] = Masked.Contains(name) ? "***" : Format(p.OriginalValue); break;
                        case EntityState.Modified when p.IsModified && !Equals(p.OriginalValue, p.CurrentValue):
                            changes[name] = $"{(Masked.Contains(name) ? "***" : Format(p.OriginalValue))} → {value}"; break;
                    }
                }
                if (entry.State == EntityState.Modified && changes.Count == 0) continue;
                _pending.Add((entry, entry.State.ToString(), changes));
            }
        }
        return base.SavingChangesAsync(eventData, result, ct);
    }

    public override async ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData eventData, int result, CancellationToken ct = default)
    {
        if (_pending.Count > 0)
        {
            var entries = _pending.Select(p => new AuditLogEntry
            {
                Entity = p.Entry.Metadata.ClrType.Name,
                EntityId = p.Entry.Property("Id").CurrentValue?.ToString() ?? "",
                Action = p.Action,
                UserName = user.UserName,
                Timestamp = clock.UtcNow,
                Changes = p.Changes
            }).ToList();
            _pending.Clear();
            try { await audit.WriteManyAsync(entries, ct); }
            catch (Exception ex) { logger.LogWarning(ex, "Ghi audit log thất bại ({Count} bản ghi)", entries.Count); }
        }
        return await base.SavedChangesAsync(eventData, result, ct);
    }

    public override Task SaveChangesFailedAsync(DbContextErrorEventData eventData, CancellationToken ct = default)
    {
        _pending.Clear();
        return base.SaveChangesFailedAsync(eventData, ct);
    }

    private static string? Format(object? v) => v switch
    {
        null => null,
        DateTime d => d.ToString("O"),
        decimal m => m.ToString(System.Globalization.CultureInfo.InvariantCulture),
        _ => v.ToString()
    };
}
