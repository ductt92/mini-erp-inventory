using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MiniErp.Application.Common.Interfaces;
using MiniErp.Domain.Entities;
using MiniErp.Domain.Enums;
using MiniErp.Infrastructure.Audit;

namespace MiniErp.Infrastructure.Persistence;

/// <summary>Chạy migration (SQL Server) hoặc EnsureCreated (SQLite), tạo index Mongo và seed dữ liệu mẫu.</summary>
public static class DbInitializer
{
    public const string DemoPassword = "Password@123";

    public static async Task InitializeAsync(IServiceProvider services, bool seed, CancellationToken ct = default)
    {
        using var scope = services.CreateScope();
        var sp = scope.ServiceProvider;
        var db = sp.GetRequiredService<AppDbContext>();
        var logger = sp.GetRequiredService<ILoggerFactory>().CreateLogger("DbInitializer");

        if (db.Database.IsSqlServer())
        {
            await EnsureSqlServerDatabaseAsync(db.Database.GetConnectionString()!, ct);
            await db.Database.MigrateAsync(ct);
        }
        else await db.Database.EnsureCreatedAsync(ct);

        if (sp.GetService<IAuditLogService>() is MongoAuditLogService mongo)
        {
            try { await mongo.EnsureIndexesAsync(ct); }
            catch (Exception ex) { logger.LogWarning(ex, "Không tạo được index MongoDB"); }
        }

        if (seed && !await db.Users.AnyAsync(ct))
        {
            await SeedAsync(db, sp.GetRequiredService<IPasswordHasher>(), ct);
            logger.LogInformation("Đã seed dữ liệu mẫu. Mật khẩu mọi tài khoản demo: {Password}", DemoPassword);
        }
    }

