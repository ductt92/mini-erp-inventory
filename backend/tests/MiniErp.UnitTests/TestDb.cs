using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using MiniErp.Application.Common.Interfaces;
using MiniErp.Domain.Entities;
using MiniErp.Domain.Enums;
using MiniErp.Infrastructure.Persistence;

namespace MiniErp.UnitTests;

/// <summary>SQLite in-memory: chạy được transaction, unique index, check constraint như DB thật.</summary>
public sealed class TestDb : IDisposable
{
    private readonly SqliteConnection _conn = new("DataSource=:memory:");
    public AppDbContext Db { get; }

    public TestDb()
    {
        _conn.Open();
        Db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_conn).Options);
        Db.Database.EnsureCreated();
    }

    public async Task<(Warehouse W1, Warehouse W2, Product P, Supplier S)> SeedBasicAsync()
    {
        var cat = new Category { Code = "C1", Name = "Cat" };
        var w1 = new Warehouse { Code = "W1", Name = "Kho 1" };
        var w2 = new Warehouse { Code = "W2", Name = "Kho 2" };
        var s = new Supplier { Code = "S1", Name = "NCC 1", PaymentTermDays = 30 };
        Db.Accounts.AddRange(Accounts.Chart.Select(a => new Account { Code = a.Code, Name = a.Name, Type = a.Type, ParentCode = a.Parent }));
        Db.AddRange(cat, w1, w2, s);
        await Db.SaveChangesAsync();
        var p = new Product { Sku = "P1", Name = "SP 1", CategoryId = cat.Id, Unit = "cái", CostPrice = 100, ReorderLevel = 2 };
        Db.Products.Add(p);
        await Db.SaveChangesAsync();
        return (w1, w2, p, s);
    }

    public void Dispose()
    {
        Db.Dispose();
        _conn.Dispose();
    }
}

public class FakeUser(string name, params UserRole[] roles) : ICurrentUser
{
    public int? UserId => 1;
    public string UserName => name;
    public bool IsInRole(UserRole role) => roles.Contains(role);
}

public class FixedClock : IDateTimeProvider
{
    public DateTime UtcNow { get; set; } = new(2026, 6, 1, 8, 0, 0, DateTimeKind.Utc);
}

public class NoCache : ICacheService
{
    public Task<T> GetOrCreateAsync<T>(string area, string key, Func<Task<T>> factory, TimeSpan? ttl = null, CancellationToken ct = default) => factory();
    public Task InvalidateAsync(string area, CancellationToken ct = default) => Task.CompletedTask;
}
