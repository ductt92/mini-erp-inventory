using System.Collections.Concurrent;
using MiniErp.Application.Common.Interfaces;
using MiniErp.Application.Common.Models;
using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;
using MongoDB.Driver;

namespace MiniErp.Infrastructure.Audit;

public class MongoOptions
{
    public const string Section = "Mongo";
    public string? ConnectionString { get; set; }
    public string Database { get; set; } = "mini_erp";
}

internal class AuditDocument
{
    [BsonId, BsonRepresentation(BsonType.ObjectId)] public string? Id { get; set; }
    public string Entity { get; set; } = default!;
    public string EntityId { get; set; } = default!;
    public string Action { get; set; } = default!;
    public string? UserName { get; set; }
    public DateTime Timestamp { get; set; }
    public Dictionary<string, string?> Changes { get; set; } = new();
}

/// <summary>Audit log trên MongoDB: collection "audit_logs", có index + aggregation pipeline cho thống kê.</summary>
public class MongoAuditLogService : IAuditLogService
{
    private readonly IMongoCollection<AuditDocument> _col;

    public MongoAuditLogService(IMongoClient client, Microsoft.Extensions.Options.IOptions<MongoOptions> options)
    {
        _col = client.GetDatabase(options.Value.Database).GetCollection<AuditDocument>("audit_logs");
    }

    public async Task EnsureIndexesAsync(CancellationToken ct = default)
    {
        var keys = Builders<AuditDocument>.IndexKeys;
        await _col.Indexes.CreateManyAsync(new[]
        {
            new CreateIndexModel<AuditDocument>(keys.Descending(x => x.Timestamp)),
            new CreateIndexModel<AuditDocument>(keys.Ascending(x => x.Entity).Ascending(x => x.EntityId).Descending(x => x.Timestamp)),
            new CreateIndexModel<AuditDocument>(keys.Ascending(x => x.UserName).Descending(x => x.Timestamp)),
            // Tự xoá log cũ hơn 1 năm (TTL index).
            new CreateIndexModel<AuditDocument>(keys.Ascending(x => x.Timestamp),
                new CreateIndexOptions { ExpireAfter = TimeSpan.FromDays(365), Name = "ttl_timestamp" })
        }, ct);
    }

    public Task WriteManyAsync(IEnumerable<AuditLogEntry> entries, CancellationToken ct = default)
    {
        var docs = entries.Select(e => new AuditDocument
        {
            Entity = e.Entity, EntityId = e.EntityId, Action = e.Action, UserName = e.UserName,
            Timestamp = e.Timestamp, Changes = e.Changes
        }).ToList();
        return docs.Count == 0 ? Task.CompletedTask : _col.InsertManyAsync(docs, cancellationToken: ct);
    }

    public async Task<PagedResult<AuditLogEntry>> QueryAsync(AuditLogQuery q, CancellationToken ct = default)
    {
        var f = Builders<AuditDocument>.Filter;
        var filter = f.Empty;
        if (!string.IsNullOrEmpty(q.Entity)) filter &= f.Eq(x => x.Entity, q.Entity);
        if (!string.IsNullOrEmpty(q.EntityId)) filter &= f.Eq(x => x.EntityId, q.EntityId);
        if (!string.IsNullOrEmpty(q.UserName)) filter &= f.Eq(x => x.UserName, q.UserName);
        if (q.From.HasValue) filter &= f.Gte(x => x.Timestamp, q.From.Value);
        if (q.To.HasValue) filter &= f.Lt(x => x.Timestamp, q.To.Value.Date.AddDays(1));

        var page = Math.Max(1, q.Page);
        var size = Math.Clamp(q.PageSize, 1, 200);
        var total = await _col.CountDocumentsAsync(filter, cancellationToken: ct);
        var docs = await _col.Find(filter).SortByDescending(x => x.Timestamp).Skip((page - 1) * size).Limit(size).ToListAsync(ct);
        return new PagedResult<AuditLogEntry>(docs.Select(Map).ToList(), (int)total, page, size);
    }

