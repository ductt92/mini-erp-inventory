using System.Text.Json;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Logging;
using MiniErp.Application.Common.Interfaces;

namespace MiniErp.Infrastructure.Caching;

/// <summary>
/// Cache trên Redis (IDistributedCache). Mỗi area có 1 "version"; key thật = area:v{version}:key.
/// Invalidate(area) chỉ cần tăng version → toàn bộ key cũ của area tự hết hiệu lực, không phải quét SCAN trên Redis.
/// Redis lỗi thì bỏ qua cache và đọc thẳng DB.
/// </summary>
public class DistributedCacheService(IDistributedCache cache, ILogger<DistributedCacheService> logger) : ICacheService
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<T> GetOrCreateAsync<T>(string area, string key, Func<Task<T>> factory, TimeSpan? ttl = null, CancellationToken ct = default)
    {
        string? fullKey = null;
        try
        {
            fullKey = $"mini-erp:{area}:v{await GetVersion(area, ct)}:{key}";
            var cached = await cache.GetStringAsync(fullKey, ct);
            if (cached != null) return JsonSerializer.Deserialize<T>(cached, Json)!;
        }
        catch (Exception ex) { logger.LogWarning(ex, "Đọc cache {Area}/{Key} lỗi, đọc thẳng DB", area, key); }

        var value = await factory();
        if (fullKey != null)
        {
            try
            {
                await cache.SetStringAsync(fullKey, JsonSerializer.Serialize(value, Json),
                    new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = ttl ?? TimeSpan.FromMinutes(10) }, ct);
            }
            catch (Exception ex) { logger.LogWarning(ex, "Ghi cache {Area}/{Key} lỗi", area, key); }
        }
        return value;
    }

    public async Task InvalidateAsync(string area, CancellationToken ct = default)
    {
        try
        {
            var next = (await GetVersion(area, ct) + 1).ToString();
            await cache.SetStringAsync(VersionKey(area), next, ct);
        }
        catch (Exception ex) { logger.LogWarning(ex, "Xoá cache {Area} lỗi", area); }
    }

    private async Task<long> GetVersion(string area, CancellationToken ct) =>
        long.TryParse(await cache.GetStringAsync(VersionKey(area), ct), out var v) ? v : 0;

    private static string VersionKey(string area) => $"mini-erp:{area}:version";
}