    /// <summary>Tạo database nếu chưa có (kết nối qua master) – để migration và Hangfire storage không lỗi lần chạy đầu.</summary>
    private static async Task EnsureSqlServerDatabaseAsync(string connectionString, CancellationToken ct)
    {
        var csb = new Microsoft.Data.SqlClient.SqlConnectionStringBuilder(connectionString);
        var name = csb.InitialCatalog;
        csb.InitialCatalog = "master";
        await using var conn = new Microsoft.Data.SqlClient.SqlConnection(csb.ConnectionString);
        await conn.OpenAsync(ct);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = $"IF DB_ID(@name) IS NULL CREATE DATABASE [{name.Replace("]", "]]")}]";
        cmd.Parameters.AddWithValue("@name", name);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    private static async Task SeedAsync(AppDbContext db, IPasswordHasher hasher, CancellationToken ct)
    {
        var hash = hasher.Hash(DemoPassword);
        db.Users.AddRange(
            new AppUser { Username = "admin", FullName = "Quản trị hệ thống", Role = UserRole.Admin, PasswordHash = hash, Email = "admin@mini-erp.local" },
            new AppUser { Username = "manager", FullName = "Trưởng phòng mua hàng", Role = UserRole.Manager, PasswordHash = hash },
            new AppUser { Username = "staff", FullName = "Nhân viên mua hàng", Role = UserRole.Staff, PasswordHash = hash },
            new AppUser { Username = "warehouse", FullName = "Thủ kho", Role = UserRole.Warehouse, PasswordHash = hash });

        var cats = new[]
        {
            new Category { Code = "ELEC", Name = "Thiết bị điện tử" },
            new Category { Code = "OFFICE", Name = "Văn phòng phẩm" },
            new Category { Code = "PACK", Name = "Bao bì đóng gói" }
        };
        db.Categories.AddRange(cats);

        var whs = new[]
        {
            new Warehouse { Code = "HN01", Name = "Kho Hà Nội", Address = "Long Biên, Hà Nội" },
            new Warehouse { Code = "HCM01", Name = "Kho Hồ Chí Minh", Address = "Thủ Đức, TP.HCM" }
        };
        db.Warehouses.AddRange(whs);

        var sups = new[]
        {
            new Supplier { Code = "SUP001", Name = "Công ty TNHH Thiết bị Minh Phát", TaxCode = "0101234567", Phone = "0241234567", PaymentTermDays = 30 },
            new Supplier { Code = "SUP002", Name = "Công ty CP Văn phòng phẩm Hồng Hà", TaxCode = "0107654321", Phone = "0287654321", PaymentTermDays = 15 },
            new Supplier { Code = "SUP003", Name = "Công ty Bao bì Tân Tiến", TaxCode = "0301112223", PaymentTermDays = 45 }
        };
        db.Suppliers.AddRange(sups);
        await db.SaveChangesAsync(ct);

        var products = new[]
        {
            P("LAP-001", "Laptop Dell Latitude 5440", cats[0], "cái", 18_500_000, 21_900_000, 5),
            P("MON-024", "Màn hình LG 24 inch", cats[0], "cái", 2_900_000, 3_490_000, 10),
            P("MOU-010", "Chuột không dây Logitech", cats[0], "cái", 250_000, 390_000, 30),
            P("PAP-A4", "Giấy A4 Double A 70gsm", cats[1], "ram", 62_000, 75_000, 100),
            P("PEN-BL", "Bút bi Thiên Long xanh", cats[1], "hộp", 45_000, 60_000, 50),
            P("BOX-30", "Thùng carton 30x30x30", cats[2], "cái", 8_000, 12_000, 200),
            P("TAPE-48", "Băng keo trong 48mm", cats[2], "cuộn", 12_000, 18_000, 100)
        };
        db.Products.AddRange(products);
        await db.SaveChangesAsync(ct);

        // Tồn đầu kỳ
        var now = DateTime.UtcNow;
        int[] qtyHn = [8, 15, 20, 300, 40, 150, 60];
        int[] qtyHcm = [3, 6, 45, 120, 80, 500, 250];
        for (var i = 0; i < products.Length; i++)
        {
            Opening(db, whs[0], products[i], qtyHn[i], now);
            Opening(db, whs[1], products[i], qtyHcm[i], now);
        }

        // Một vài đơn mua ở các trạng thái khác nhau để demo quy trình duyệt
        var po1 = Po("PO" + now.ToString("yyMM") + "-0001", sups[0], whs[0], now.AddDays(-40), (products[0], 5, 18_200_000m), (products[1], 10, 2_850_000m));
        po1.Submit("staff", now.AddDays(-40)); po1.Approve("manager", now.AddDays(-39)); po1.MarkReceived("warehouse", now.AddDays(-38));
        var po2 = Po("PO" + now.ToString("yyMM") + "-0002", sups[1], whs[1], now.AddDays(-5), (products[3], 200, 61_000m), (products[4], 50, 44_000m));
        po2.Submit("staff", now.AddDays(-5));
        var po3 = Po("PO" + now.ToString("yyMM") + "-0003", sups[2], whs[0], now.AddDays(-1), (products[5], 300, 7_800m));
        db.PurchaseOrders.AddRange(po1, po2, po3);
        await db.SaveChangesAsync(ct);

        foreach (var line in po1.Lines)
        {
            var item = await db.StockItems.FirstAsync(s => s.WarehouseId == po1.WarehouseId && s.ProductId == line.ProductId, ct);
            item.Increase(line.Quantity);
            db.StockTransactions.Add(new StockTransaction
            {
                WarehouseId = po1.WarehouseId, ProductId = line.ProductId, Type = StockTransactionType.PurchaseReceipt,
                Quantity = line.Quantity, BalanceAfter = item.Quantity, ReferenceCode = po1.Code, CreatedAt = now.AddDays(-38), CreatedBy = "warehouse"
            });
        }

        db.SupplierPayments.Add(new SupplierPayment { Code = "PC" + now.ToString("yyMM") + "-0001", Supplier = sups[0], Amount = 50_000_000, PaidAt = now.AddDays(-20), Method = "Chuyển khoản", Note = "Thanh toán đợt 1 " + po1.Code });
        await db.SaveChangesAsync(ct);
    }

    private static Product P(string sku, string name, Category c, string unit, decimal cost, decimal sale, int reorder) =>
        new() { Sku = sku, Name = name, CategoryId = c.Id, Unit = unit, CostPrice = cost, SalePrice = sale, ReorderLevel = reorder };

    private static void Opening(AppDbContext db, Warehouse w, Product p, int qty, DateTime now)
    {
        var item = StockItem.Create(w.Id, p.Id);
        item.Increase(qty);
        db.StockItems.Add(item);
        db.StockTransactions.Add(new StockTransaction
        {
            WarehouseId = w.Id, ProductId = p.Id, Type = StockTransactionType.AdjustIncrease, Quantity = qty,
            BalanceAfter = qty, Note = "Tồn đầu kỳ", CreatedAt = now.AddDays(-60), CreatedBy = "system"
        });
    }

    private static PurchaseOrder Po(string code, Supplier s, Warehouse w, DateTime date, params (Product P, int Q, decimal Price)[] lines)
    {
        var po = new PurchaseOrder { Code = code, SupplierId = s.Id, WarehouseId = w.Id, OrderDate = date.Date, ExpectedDate = date.Date.AddDays(7) };
        po.SetLines(lines.Select(l => PurchaseOrderLine.Create(l.P.Id, l.Q, l.Price)));
        return po;
    }
}