    public async Task<AuditStats> GetStatsAsync(int days, CancellationToken ct = default)
    {
        var since = DateTime.UtcNow.AddDays(-days);
        var match = new BsonDocument("$match", new BsonDocument("Timestamp", new BsonDocument("$gte", since)));

        async Task<List<AuditStatItem>> GroupBy(string field)
        {
            var pipeline = new[]
            {
                match,
                new BsonDocument("$group", new BsonDocument { { "_id", "$" + field }, { "count", new BsonDocument("$sum", 1) } }),
                new BsonDocument("$sort", new BsonDocument("count", -1)),
                new BsonDocument("$limit", 20)
            };
            var rows = await _col.Aggregate<BsonDocument>(pipeline, cancellationToken: ct).ToListAsync(ct);
            return rows.Select(r => new AuditStatItem(r["_id"].IsBsonNull ? "(none)" : r["_id"].ToString()!, r["count"].ToInt64())).ToList();
        }

        var dailyPipeline = new[]
        {
            match,
            new BsonDocument("$group", new BsonDocument
            {
                { "_id", new BsonDocument("$dateToString", new BsonDocument { { "format", "%Y-%m-%d" }, { "date", "$Timestamp" } }) },
                { "count", new BsonDocument("$sum", 1) }
            }),
            new BsonDocument("$sort", new BsonDocument("_id", 1))
        };
        var daily = await _col.Aggregate<BsonDocument>(dailyPipeline, cancellationToken: ct).ToListAsync(ct);

        return new AuditStats(await GroupBy("Entity"), await GroupBy("Action"), await GroupBy("UserName"),
            daily.Select(r => new AuditDailyItem(r["_id"].AsString, r["count"].ToInt64())).ToList());
    }

    private static AuditLogEntry Map(AuditDocument d) => new()
    {
        Id = d.Id, Entity = d.Entity, EntityId = d.EntityId, Action = d.Action, UserName = d.UserName,
        Timestamp = d.Timestamp, Changes = d.Changes
    };
}

/// <summary>Dùng khi không cấu hình MongoDB (test / dev nhanh).</summary>
public class InMemoryAuditLogService : IAuditLogService
{
    private readonly ConcurrentQueue<AuditLogEntry> _items = new();

    public Task WriteManyAsync(IEnumerable<AuditLogEntry> entries, CancellationToken ct = default)
    {
        foreach (var e in entries) _items.Enqueue(e with { Id = Guid.NewGuid().ToString("N") });
        return Task.CompletedTask;
    }

    public Task<PagedResult<AuditLogEntry>> QueryAsync(AuditLogQuery q, CancellationToken ct = default)
    {
        var all = _items.Where(x => (q.Entity == null || x.Entity == q.Entity) && (q.EntityId == null || x.EntityId == q.EntityId)
                                    && (q.UserName == null || x.UserName == q.UserName))
            .OrderByDescending(x => x.Timestamp).ToList();
        var page = Math.Max(1, q.Page);
        var size = Math.Clamp(q.PageSize, 1, 200);
        return Task.FromResult(new PagedResult<AuditLogEntry>(all.Skip((page - 1) * size).Take(size).ToList(), all.Count, page, size));
    }

    public Task<AuditStats> GetStatsAsync(int days, CancellationToken ct = default)
    {
        var since = DateTime.UtcNow.AddDays(-days);
        var items = _items.Where(x => x.Timestamp >= since).ToList();
        List<AuditStatItem> By(Func<AuditLogEntry, string?> key) => items.GroupBy(x => key(x) ?? "(none)")
            .Select(g => new AuditStatItem(g.Key, g.Count())).OrderByDescending(x => x.Count).ToList();
        return Task.FromResult(new AuditStats(By(x => x.Entity), By(x => x.Action), By(x => x.UserName),
            items.GroupBy(x => x.Timestamp.ToString("yyyy-MM-dd")).OrderBy(g => g.Key).Select(g => new AuditDailyItem(g.Key, g.Count())).ToList()));
    }
}
