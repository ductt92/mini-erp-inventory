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

    // ---------------------------------------------------------------------------------------------
    // Dữ liệu mẫu: đủ nhiều để các màn danh sách, báo cáo và biểu đồ có nội dung — hoạt động từ đầu năm
    // thứ ba trước năm hiện tại tới nay (≈4 năm). Sinh bằng Random có seed cố định nên lần nào chạy cũng
    // ra cùng một bộ số. Mọi biến động kho được xếp theo thời gian rồi mới ghi sổ, nên "tồn sau" của từng
    // dòng sổ kho khớp với tồn hiện tại.
    // ---------------------------------------------------------------------------------------------
    private static async Task SeedAsync(AppDbContext db, IPasswordHasher hasher, CancellationToken ct)
    {
        var rnd = new Random(2026);
        var now = DateTime.UtcNow;
        var start = new DateTime(now.Year - 3, 1, 2, 0, 0, 0, DateTimeKind.Utc);
        var span = (now.Date - start).Days;
        // giá các năm trước thấp hơn ~4%/năm
        decimal Inflate(DateTime at) => (decimal)Math.Pow(0.96, (now - at).TotalDays / 365.0);

        var hash = hasher.Hash(DemoPassword);
        db.Users.AddRange(
            new AppUser { Username = "admin", FullName = "Quản trị hệ thống", Role = UserRole.Admin, PasswordHash = hash, Email = "admin@mini-erp.local" },
            new AppUser { Username = "manager", FullName = "Trưởng phòng mua hàng", Role = UserRole.Manager, PasswordHash = hash, Email = "manager@mini-erp.local" },
            new AppUser { Username = "staff", FullName = "Nhân viên mua hàng", Role = UserRole.Staff, PasswordHash = hash, Email = "staff@mini-erp.local" },
            new AppUser { Username = "warehouse", FullName = "Thủ kho", Role = UserRole.Warehouse, PasswordHash = hash, Email = "warehouse@mini-erp.local" },
            new AppUser { Username = "ngoc.le", FullName = "Lê Bảo Ngọc", Role = UserRole.Staff, PasswordHash = hash, Email = "ngoc.le@mini-erp.local" },
            new AppUser { Username = "hung.pham", FullName = "Phạm Quốc Hùng", Role = UserRole.Manager, PasswordHash = hash, Email = "hung.pham@mini-erp.local" },
            new AppUser { Username = "tam.nguyen", FullName = "Nguyễn Minh Tâm", Role = UserRole.Warehouse, PasswordHash = hash, Email = "tam.nguyen@mini-erp.local" },
            new AppUser { Username = "lan.do", FullName = "Đỗ Thị Lan", Role = UserRole.Staff, PasswordHash = hash, IsActive = false });

        var cats = new[]
        {
            new Category { Code = "ELEC", Name = "Thiết bị điện tử", Description = "Laptop, màn hình, máy in" },
            new Category { Code = "ACC", Name = "Phụ kiện máy tính", Description = "Chuột, bàn phím, cáp, ổ cứng" },
            new Category { Code = "NET", Name = "Thiết bị mạng", Description = "Router, switch, camera" },
            new Category { Code = "OFFICE", Name = "Văn phòng phẩm", Description = "Bút, sổ, kẹp, ghim" },
            new Category { Code = "PAPER", Name = "Giấy & in ấn", Description = "Giấy in, mực in, nhãn" },
            new Category { Code = "PACK", Name = "Bao bì đóng gói", Description = "Thùng carton, băng keo, xốp" },
            new Category { Code = "CLEAN", Name = "Vệ sinh & tạp vụ", Description = "Nước lau sàn, giấy vệ sinh" },
            new Category { Code = "FURN", Name = "Nội thất văn phòng", Description = "Bàn, ghế, tủ hồ sơ" },
            new Category { Code = "PANTRY", Name = "Đồ dùng pantry", Description = "Cà phê, trà, nước uống" }
        };
        db.Categories.AddRange(cats);

        var whs = new[]
        {
            new Warehouse { Code = "HN01", Name = "Kho Hà Nội", Address = "KCN Sài Đồng B, Long Biên, Hà Nội" },
            new Warehouse { Code = "HCM01", Name = "Kho Hồ Chí Minh", Address = "Đường số 2, KCX Linh Trung, Thủ Đức, TP.HCM" },
            new Warehouse { Code = "DN01", Name = "Kho Đà Nẵng", Address = "KCN Hoà Khánh, Liên Chiểu, Đà Nẵng" },
            new Warehouse { Code = "HP01", Name = "Kho Hải Phòng", Address = "KCN Đình Vũ, Hải An, Hải Phòng" },
            new Warehouse { Code = "CT01", Name = "Kho Cần Thơ (tạm ngưng)", Address = "KCN Trà Nóc, Bình Thuỷ, Cần Thơ", IsActive = false }
        };
        db.Warehouses.AddRange(whs);

        var sups = new[]
        {
            S("SUP001", "Công ty TNHH Thiết bị Minh Phát", "0101234567", "024 3863 1234", "sales@minhphat.vn", "Cầu Giấy, Hà Nội", 30),
            S("SUP002", "Công ty CP Văn phòng phẩm Hồng Hà", "0100100737", "024 3652 4567", "kinhdoanh@hongha.vn", "Hoàng Mai, Hà Nội", 15),
            S("SUP003", "Công ty Bao bì Tân Tiến", "0301112223", "028 3754 1122", "order@tantienpack.vn", "Tân Bình, TP.HCM", 45),
            S("SUP004", "Công ty TNHH Phân phối Tin học Phúc Anh", "0102345678", "024 3968 9966", "b2b@phucanh.vn", "Đống Đa, Hà Nội", 30),
            S("SUP005", "Công ty CP Thế giới Số Sài Gòn", "0312345671", "028 3833 5566", "doanhnghiep@tgs.vn", "Quận 3, TP.HCM", 30),
            S("SUP006", "Công ty TNHH Giải pháp Mạng Toàn Cầu", "0108765432", "024 3201 7788", "sale@toancaunet.vn", "Thanh Xuân, Hà Nội", 45),
            S("SUP007", "Công ty CP Giấy Bãi Bằng Phân phối", "2600112233", "0210 382 9911", "phanphoi@baibang.vn", "Phù Ninh, Phú Thọ", 20),
            S("SUP008", "Công ty TNHH Hoá phẩm Sạch Việt", "0315556677", "028 6268 3344", "cskh@sachviet.vn", "Bình Tân, TP.HCM", 15),
            S("SUP009", "Công ty CP Nội thất Hoà Phát Office", "0104445566", "024 3628 0099", "office@hoaphat-noithat.vn", "Hai Bà Trưng, Hà Nội", 60),
            S("SUP010", "Công ty TNHH Thực phẩm Pantry Xanh", "0401223344", "0236 365 2211", "order@pantryxanh.vn", "Hải Châu, Đà Nẵng", 7),
            S("SUP011", "Công ty CP Mực in Kỹ Thuật Số", "0109988776", "024 3555 6677", "info@mucinkts.vn", "Nam Từ Liêm, Hà Nội", 30),
            S("SUP012", "Cơ sở Bao bì Đức Thịnh (ngừng hợp tác)", "0311223399", "028 3999 0011", null, "Bình Chánh, TP.HCM", 30, active: false)
        };
        db.Suppliers.AddRange(sups);
        await db.SaveChangesAsync(ct);

        // (sku, tên, danh mục, đvt, giá vốn, giá bán, ngưỡng tồn, đang kinh doanh)
        var products = new List<Product>
        {
            P("LAP-001", "Laptop Dell Latitude 5440", cats[0], "cái", 18_500_000, 21_900_000, 5),
            P("LAP-002", "Laptop Lenovo ThinkPad E14 Gen 5", cats[0], "cái", 16_200_000, 19_490_000, 5),
            P("LAP-003", "MacBook Air M3 13 inch", cats[0], "cái", 25_900_000, 28_990_000, 3),
            P("MON-024", "Màn hình LG 24 inch IPS", cats[0], "cái", 2_900_000, 3_490_000, 10),
            P("MON-027", "Màn hình Dell P2723D 27 inch", cats[0], "cái", 6_400_000, 7_590_000, 6),
            P("PRN-001", "Máy in laser HP LaserJet M211dw", cats[0], "cái", 3_850_000, 4_590_000, 4),
            P("PRJ-001", "Máy chiếu Epson EB-X51", cats[0], "cái", 9_200_000, 10_990_000, 2),
            P("MOU-010", "Chuột không dây Logitech M331", cats[1], "cái", 250_000, 390_000, 30),
            P("KEY-020", "Bàn phím Logitech K120", cats[1], "cái", 160_000, 249_000, 30),
            P("CBL-HDMI", "Cáp HDMI 2.0 Ugreen 1.5m", cats[1], "sợi", 85_000, 139_000, 50),
            P("SSD-512", "Ổ cứng SSD Samsung 980 512GB", cats[1], "cái", 1_150_000, 1_490_000, 15),
            P("HUB-USB", "Hub USB-C 6 trong 1 Anker", cats[1], "cái", 520_000, 790_000, 20),
            P("HEAD-01", "Tai nghe Jabra Evolve2 30", cats[1], "cái", 1_350_000, 1_790_000, 10),
            P("WEB-01", "Webcam Logitech C920", cats[1], "cái", 1_450_000, 1_890_000, 8),
            P("RTR-AX", "Router Wi-Fi TP-Link Archer AX55", cats[2], "cái", 1_390_000, 1_850_000, 6),
            P("SW-24", "Switch TP-Link 24 cổng Gigabit", cats[2], "cái", 2_650_000, 3_290_000, 3),
            P("CAM-IP", "Camera IP Imou Ranger 2 1080p", cats[2], "cái", 520_000, 750_000, 12),
            P("LAN-C6", "Cáp mạng Cat6 AMP (thùng 305m)", cats[2], "thùng", 2_150_000, 2_690_000, 4),
            P("PEN-BL", "Bút bi Thiên Long TL-027 xanh", cats[3], "hộp", 45_000, 60_000, 50),
            P("PEN-HL", "Bút dạ quang Stabilo (vỉ 4 màu)", cats[3], "vỉ", 68_000, 95_000, 40),
            P("NB-A5", "Sổ tay bìa da A5 200 trang", cats[3], "quyển", 42_000, 65_000, 60),
            P("CLIP-32", "Kẹp bướm 32mm (hộp 12 cái)", cats[3], "hộp", 14_000, 22_000, 80),
            P("STP-10", "Ghim bấm số 10 (hộp)", cats[3], "hộp", 4_500, 8_000, 150),
            P("FILE-A4", "Bìa còng A4 Kingjim 7cm", cats[3], "cái", 38_000, 55_000, 60),
            P("STK-NOTE", "Giấy note 3x3 inch (xấp 100 tờ)", cats[3], "xấp", 9_000, 15_000, 120),
            P("PAP-A4", "Giấy A4 Double A 70gsm", cats[4], "ram", 62_000, 75_000, 100),
            P("PAP-A3", "Giấy A3 IK Plus 70gsm", cats[4], "ram", 128_000, 155_000, 30),
            P("INK-85A", "Hộp mực HP 85A", cats[4], "hộp", 1_250_000, 1_590_000, 10),
            P("INK-12A", "Hộp mực Canon 2900 (12A tương thích)", cats[4], "hộp", 210_000, 320_000, 20),
            P("LBL-A4", "Giấy decal A4 Tomy (xấp 100 tờ)", cats[4], "xấp", 85_000, 120_000, 25),
            P("BOX-30", "Thùng carton 3 lớp 30x30x30", cats[5], "cái", 8_000, 12_000, 200),
            P("BOX-60", "Thùng carton 5 lớp 60x40x40", cats[5], "cái", 21_000, 29_000, 150),
            P("TAPE-48", "Băng keo trong 48mm x 100y", cats[5], "cuộn", 12_000, 18_000, 100),
            P("BUBBLE", "Màng xốp hơi khổ 1m (cuộn 100m)", cats[5], "cuộn", 185_000, 240_000, 15),
            P("STRAP", "Dây đai PP 15mm (cuộn 10kg)", cats[5], "cuộn", 145_000, 190_000, 10),
            P("CLN-FLR", "Nước lau sàn Sunlight 4kg", cats[6], "can", 68_000, 89_000, 30),
            P("CLN-TIS", "Giấy vệ sinh cuộn lớn Pulppy", cats[6], "cuộn", 32_000, 45_000, 80),
            P("CLN-BAG", "Túi rác đen 64x78 (kg)", cats[6], "kg", 38_000, 52_000, 40),
            P("CLN-HAND", "Nước rửa tay Lifebuoy 450ml", cats[6], "chai", 52_000, 69_000, 40),
            P("CHR-01", "Ghế xoay lưng lưới Hoà Phát", cats[7], "cái", 1_150_000, 1_590_000, 5),
            P("DSK-12", "Bàn làm việc 1m2 chân sắt", cats[7], "cái", 1_850_000, 2_390_000, 3),
            P("CAB-01", "Tủ hồ sơ sắt 4 ngăn", cats[7], "cái", 2_450_000, 3_190_000, 2),
            P("COF-G7", "Cà phê G7 3in1 (hộp 21 gói)", cats[8], "hộp", 52_000, 68_000, 40),
            P("TEA-LIP", "Trà Lipton nhãn vàng (hộp 100 gói)", cats[8], "hộp", 118_000, 149_000, 20),
            P("WTR-19", "Nước uống Lavie bình 19L", cats[8], "bình", 48_000, 65_000, 30),
            P("FAX-OLD", "Máy fax Panasonic KX-FT983 (ngừng kinh doanh)", cats[0], "cái", 2_300_000, 2_900_000, 0, active: false)
        };
        db.Products.AddRange(products);
        await db.SaveChangesAsync(ct);

        // Nhà cung cấp theo danh mục: mỗi đơn mua chỉ lấy hàng của nhà cung cấp bán danh mục đó
        var supByCat = new Dictionary<int, Supplier[]>
        {
            [cats[0].Id] = [sups[0], sups[3], sups[4]],
            [cats[1].Id] = [sups[0], sups[3], sups[4]],
            [cats[2].Id] = [sups[5], sups[3]],
            [cats[3].Id] = [sups[1]],
            [cats[4].Id] = [sups[6], sups[10], sups[1]],
            [cats[5].Id] = [sups[2]],
            [cats[6].Id] = [sups[7]],
            [cats[7].Id] = [sups[8]],
            [cats[8].Id] = [sups[9]]
        };
        var activeProducts = products.Where(p => p.IsActive).ToList();
        var activeWhs = whs.Where(w => w.IsActive).ToArray();
        // kho lớn (HN, HCM) nhận và xuất nhiều hơn kho nhỏ
        Warehouse PickWh() { var r = rnd.NextDouble(); return r < .4 ? activeWhs[0] : r < .75 ? activeWhs[1] : r < .9 ? activeWhs[2] : activeWhs[3]; }
        int Unit(Product p) => p.CostPrice >= 5_000_000 ? 1 : p.CostPrice >= 1_000_000 ? 3 : p.CostPrice >= 200_000 ? 8 : p.CostPrice >= 50_000 ? 25 : 60;

        // ---- Tồn kho: mỗi kho đang hoạt động có mọi sản phẩm (kho tạm ngưng không có dòng tồn) ----
        var stock = new Dictionary<(int W, int P), StockItem>();
        var events = new List<(DateTime At, Action Apply)>();
        foreach (var w in activeWhs)
            foreach (var p in products)
            {
                var item = StockItem.Create(w.Id, p.Id);
                stock[(w.Id, p.Id)] = item;
                db.StockItems.Add(item);
                if (!p.IsActive) continue;
                var big = w == activeWhs[0] || w == activeWhs[1];
                var qty = Math.Max(1, (int)(p.ReorderLevel * (big ? 1.4 + rnd.NextDouble() * 1.6 : 0.6 + rnd.NextDouble())) + Unit(p));
                var (wid, pid) = (w.Id, p.Id);
                events.Add((start.AddHours(8), () => Move(db, stock[(wid, pid)], StockTransactionType.AdjustIncrease, qty, start.AddHours(8), "system", null, "Tồn đầu kỳ")));
            }

        // ---- Đơn mua: ~0,42 đơn/ngày, công ty lớn dần nên năm sau nhiều đơn hơn năm trước ----
        var staffs = new[] { "staff", "ngoc.le" };
        var approvers = new[] { "manager", "hung.pham" };
        var keepers = new[] { "warehouse", "tam.nguyen" };
        var notes = new[] { null, null, null, "Giao hàng giờ hành chính", "Bổ sung tồn cuối quý", "Hàng cho dự án mở văn phòng mới", "Ưu tiên giao trước ngày 25", "Đã chốt giá qua email", "Mua theo đề xuất phòng IT" };
        var rejectReasons = new[] { "Giá cao hơn báo giá tháng trước, đề nghị đàm phán lại", "Chưa có đề xuất của phòng ban sử dụng", "Vượt ngân sách quý, để sang tháng sau", "Trùng với đơn đang chờ giao" };
        var pos = new List<PurchaseOrder>();
        var poCount = (int)(span * 0.42);
        for (var i = 0; i < poCount; i++)
        {
            // phân bố ngày: nhiều đơn hơn ở các tháng gần đây; vài đơn đầu tiên ngay sau ngày mở sổ
            var daysAgo = Math.Min(span - 3, (int)(span * Math.Pow(rnd.NextDouble(), 1.25)));
            var orderAt = now.Date.AddDays(-daysAgo).AddHours(8 + rnd.Next(9)).AddMinutes(rnd.Next(60));
            // danh mục nhiều mặt hàng thì nhiều đơn hơn (chọn qua một sản phẩm ngẫu nhiên)
            var catId = activeProducts[rnd.Next(activeProducts.Count)].CategoryId;
            var cat = cats.First(c => c.Id == catId);
            var supplier = supByCat[cat.Id][rnd.Next(supByCat[cat.Id].Length)];
            var supCats = supByCat.Where(kv => kv.Value.Contains(supplier)).Select(kv => kv.Key).ToHashSet();
            var pool = activeProducts.Where(p => supCats.Contains(p.CategoryId)).OrderBy(_ => rnd.Next()).Take(rnd.Next(1, 6)).ToList();
            var po = new PurchaseOrder
            {
                SupplierId = supplier.Id, WarehouseId = PickWh().Id, OrderDate = orderAt.Date, ExpectedDate = orderAt.Date.AddDays(rnd.Next(3, 15)),
                Note = notes[rnd.Next(notes.Length)], CreatedBy = staffs[rnd.Next(2)]
            };
            po.SetLines(pool.Select(p => PurchaseOrderLine.Create(p.Id, Math.Max(1, p.ReorderLevel / 2 + rnd.Next(1, 4) * Unit(p)),
                Math.Round(p.CostPrice * Inflate(orderAt) * (decimal)(0.94 + rnd.NextDouble() * 0.08) / 100) * 100)));

            var submitAt = orderAt.AddHours(rnd.Next(1, 30));
            var approveAt = submitAt.AddHours(rnd.Next(2, 48));
            var receiveAt = approveAt.AddDays(rnd.Next(2, 9)).Date.AddHours(9 + rnd.Next(7));
            var roll = rnd.NextDouble();
            var by = po.CreatedBy!;
            if (daysAgo <= 4 && roll < .45) { /* nháp */ }
            else if (submitAt > now || (daysAgo <= 12 && roll < .5)) { if (submitAt <= now) po.Submit(by, submitAt); }
            else
            {
                po.Submit(by, submitAt);
                if (roll < .07) po.Reject(approvers[rnd.Next(2)], rejectReasons[rnd.Next(rejectReasons.Length)], approveAt);
                else if (roll < .12) { po.Approve(approvers[rnd.Next(2)], approveAt); po.Cancel(); }
                else if (approveAt > now) { }
                else
                {
                    po.Approve(approvers[rnd.Next(2)], approveAt);
                    if (receiveAt <= now && !(daysAgo <= 25 && roll > .7))
                    {
                        var keeper = keepers[rnd.Next(2)];
                        po.MarkReceived(keeper, receiveAt);
                        var (wid, lines) = (po.WarehouseId, po.Lines.ToList());
                        events.Add((receiveAt, () =>
                        {
                            foreach (var l in lines) Move(db, stock[(wid, l.ProductId)], StockTransactionType.PurchaseReceipt, l.Quantity, receiveAt, keeper, po.Code, null);
                        }));
                    }
                }
            }
            pos.Add(po);
        }
        // số đơn theo tháng của ngày đặt, giống cách API đánh số (PO{yyMM}-{0001})
        foreach (var g in pos.OrderBy(p => p.OrderDate).ThenBy(p => p.SubmittedAt ?? now).GroupBy(p => p.OrderDate.ToString("yyMM")))
        {
            var n = 0;
            foreach (var po in g) po.Code = $"PO{g.Key}-{++n:0000}";
        }
        pos = pos.OrderBy(p => p.Code).ToList(); // id tăng theo ngày đặt, danh sách mặc định mới hiện đúng thứ tự
        db.PurchaseOrders.AddRange(pos);

        // ---- Xuất kho cho các phòng ban / dự án ----
        var depts = new[] { "Phòng Kế toán", "Phòng Kinh doanh", "Phòng IT", "Phòng Nhân sự", "Ban Giám đốc", "Dự án Hoà Lạc", "Dự án Nhơn Trạch", "Chi nhánh Đà Nẵng", "Bộ phận Kho vận" };
        var issueNo = new Dictionary<string, int>();
        var issueCount = (int)(span * 1.8);
        for (var i = 0; i < issueCount; i++)
        {
            var at = start.AddDays(3 + rnd.NextDouble() * (span - 3)).Date.AddHours(8 + rnd.Next(9)).AddMinutes(rnd.Next(60));
            if (at > now) continue;
            var w = PickWh();
            var p = activeProducts[rnd.Next(activeProducts.Count)];
            var want = Math.Max(1, (int)(Unit(p) * (0.3 + rnd.NextDouble() * 1.2)));
            var keeper = keepers[rnd.Next(2)];
            var dept = depts[rnd.Next(depts.Length)];
            var key = at.ToString("yyMM");
            issueNo[key] = issueNo.GetValueOrDefault(key) + 1;
            var reference = $"PX{key}-{issueNo[key]:0000}";
            events.Add((at, () =>
            {
                var item = stock[(w.Id, p.Id)];
                // kho đang dư nhiều thì phòng ban lấy nhiều hơn, để nhiều năm nhập mua không dồn thành tồn ảo
                var excess = item.Quantity - (int)(p.ReorderLevel * 1.2) - 2 * Unit(p);
                var qty = Math.Min(want + Math.Max(0, excess / 2), item.Quantity - 1); // không xuất sạch kho
                if (qty > 0) Move(db, item, StockTransactionType.Issue, -qty, at, keeper, reference, $"Xuất cho {dept}");
            }));
        }

        // ---- Chuyển kho: điều hàng từ kho lớn về kho nhỏ ----
        var transferCount = (int)(span * 0.13);
        for (var i = 0; i < transferCount; i++)
        {
            var at = start.AddDays(10 + rnd.NextDouble() * (span - 10)).Date.AddHours(9 + rnd.Next(8));
            if (at > now) continue;
            var from = activeWhs[rnd.Next(2)];
            var to = activeWhs[rnd.Next(2, activeWhs.Length)];
            if (rnd.NextDouble() < .25) (from, to) = (activeWhs[0], activeWhs[1]);
            var p = activeProducts[rnd.Next(activeProducts.Count)];
            var want = Math.Max(1, Unit(p) / 2 + rnd.Next(1, 3));
            var reference = $"TRF-{at:yyyyMMddHHmmss}";
            var keeper = keepers[rnd.Next(2)];
            events.Add((at, () =>
            {
                var src = stock[(from.Id, p.Id)];
                var qty = Math.Min(want, src.Quantity / 2);
                if (qty <= 0) return;
                Move(db, src, StockTransactionType.TransferOut, -qty, at, keeper, reference, $"Chuyển đến {to.Name}");
                Move(db, stock[(to.Id, p.Id)], StockTransactionType.TransferIn, qty, at, keeper, reference, $"Nhận từ {from.Name}");
            }));
        }

        // ---- Kiểm kê cuối mỗi tháng: lệch vài đơn vị ----
        for (var m = 1; ; m++)
        {
            var at = new DateTime(start.Year, start.Month, 1, 16, 30, 0, DateTimeKind.Utc).AddMonths(m).AddDays(-1);
            if (at > now) break;
            for (var k = 0; k < 4; k++)
            {
                var w = activeWhs[rnd.Next(activeWhs.Length)];
                var p = activeProducts[rnd.Next(activeProducts.Count)];
                var diff = rnd.Next(1, 4) * (rnd.NextDouble() < .7 ? -1 : 1);
                var reason = diff < 0 ? "Kiểm kê cuối tháng: hao hụt, hư hỏng" : "Kiểm kê cuối tháng: thừa so với sổ";
                events.Add((at, () =>
                {
                    var item = stock[(w.Id, p.Id)];
                    if (diff < 0 && item.Quantity + diff < 1) return;
                    Move(db, item, diff > 0 ? StockTransactionType.AdjustIncrease : StockTransactionType.AdjustDecrease, diff, at, "warehouse", null, reason);
                }));
            }
        }

        // ---- Vài mặt hàng bị xuất mạnh mấy ngày gần đây nên tổng tồn xuống dưới ngưỡng (để có cảnh báo sắp hết) ----
        foreach (var p in activeProducts.Where(p => p.ReorderLevel >= 4).OrderBy(_ => rnd.Next()).Take(7).ToList())
        {
            var at = now.Date.AddDays(-rnd.Next(1, 5)).AddHours(14);
            var dept = depts[rnd.Next(depts.Length)];
            var key = at.ToString("yyMM");
            foreach (var w in activeWhs)
            {
                issueNo[key] = issueNo.GetValueOrDefault(key) + 1;
                var reference = $"PX{key}-{issueNo[key]:0000}";
                var target = (int)(p.ReorderLevel * (0.05 + rnd.NextDouble() * 0.12));
                events.Add((at, () =>
                {
                    var item = stock[(w.Id, p.Id)];
                    if (item.Quantity > target) Move(db, item, StockTransactionType.Issue, target - item.Quantity, at, "warehouse", reference, $"Xuất gấp cho {dept}");
                }));
            }
        }

        foreach (var e in events.OrderBy(e => e.At)) e.Apply();
        var creators = pos.ToDictionary(p => p, p => (By: p.CreatedBy!, At: p.OrderDate.AddHours(8)));
        await db.SaveChangesAsync(ct);
        // interceptor ghi người tạo = người đang đăng nhập (lúc seed là "system"); trả lại người lập đơn và ngày lập thật
        foreach (var (po, c) in creators)
            await db.PurchaseOrders.Where(x => x.Id == po.Id)
                .ExecuteUpdateAsync(u => u.SetProperty(x => x.CreatedBy, c.By).SetProperty(x => x.CreatedAt, c.At), ct);

        // ---- Phiếu chi: trả góp cho từng đơn đã nhập kho, chừa lại một phần công nợ (có khoản quá hạn) ----
        var methods = new[] { "Chuyển khoản", "Chuyển khoản", "Chuyển khoản", "Tiền mặt", "Bù trừ công nợ" };
        var payments = new List<SupplierPayment>();
        foreach (var po in pos.Where(p => p.Status == PurchaseOrderStatus.Received))
        {
            var term = sups.First(s => s.Id == po.SupplierId).PaymentTermDays;
            var due = po.ReceivedAt!.Value.AddDays(term);
            var roll = rnd.NextDouble();
            // quá hạn càng lâu thì càng nhiều khả năng đã trả đủ
            // nợ cũ hơn 4 tháng đã tất toán hết, chỉ những tháng gần đây còn dư nợ
            var share = due < now.AddDays(-120) ? 1m : due < now.AddDays(-30) ? (roll < .85 ? 1m : .5m) : due < now ? (roll < .55 ? 1m : roll < .8 ? .5m : 0m) : (roll < .3 ? .5m : 0m);
            if (share == 0) continue;
            var parts = share == 1m && po.TotalAmount > 20_000_000 && roll < .6 ? 2 : 1;
            var paid = 0m;
            for (var k = 1; k <= parts; k++)
            {
                var amount = k == parts ? Math.Round(po.TotalAmount * share) - paid : Math.Round(po.TotalAmount * share / parts / 1000) * 1000;
                var at = po.ReceivedAt.Value.AddDays(Math.Min(term, 5 + rnd.Next(Math.Max(1, term))) * k / parts + 1).Date.AddHours(10);
                if (at > now) at = now.Date.AddHours(-14);
                paid += amount;
                payments.Add(new SupplierPayment
                {
                    SupplierId = po.SupplierId, Amount = amount, PaidAt = at, Method = methods[rnd.Next(methods.Length)],
                    Note = parts > 1 ? $"Thanh toán đợt {k}/{parts} đơn {po.Code}" : share < 1 ? $"Tạm ứng 50% đơn {po.Code}" : $"Thanh toán đơn {po.Code}"
                });
            }
        }
        // số phiếu theo tháng chi, liên tục từ 0001 (API đếm số phiếu trong tháng để đánh số tiếp)
        foreach (var g in payments.OrderBy(p => p.PaidAt).GroupBy(p => p.PaidAt.ToString("yyMM")))
        {
            var n = 0;
            foreach (var pay in g) pay.Code = $"PC{g.Key}-{++n:0000}";
        }
        db.SupplierPayments.AddRange(payments.OrderBy(p => p.PaidAt));
        await db.SaveChangesAsync(ct);
    }

    private static Supplier S(string code, string name, string tax, string phone, string? email, string address, int term, bool active = true) =>
        new() { Code = code, Name = name, TaxCode = tax, Phone = phone, Email = email, Address = address, PaymentTermDays = term, IsActive = active };

    private static Product P(string sku, string name, Category c, string unit, decimal cost, decimal sale, int reorder, bool active = true) =>
        new() { Sku = sku, Name = name, CategoryId = c.Id, Unit = unit, CostPrice = cost, SalePrice = sale, ReorderLevel = reorder, IsActive = active };

    /// <summary>Ghi một biến động tồn (quantity âm = giảm) và một dòng sổ kho với tồn sau biến động.</summary>
    private static void Move(AppDbContext db, StockItem item, StockTransactionType type, int quantity, DateTime at, string by, string? reference, string? note)
    {
        if (quantity > 0) item.Increase(quantity); else item.Decrease(-quantity);
        db.StockTransactions.Add(new StockTransaction
        {
            WarehouseId = item.WarehouseId, ProductId = item.ProductId, Type = type, Quantity = quantity,
            BalanceAfter = item.Quantity, ReferenceCode = reference, Note = note, CreatedAt = at, CreatedBy = by
        });
    }
}
