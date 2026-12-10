using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MiniErp.Application.Common.Interfaces;
using MiniErp.Domain.Entities;
using MiniErp.Domain.Enums;
using MiniErp.Domain.Services;
using MiniErp.Infrastructure.Audit;

namespace MiniErp.Infrastructure.Persistence;

/// <summary>Chạy migration (SQL Server) hoặc EnsureCreated (SQLite), tạo index Mongo, hệ thống tài khoản và seed dữ liệu mẫu.</summary>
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

        // hệ thống tài khoản là dữ liệu tham chiếu, luôn phải có (kể cả khi không seed dữ liệu mẫu)
        if (!await db.Accounts.AnyAsync(ct))
        {
            db.Accounts.AddRange(Accounts.Chart.Select(a => new Account { Code = a.Code, Name = a.Name, Type = a.Type, ParentCode = a.Parent }));
            await db.SaveChangesAsync(ct);
        }

        if (seed && !await db.Users.AnyAsync(ct))
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            await SeedAsync(db, sp.GetRequiredService<IPasswordHasher>(), ct);
            logger.LogInformation("Đã seed dữ liệu mẫu trong {Seconds:0.0}s. Mật khẩu mọi tài khoản demo: {Password}", watch.Elapsed.TotalSeconds, DemoPassword);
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
    // Dữ liệu mẫu ≈ 4 năm hoạt động (từ đầu năm thứ ba trước năm hiện tại tới nay): mua hàng nhập nhiều đợt, giá vốn bình quân,
    // bán hàng theo bảng giá (mức P, giá ưu tiên, hợp đồng, khuyến mại, phí), thu chi phân bổ theo chứng từ và sổ cái kép.
    // Sinh bằng Random có seed cố định. Mọi biến động kho được xếp theo thời gian rồi mới ghi, nên tồn sau, giá vốn,
    // công nợ và số dư tài khoản đều khớp nhau (cân đối phát sinh cân, 131/331/156 khớp sổ chi tiết).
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
            new AppUser { Username = "mai.vu", FullName = "Vũ Thanh Mai (Kế toán trưởng)", Role = UserRole.Manager, PasswordHash = hash, Email = "mai.vu@mini-erp.local" },
            new AppUser { Username = "quan.tran", FullName = "Trần Minh Quân (Kinh doanh)", Role = UserRole.Staff, PasswordHash = hash, Email = "quan.tran@mini-erp.local" },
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

        var levels = new[]
        {
            new PriceLevel { Code = "P1", Name = "Khách lẻ thân thiết", DiscountPercent = 3, Description = "Doanh số dưới 200 triệu/năm" },
            new PriceLevel { Code = "P2", Name = "Đại lý cấp 2", DiscountPercent = 5, Description = "Doanh số 200–500 triệu/năm" },
            new PriceLevel { Code = "P3", Name = "Đại lý cấp 1", DiscountPercent = 8, Description = "Doanh số 500 triệu – 1 tỷ/năm" },
            new PriceLevel { Code = "P4", Name = "Khách chiến lược", DiscountPercent = 12, Description = "Doanh số trên 1 tỷ/năm, có hợp đồng khung" }
        };
        db.PriceLevels.AddRange(levels);
        await db.SaveChangesAsync(ct);

        // (sku, tên, danh mục, đvt, giá vốn hiện hành, giá niêm yết, ngưỡng tồn, đang kinh doanh)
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
            P("COF-G7", "Cà phê G7 3in1 (hộp 21 gói)", cats[8], "hộp", 52_000, 68_000, 40, vat: 8),
            P("TEA-LIP", "Trà Lipton nhãn vàng (hộp 100 gói)", cats[8], "hộp", 118_000, 149_000, 20, vat: 8),
            P("WTR-19", "Nước uống Lavie bình 19L", cats[8], "bình", 48_000, 65_000, 30, vat: 8),
            P("FAX-OLD", "Máy fax Panasonic KX-FT983 (ngừng kinh doanh)", cats[0], "cái", 2_300_000, 2_900_000, 0, active: false)
        };
        // giá vốn ban đầu theo mặt bằng giá ngày mở sổ; về sau do bình quân gia quyền các lần nhập quyết định
        var baseCost = products.ToDictionary(p => p.Sku, p => p.CostPrice);
        foreach (var p in products) p.CostPrice = Math.Round(p.CostPrice * Inflate(start) / 100) * 100;
        db.Products.AddRange(products);

        // ---- Khách hàng: khu vực quyết định kho xuất ----
        var custSeed = new (string Code, string Name, string Tax, string Addr, int Wh, int? Level, int Term, decimal Limit, int Weight)[]
        {
            ("KH001", "Công ty CP Công nghệ Sao Bắc Đẩu", "0101111111", "Cầu Giấy, Hà Nội", 0, 3, 30, 1_500_000_000, 5),
            ("KH002", "Ngân hàng TMCP Đông Á – CN Hà Nội", "0302222222", "Hoàn Kiếm, Hà Nội", 0, 3, 45, 2_000_000_000, 4),
            ("KH003", "Trường ĐH Bách khoa Hà Nội", "0103333333", "Hai Bà Trưng, Hà Nội", 0, 2, 60, 800_000_000, 3),
            ("KH004", "Công ty TNHH Logistics Nam Phong", "0304444444", "Quận 7, TP.HCM", 1, 2, 30, 600_000_000, 4),
            ("KH005", "Công ty CP Dược phẩm Hậu Giang – VP HCM", "1805555555", "Quận 1, TP.HCM", 1, 3, 30, 1_200_000_000, 4),
            ("KH006", "Văn phòng Luật Minh Khuê", "0106666666", "Đống Đa, Hà Nội", 0, 1, 15, 150_000_000, 2),
            ("KH007", "Công ty TNHH Sản xuất Bao bì Việt Úc", "0307777777", "Bình Dương", 1, 2, 30, 500_000_000, 3),
            ("KH008", "Khách sạn Biển Xanh Đà Nẵng", "0408888888", "Sơn Trà, Đà Nẵng", 2, 1, 15, 200_000_000, 2),
            ("KH009", "Tập đoàn Bất động sản Hưng Thịnh – VP HN", "0109999999", "Nam Từ Liêm, Hà Nội", 0, 4, 45, 3_000_000_000, 5),
            ("KH010", "Công ty CP Cảng Hải Phòng – Chi nhánh Đình Vũ", "0200101010", "Hải An, Hải Phòng", 3, 2, 30, 700_000_000, 3),
            ("KH011", "Phòng khám Đa khoa Hồng Ngọc", "0101212121", "Ba Đình, Hà Nội", 0, 1, 15, 120_000_000, 2),
            ("KH012", "Công ty TNHH Phần mềm FPT Đà Nẵng", "0401313131", "Ngũ Hành Sơn, Đà Nẵng", 2, 3, 30, 900_000_000, 3),
            ("KH013", "Siêu thị Điện máy Thành Công", "0301414141", "Gò Vấp, TP.HCM", 1, 4, 45, 2_500_000_000, 4),
            ("KH014", "Trung tâm Anh ngữ Apollo – Cơ sở HCM", "0301515151", "Quận 3, TP.HCM", 1, 1, 30, 180_000_000, 2),
            ("KH015", "Công ty CP May mặc Đông Xuân", "0201616161", "Kiến An, Hải Phòng", 3, 2, 30, 400_000_000, 2),
            ("KH016", "Hộ kinh doanh Văn phòng phẩm Minh Châu", "8001717171", "Thanh Khê, Đà Nẵng", 2, null, 7, 50_000_000, 2),
            ("KH017", "Công ty TNHH Kiểm toán An Việt", "0101818181", "Hoàng Mai, Hà Nội", 0, 1, 30, 100_000_000, 1),
            ("KH018", "Công ty CP Thương mại Điện tử Sendo – Kho HCM", "0301919191", "Tân Phú, TP.HCM", 1, 3, 30, 1_000_000_000, 3),
            ("KH019", "Bệnh viện Đa khoa Quốc tế Vinmec Hải Phòng", "0202020202", "Lê Chân, Hải Phòng", 3, 3, 45, 800_000_000, 2),
            ("KH020", "Công ty TNHH Nội thất Gỗ Việt", "0302121212", "Thủ Đức, TP.HCM", 1, null, 15, 0, 1),
            ("KH021", "UBND phường Dịch Vọng Hậu", null!, "Cầu Giấy, Hà Nội", 0, null, 30, 0, 1),
            ("KH022", "Công ty CP Xây dựng Coteccons – Ban dự án Đà Nẵng", "0402323232", "Hải Châu, Đà Nẵng", 2, 2, 45, 600_000_000, 2),
            ("KH023", "Công ty TNHH Dịch vụ Kế toán Thuế Ánh Dương", "0102424242", "Long Biên, Hà Nội", 0, 1, 15, 80_000_000, 1),
            ("KH024", "Cửa hàng Tin học Phương Nam (ngừng giao dịch)", "0302525252", "Quận 10, TP.HCM", 1, null, 7, 30_000_000, 0)
        };
        var customers = custSeed.Select(c => new Customer
        {
            Code = c.Code, Name = c.Name, TaxCode = c.Tax, Address = c.Addr, Phone = $"0{rnd.Next(20, 99)} {rnd.Next(1000, 9999)} {rnd.Next(1000, 9999)}",
            Email = $"muahang@{c.Code.ToLowerInvariant()}.vn", PriceLevelId = c.Level == null ? null : levels[c.Level.Value - 1].Id,
            PaymentTermDays = c.Term, CreditLimit = c.Limit, IsActive = c.Weight > 0
        }).ToList();
        db.Customers.AddRange(customers);
        await db.SaveChangesAsync(ct);
        var custWh = customers.Select((c, i) => (c, whs[custSeed[i].Wh])).ToDictionary(x => x.c.Id, x => x.Item2);
        var custWeight = customers.Select((c, i) => (c, custSeed[i].Weight)).ToList();

        // ---- Bảng giá: giá ưu tiên KH, hợp đồng, khuyến mại; phí theo đơn ----
        var activeProducts = products.Where(p => p.IsActive).ToList();
        var rules = new List<PriceRule>();
        foreach (var c in customers.Where(c => c.PriceLevelId != null).OrderBy(_ => rnd.Next()).Take(12))
            foreach (var p in activeProducts.OrderBy(_ => rnd.Next()).Take(rnd.Next(1, 4)))
                rules.Add(new PriceRule
                {
                    Kind = PriceRuleKind.CustomerPrice, CustomerId = c.Id, ProductId = p.Id,
                    FixedPrice = PriceCalculator.Round100(p.SalePrice * (decimal)(0.84 + rnd.NextDouble() * 0.06)),
                    ValidFrom = now.Date.AddDays(-rnd.Next(120, 700))
                });
        var contractCustomers = customers.Where(c => c.CreditLimit >= 600_000_000).ToList();
        for (var i = 0; i < 12; i++)
        {
            var c = contractCustomers[rnd.Next(contractCustomers.Count)];
            var from = start.AddDays(rnd.Next(0, span - 90));
            rules.Add(new PriceRule
            {
                Kind = PriceRuleKind.Contract, Name = $"HĐ{from:yy}-{c.Code[2..]}{i:00}", CustomerId = c.Id, CategoryId = cats[rnd.Next(cats.Length)].Id,
                DiscountPercent = rnd.Next(10, 16), MinQuantity = rnd.NextDouble() < .4 ? 10 : 1, ValidFrom = from, ValidTo = from.AddDays(rnd.Next(180, 400))
            });
        }
        for (var y = start.Year; y <= now.Year; y++)
        {
            rules.Add(new PriceRule { Kind = PriceRuleKind.Promotion, Name = $"Mùa tựu trường {y}", CategoryId = cats[3].Id, DiscountPercent = 15,
                ValidFrom = new DateTime(y, 8, 1), ValidTo = new DateTime(y, 9, 15) });
            rules.Add(new PriceRule { Kind = PriceRuleKind.Promotion, Name = $"Tết {y}", CategoryId = cats[8].Id, DiscountPercent = 12,
                ValidFrom = new DateTime(y, 1, 5), ValidTo = new DateTime(y, 2, 10) });
            rules.Add(new PriceRule { Kind = PriceRuleKind.Promotion, Name = $"Giấy A4 mua sỉ {y}", ProductId = products.First(p => p.Sku == "PAP-A4").Id,
                DiscountPercent = 10, MinQuantity = 50, ValidFrom = new DateTime(y, 3, 1), ValidTo = new DateTime(y, 12, 31) });
        }
        rules.Add(new PriceRule { Kind = PriceRuleKind.Promotion, Name = "Xả hàng màn hình 24 inch", ProductId = products.First(p => p.Sku == "MON-024").Id,
            FixedPrice = 3_190_000, ValidFrom = now.Date.AddDays(-20), ValidTo = now.Date.AddDays(25) });
        db.PriceRules.AddRange(rules);
        var fees = new List<CustomerFee>
        {
            new() { Name = "Phí giao hàng", Kind = CustomerFeeKind.PerOrder, Value = 150_000, WaiveFromSubtotal = 5_000_000 },
            new() { Name = "Phí giao hàng", CustomerId = customers.First(c => c.Code == "KH008").Id, Kind = CustomerFeeKind.PerOrder, Value = 250_000, WaiveFromSubtotal = 10_000_000 },
            new() { Name = "Phí giao hàng", CustomerId = customers.First(c => c.Code == "KH009").Id, Kind = CustomerFeeKind.PerOrder, Value = 0 },
            new() { Name = "Phí xử lý đơn nhỏ", CustomerId = customers.First(c => c.Code == "KH016").Id, Kind = CustomerFeeKind.PercentOfSubtotal, Value = 2, WaiveFromSubtotal = 2_000_000 },
            new() { Name = "Phí lắp đặt", CustomerId = customers.First(c => c.Code == "KH013").Id, Kind = CustomerFeeKind.PerOrder, Value = 300_000,
                ValidFrom = now.Date.AddDays(-400) }
        };
        db.CustomerFees.AddRange(fees);
        await db.SaveChangesAsync(ct);

        // ---- Trạng thái mô phỏng ----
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
        var activeWhs = whs.Where(w => w.IsActive).ToArray();
        Warehouse PickWh() { var r = rnd.NextDouble(); return r < .4 ? activeWhs[0] : r < .75 ? activeWhs[1] : r < .9 ? activeWhs[2] : activeWhs[3]; }
        int Unit(Product p) => p.CostPrice >= 5_000_000 ? 1 : p.CostPrice >= 1_000_000 ? 3 : p.CostPrice >= 200_000 ? 8 : p.CostPrice >= 50_000 ? 25 : 60;
        var staffs = new[] { "staff", "ngoc.le" };
        var sellers = new[] { "quan.tran", "ngoc.le", "staff" };
        var approvers = new[] { "manager", "hung.pham" };
        var keepers = new[] { "warehouse", "tam.nguyen" };

        var stock = new Dictionary<(int W, int P), StockItem>();
        var events = new List<(DateTime At, Action Apply)>();
        var journals = new List<JournalEntry>();
        var counters = new Dictionary<string, int>();
        string Next(string prefix) { counters[prefix] = counters.GetValueOrDefault(prefix) + 1; return $"{prefix}{counters[prefix]:0000}"; }
        int OnHand(int productId) => activeWhs.Sum(w => stock[(w.Id, productId)].Quantity);
        void Post(DateTime at, JournalSource src, string? code, string desc, string by, params JournalLine[] lines)
        {
            if (lines.All(l => l.Debit == 0 && l.Credit == 0)) return;
            var e = JournalEntry.Create(at, src, code, desc, lines);
            e.CreatedAt = at; e.CreatedBy = by;
            journals.Add(e);
        }
        StockTransaction Move(StockItem item, StockTransactionType type, int qty, DateTime at, string by, string? reference, string? note, decimal? purchaseCost = null)
        {
            var product = products.First(p => p.Id == item.ProductId);
            decimal unitCost;
            if (purchaseCost is { } c && qty > 0)
            {
                product.CostPrice = CostCalculator.MovingAverage(OnHand(product.Id), product.CostPrice, qty, c);
                unitCost = c;
            }
            else unitCost = product.CostPrice;
            if (qty > 0) item.Increase(qty); else item.Decrease(-qty);
            var tx = new StockTransaction
            {
                WarehouseId = item.WarehouseId, ProductId = item.ProductId, Type = type, Quantity = qty, BalanceAfter = item.Quantity,
                UnitCost = unitCost, Value = qty * unitCost, ReferenceCode = reference, Note = note, CreatedAt = at, CreatedBy = by
            };
            db.StockTransactions.Add(tx);
            return tx;
        }

        // ---- Tồn đầu kỳ: mỗi kho đang hoạt động có mọi sản phẩm; số dư hàng hoá đầu kỳ đối ứng vốn chủ sở hữu ----
        var openingAt = start.AddHours(8);
        decimal openingValue = 0;
        foreach (var w in activeWhs)
            foreach (var p in products)
            {
                var item = StockItem.Create(w.Id, p.Id);
                stock[(w.Id, p.Id)] = item;
                db.StockItems.Add(item);
                if (!p.IsActive) continue;
                var big = w == activeWhs[0] || w == activeWhs[1];
                var qty = Math.Max(1, (int)(p.ReorderLevel * (big ? 1.4 + rnd.NextDouble() * 1.6 : 0.6 + rnd.NextDouble())) + Unit(p));
                events.Add((openingAt, () => openingValue += Move(item, StockTransactionType.AdjustIncrease, qty, openingAt, "system", "TDK", "Tồn đầu kỳ").Value));
            }
        events.Add((openingAt.AddMinutes(1), () => Post(openingAt, JournalSource.Opening, "TDK", "Số dư đầu kỳ hàng hoá (vốn chủ sở hữu góp bằng hàng)", "mai.vu",
            JournalLine.Dr(Accounts.Inventory, openingValue), JournalLine.Cr(Accounts.OwnerCapital, openingValue))));

        // ---- Đơn mua: ~0,42 đơn/ngày; đơn > 50 triệu qua 2 cấp duyệt; ~18% giao làm 2 đợt ----
        var notes = new[] { null, null, null, "Giao hàng giờ hành chính", "Bổ sung tồn cuối quý", "Hàng cho dự án mở văn phòng mới", "Ưu tiên giao trước ngày 25", "Đã chốt giá qua email", "Mua theo đề xuất phòng IT" };
        var rejectReasons = new[] { "Giá cao hơn báo giá tháng trước, đề nghị đàm phán lại", "Chưa có đề xuất của phòng ban sử dụng", "Vượt ngân sách quý, để sang tháng sau", "Trùng với đơn đang chờ giao" };
        var pos = new List<PurchaseOrder>();
        var receipts = new List<GoodsReceipt>();
        var poCount = (int)(span * 0.42);
        for (var i = 0; i < poCount; i++)
        {
            var daysAgo = Math.Min(span - 3, (int)(span * Math.Pow(rnd.NextDouble(), 1.25)));
            var orderAt = now.Date.AddDays(-daysAgo).AddHours(8 + rnd.Next(9)).AddMinutes(rnd.Next(60));
            var catId = activeProducts[rnd.Next(activeProducts.Count)].CategoryId;
            var supplier = supByCat[catId][rnd.Next(supByCat[catId].Length)];
            var supCats = supByCat.Where(kv => kv.Value.Contains(supplier)).Select(kv => kv.Key).ToHashSet();
            var pool = activeProducts.Where(p => supCats.Contains(p.CategoryId)).OrderBy(_ => rnd.Next()).Take(rnd.Next(1, 6)).ToList();
            var by = staffs[rnd.Next(2)];
            var po = new PurchaseOrder
            {
                SupplierId = supplier.Id, WarehouseId = PickWh().Id, OrderDate = orderAt.Date, ExpectedDate = orderAt.Date.AddDays(rnd.Next(3, 15)),
                Note = notes[rnd.Next(notes.Length)], CreatedBy = by, CreatedAt = orderAt
            };
            po.SetLines(pool.Select(p => PurchaseOrderLine.Create(p.Id, Math.Max(1, p.ReorderLevel / 2 + rnd.Next(1, 4) * Unit(p)),
                Math.Round(baseCost[p.Sku] * Inflate(orderAt) * (decimal)(0.94 + rnd.NextDouble() * 0.08) / 100) * 100)));

            var submitAt = orderAt.AddHours(rnd.Next(1, 30));
            var approveAt = submitAt.AddHours(rnd.Next(2, 48));
            var finalAt = approveAt.AddHours(rnd.Next(2, 30));
            var receiveAt = finalAt.AddDays(rnd.Next(2, 9)).Date.AddHours(9 + rnd.Next(7));
            var roll = rnd.NextDouble();
            if (daysAgo <= 4 && roll < .45) { /* nháp */ }
            else if (submitAt > now || (daysAgo <= 12 && roll < .5)) { if (submitAt <= now) po.Submit(by, submitAt); }
            else
            {
                po.Submit(by, submitAt);
                var approver = approvers[rnd.Next(2)];
                if (roll < .07) po.Reject(approver, rejectReasons[rnd.Next(rejectReasons.Length)], approveAt);
                else if (approveAt > now) { }
                else
                {
                    po.Approve(approver, approveAt);
                    if (po.Status == PurchaseOrderStatus.AwaitingFinalApproval)
                    {
                        if (finalAt > now || (daysAgo <= 14 && rnd.NextDouble() < .75)) { pos.Add(po); continue; }
                        po.Approve("admin", finalAt, isAdmin: true);
                    }
                    if (roll < .12) po.Cancel();
                    else if (receiveAt <= now && !(daysAgo <= 25 && roll > .7))
                    {
                        var term = supplier.PaymentTermDays;
                        if ((rnd.NextDouble() < .18 || (daysAgo <= 30 && rnd.NextDouble() < .4)) && po.Lines.Count > 0)
                        {
                            // giao thiếu đợt 1, phần còn lại về sau (hoặc chốt thiếu)
                            var first = po.Lines.ToDictionary(l => l.ProductId, l => Math.Max(l.Quantity > 1 ? 1 : 0, (int)(l.Quantity * (0.4 + rnd.NextDouble() * 0.4))));
                            if (first.Values.All(v => v == 0)) first[po.Lines[0].ProductId] = po.Lines[0].Quantity;
                            receipts.Add(Receive(po, first, keepers[rnd.Next(2)], receiveAt, term, "Đợt 1 – NCC giao thiếu"));
                            var secondAt = receiveAt.AddDays(rnd.Next(3, 14));
                            if (po.Status == PurchaseOrderStatus.PartiallyReceived && secondAt <= now && !(daysAgo <= 30 && rnd.NextDouble() < .6))
                            {
                                if (rnd.NextDouble() < .2) po.CloseShort(keepers[rnd.Next(2)], "NCC báo hết hàng, chốt đơn ở số đã giao", secondAt);
                                else receipts.Add(Receive(po, po.Lines.Where(l => l.RemainingQuantity > 0).ToDictionary(l => l.ProductId, l => l.RemainingQuantity),
                                    keepers[rnd.Next(2)], secondAt, term, "Đợt 2 – giao nốt"));
                            }
                        }
                        else receipts.Add(Receive(po, po.Lines.ToDictionary(l => l.ProductId, l => l.Quantity), keepers[rnd.Next(2)], receiveAt, term, null));
                    }
                }
            }
            pos.Add(po);
        }
        GoodsReceipt Receive(PurchaseOrder po, Dictionary<int, int> qty, string keeper, DateTime at, int term, string? note)
        {
            var g = po.Receive(qty, keeper, at, term, note);
            g.PurchaseOrder = po; g.CreatedBy = keeper; g.CreatedAt = at;
            var supplier = sups.First(s => s.Id == po.SupplierId);
            events.Add((at, () =>
            {
                g.Code = Next($"PN{at:yyMM}-");
                foreach (var l in g.Lines) Move(stock[(po.WarehouseId, l.ProductId)], StockTransactionType.PurchaseReceipt, l.Quantity, at, keeper, g.Code, $"Nhập theo đơn {po.Code}", l.UnitCost);
                Post(at, JournalSource.GoodsReceipt, g.Code, $"Nhập kho {g.Code} theo đơn {po.Code} – {supplier.Name}", keeper,
                    JournalLine.Dr(Accounts.Inventory, g.TotalAmount), JournalLine.Cr(Accounts.Payable, g.TotalAmount, supplier.Code));
            }));
            return g;
        }
        // vài đơn thiết bị giá trị lớn (> 50 triệu) mấy ngày gần đây: đã qua trưởng phòng, đang chờ giám đốc duyệt cấp 2
        var bigItems = activeProducts.Where(p => p.CostPrice >= 5_000_000).ToList();
        for (var k = 0; k < 3; k++)
        {
            var orderAt = now.Date.AddDays(-rnd.Next(2, 7)).AddHours(9 + k);
            var item = bigItems[rnd.Next(bigItems.Count)];
            var supplier = supByCat[item.CategoryId][rnd.Next(supByCat[item.CategoryId].Length)];
            var po = new PurchaseOrder
            {
                SupplierId = supplier.Id, WarehouseId = activeWhs[k % 2].Id, OrderDate = orderAt.Date, ExpectedDate = orderAt.Date.AddDays(10),
                Note = k == 0 ? "Thiết bị cho văn phòng mới tầng 12" : "Thay máy cũ theo kế hoạch năm", CreatedBy = "staff", CreatedAt = orderAt
            };
            po.SetLines([PurchaseOrderLine.Create(item.Id, rnd.Next(4, 9), Math.Round(baseCost[item.Sku] * 0.97m / 100) * 100)]);
            po.Submit("staff", orderAt.AddHours(1));
            po.Approve(approvers[k % 2], orderAt.AddHours(5));
            pos.Add(po);
        }
        foreach (var g in pos.OrderBy(p => p.OrderDate).ThenBy(p => p.SubmittedAt ?? now).GroupBy(p => p.OrderDate.ToString("yyMM")))
        {
            var n = 0;
            foreach (var po in g) po.Code = $"PO{g.Key}-{++n:0000}";
        }
        pos = pos.OrderBy(p => p.Code).ToList();
        db.PurchaseOrders.AddRange(pos);

        // ---- Xuất dùng nội bộ cho phòng ban (Nợ 642 / Có 156) ----
        var depts = new[] { "Phòng Kế toán", "Phòng Kinh doanh", "Phòng IT", "Phòng Nhân sự", "Ban Giám đốc", "Dự án Hoà Lạc", "Dự án Nhơn Trạch", "Chi nhánh Đà Nẵng", "Bộ phận Kho vận" };
        var issueCount = (int)(span * 0.3);
        for (var i = 0; i < issueCount; i++)
        {
            var at = start.AddDays(3 + rnd.NextDouble() * (span - 3)).Date.AddHours(8 + rnd.Next(9)).AddMinutes(rnd.Next(60));
            if (at > now) continue;
            var w = PickWh();
            var p = activeProducts[rnd.Next(activeProducts.Count)];
            var want = Math.Max(1, (int)(Unit(p) * (0.3 + rnd.NextDouble() * 1.2)));
            var keeper = keepers[rnd.Next(2)];
            var dept = depts[rnd.Next(depts.Length)];
            events.Add((at, () =>
            {
                var item = stock[(w.Id, p.Id)];
                // kho đang dư nhiều thì phòng ban lấy nhiều hơn, để nhiều năm nhập mua không dồn thành tồn ảo
                var excess = item.Quantity - (int)(p.ReorderLevel * 1.2) - 2 * Unit(p);
                var qty = Math.Min(want + Math.Max(0, excess / 6), item.Quantity - 1);
                if (qty <= 0) return;
                var reference = Next($"PX{at:yyMM}-");
                var tx = Move(item, StockTransactionType.Issue, -qty, at, keeper, reference, $"Xuất cho {dept}");
                Post(at, JournalSource.StockIssue, reference, $"Xuất kho dùng nội bộ: {dept}", keeper,
                    JournalLine.Dr(Accounts.AdminExpense, -tx.Value), JournalLine.Cr(Accounts.Inventory, -tx.Value));
            }));
        }

        // ---- Chuyển kho: điều hàng từ kho lớn về kho nhỏ (không phát sinh bút toán: cùng TK 156) ----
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
                Move(src, StockTransactionType.TransferOut, -qty, at, keeper, reference, $"Chuyển đến {to.Name}");
                Move(stock[(to.Id, p.Id)], StockTransactionType.TransferIn, qty, at, keeper, reference, $"Nhận từ {from.Name}");
            }));
        }

        // ---- Kiểm kê cuối mỗi tháng: thừa Nợ 156 / Có 711, thiếu Nợ 811 / Có 156 ----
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
                    var reference = Next($"KK{at:yyMM}-");
                    var tx = Move(item, diff > 0 ? StockTransactionType.AdjustIncrease : StockTransactionType.AdjustDecrease, diff, at, "warehouse", reference, reason);
                    var v = Math.Abs(tx.Value);
                    if (diff > 0) Post(at, JournalSource.StockAdjust, reference, reason, "warehouse", JournalLine.Dr(Accounts.Inventory, v), JournalLine.Cr(Accounts.OtherIncome, v));
                    else Post(at, JournalSource.StockAdjust, reference, reason, "warehouse", JournalLine.Dr(Accounts.OtherExpense, v), JournalLine.Cr(Accounts.Inventory, v));
                }));
            }
        }

        // ---- Bán hàng: ~1,1 đơn/ngày, giá theo bảng giá tại ngày đặt (giá niêm yết các năm trước thấp hơn) ----
        var salesOrders = new List<SalesOrder>();
        var weighted = custWeight.Where(x => x.Weight > 0).SelectMany(x => Enumerable.Repeat(x.c, x.Weight)).ToList();
        var salesCount = (int)(span * 1.7);
        Product PriceView(Product p, DateTime at) => new()
        {
            Id = p.Id, Sku = p.Sku, Name = p.Name, CategoryId = p.CategoryId, Unit = p.Unit, CostPrice = p.CostPrice, VatRate = p.VatRate,
            SalePrice = PriceCalculator.Round100(p.SalePrice * Inflate(at))
        };
        for (var i = 0; i < salesCount; i++)
        {
            var daysAgo = (int)((span - 15) * Math.Pow(rnd.NextDouble(), 1.15)) + 4; // 3 ngày gần nhất để pha 3 (đơn đang xử lý)
            var at = now.Date.AddDays(-daysAgo).AddHours(8 + rnd.Next(9)).AddMinutes(rnd.Next(60));
            var customer = weighted[rnd.Next(weighted.Count)];
            var wh = rnd.NextDouble() < .85 ? custWh[customer.Id] : PickWh();
            var picks = activeProducts.OrderBy(_ => rnd.Next()).Take(rnd.Next(1, 5)).Select(p => (p, Qty: Math.Max(1, (int)(Unit(p) * (0.4 + rnd.NextDouble() * 1.1))))).ToList();
            var seller = sellers[rnd.Next(sellers.Length)];
            var keeper = keepers[rnd.Next(2)];
            var cancel = rnd.NextDouble() < .03;
            var manualDiscount = rnd.NextDouble() < .06;
            events.Add((at, () =>
            {
                var level = levels.FirstOrDefault(l => l.Id == customer.PriceLevelId);
                var lines = new List<SalesOrderLine>();
                var issues = new List<string>();
                foreach (var (p, want) in picks)
                {
                    var avail = stock[(wh.Id, p.Id)].Quantity;
                    // kho đang dư thì khách lấy nhiều hơn (đơn sỉ), để nhập mua nhiều năm không dồn thành tồn ảo
                    var excess = avail - (int)(p.ReorderLevel * 1.3) - 2 * Unit(p);
                    var qty = cancel ? want : Math.Min(want + Math.Max(0, excess / 3), avail - 1);
                    if (qty <= 0) continue;
                    var view = PriceView(p, at);
                    var price = PriceCalculator.PriceLine(view, qty, at, customer, level, rules);
                    var unit = price.UnitPrice;
                    var note = price.Note;
                    if (manualDiscount && lines.Count == 0)
                    {
                        unit = PriceCalculator.Round100(unit * 0.95m);
                        note = $"Sửa tay (chính sách {price.UnitPrice:N0}); {note}";
                        issues.Add($"{p.Sku}: Sửa giá thấp hơn chính sách");
                    }
                    if (unit < p.CostPrice) issues.Add($"{p.Sku}: Dưới giá vốn bình quân ({p.CostPrice:N0} ₫)");
                    lines.Add(SalesOrderLine.Create(p.Id, qty, view.SalePrice, price.UnitPrice, unit, p.VatRate, note.Length > 500 ? note[..500] : note));
                }
                if (lines.Count == 0) return;
                var so = new SalesOrder
                {
                    Code = Next($"SO{at:yyMM}-"), CustomerId = customer.Id, WarehouseId = wh.Id, OrderDate = at.Date, CreatedBy = seller, CreatedAt = at,
                    Note = rnd.NextDouble() < .15 ? "Giao trong giờ hành chính, gọi trước 30 phút" : null
                };
                var subtotal = lines.Sum(l => l.LineTotal);
                so.SetContent(lines, PriceCalculator.Fees(subtotal, at, customer, fees).Select(f => new SalesOrderFee { Name = f.Name, Amount = f.Amount, Note = f.Note }));
                salesOrders.Add(so);
                so.Confirm(seller, at.AddMinutes(20), issues);
                if (so.Status == SalesOrderStatus.PendingApproval) so.Approve(approvers[rnd.Next(2)], at.AddHours(1));
                if (cancel) { so.Cancel(); return; }
                var deliverAt = at.AddHours(2);
                var costs = new Dictionary<int, decimal>();
                foreach (var l in so.Lines)
                    costs[l.ProductId] = Move(stock[(wh.Id, l.ProductId)], StockTransactionType.SalesDelivery, -l.Quantity, deliverAt, keeper, so.Code, $"Giao cho {customer.Name}").UnitCost;
                so.Deliver(keeper, deliverAt, customer.PaymentTermDays, costs);
                Post(deliverAt, JournalSource.SalesDelivery, so.Code, $"Doanh thu đơn {so.Code} – {customer.Name}", keeper,
                    JournalLine.Dr(Accounts.Receivable, so.TotalAmount, customer.Code), JournalLine.Cr(Accounts.Revenue, so.Subtotal + so.FeeAmount),
                    JournalLine.Cr(Accounts.VatOutput, so.VatAmount));
                Post(deliverAt, JournalSource.SalesDelivery, so.Code, $"Giá vốn đơn {so.Code}", keeper,
                    JournalLine.Dr(Accounts.Cogs, so.CostAmount), JournalLine.Cr(Accounts.Inventory, so.CostAmount));
            }));
        }

        // ---- Vài mặt hàng bị xuất mạnh mấy ngày gần đây nên tổng tồn xuống dưới ngưỡng (để có cảnh báo và đề xuất mua) ----
        foreach (var p in activeProducts.Where(p => p.ReorderLevel >= 8 && p.CostPrice < 1_500_000).OrderBy(_ => rnd.Next()).Take(7).ToList())
        {
            var at = now.Date.AddDays(-rnd.Next(1, 4)).AddHours(14);
            var dept = depts[rnd.Next(depts.Length)];
            foreach (var w in activeWhs)
            {
                var target = (int)(p.ReorderLevel * (0.05 + rnd.NextDouble() * 0.12));
                events.Add((at, () =>
                {
                    var item = stock[(w.Id, p.Id)];
                    if (item.Quantity <= target) return;
                    var reference = Next($"PX{at:yyMM}-");
                    var tx = Move(item, StockTransactionType.Issue, target - item.Quantity, at, "warehouse", reference, $"Xuất gấp cho {dept}");
                    Post(at, JournalSource.StockIssue, reference, $"Xuất kho dùng nội bộ: {dept}", "warehouse",
                        JournalLine.Dr(Accounts.AdminExpense, -tx.Value), JournalLine.Cr(Accounts.Inventory, -tx.Value));
                }));
            }
        }

        foreach (var e in events.OrderBy(e => e.At)) e.Apply();

        // ---- Phiếu chi: trả từng phiếu nhập (1–2 đợt); nợ cũ đã tất toán, chừa dư nợ và quá hạn ở các tháng gần đây ----
        // chi/thu tiền mặt chỉ cho khoản dưới 20 triệu (quy định thanh toán không dùng tiền mặt)
        string Method(decimal amount) => amount < 20_000_000 && rnd.NextDouble() < .3 ? "Tiền mặt" : "Chuyển khoản";
        var payments = new List<SupplierPayment>();
        foreach (var g in receipts)
        {
            var supplier = sups.First(s => s.Id == g.SupplierId);
            var roll = rnd.NextDouble();
            var share = g.DueDate < now.AddDays(-120) ? 1m : g.DueDate < now.AddDays(-30) ? (roll < .85 ? 1m : .5m)
                : g.DueDate < now ? (roll < .55 ? 1m : roll < .8 ? .5m : 0m) : (roll < .3 ? .5m : 0m);
            if (share == 0) continue;
            var parts = share == 1m && g.TotalAmount > 20_000_000 && roll < .6 ? 2 : 1;
            var term = supplier.PaymentTermDays;
            var paid = 0m;
            for (var k = 1; k <= parts; k++)
            {
                var amount = k == parts ? (share == 1m ? g.TotalAmount : Math.Round(g.TotalAmount * share / 1000) * 1000) - paid : Math.Round(g.TotalAmount * share / parts / 1000) * 1000;
                if (amount <= 0) continue;
                var at = g.ReceivedAt.AddDays(Math.Min(term, 5 + rnd.Next(Math.Max(1, term))) * k / parts + 1).Date.AddHours(10);
                if (at > now) at = now.Date.AddHours(-14);
                paid += amount;
                g.Allocate(amount);
                var pay = new SupplierPayment
                {
                    SupplierId = g.SupplierId, Amount = amount, PaidAt = at, Method = Method(amount), CreatedBy = "mai.vu", CreatedAt = at,
                    Note = parts > 1 ? $"Thanh toán đợt {k}/{parts} phiếu nhập {g.Code}" : share < 1 ? $"Tạm ứng 50% phiếu nhập {g.Code}" : $"Thanh toán phiếu nhập {g.Code}"
                };
                pay.Allocations.Add(new PaymentAllocation { GoodsReceipt = g, Amount = amount });
                payments.Add(pay);
            }
        }
        foreach (var grp in payments.OrderBy(p => p.PaidAt).GroupBy(p => p.PaidAt.ToString("yyMM")))
        {
            var n = 0;
            foreach (var pay in grp)
            {
                pay.Code = $"PC{grp.Key}-{++n:0000}";
                Post(pay.PaidAt, JournalSource.SupplierPayment, pay.Code, $"Chi trả {sups.First(s => s.Id == pay.SupplierId).Name} ({pay.Method})", "mai.vu",
                    JournalLine.Dr(Accounts.Payable, pay.Amount, sups.First(s => s.Id == pay.SupplierId).Code), JournalLine.Cr(Accounts.ForMethod(pay.Method), pay.Amount));
            }
        }

        // ---- Phiếu thu: khách trả theo đơn; khách nhỏ hay trả chậm, có nợ quá hạn ----
        var custReceipts = new List<CustomerReceipt>();
        foreach (var so in salesOrders.Where(o => o.Status == SalesOrderStatus.Delivered))
        {
            var customer = customers.First(c => c.Id == so.CustomerId);
            var due = so.DueDate!.Value;
            var slow = customer.CreditLimit < 200_000_000;
            var roll = rnd.NextDouble();
            var share = due < now.AddDays(-120) ? 1m : due < now.AddDays(-30) ? (roll < (slow ? .7 : .9) ? 1m : .5m)
                : due < now ? (roll < (slow ? .35 : .6) ? 1m : roll < .8 ? .5m : 0m) : (roll < .25 ? .5m : roll < .4 ? 1m : 0m);
            if (share == 0) continue;
            var parts = share == 1m && so.TotalAmount > 30_000_000 && roll < .5 ? 2 : 1;
            var received = 0m;
            for (var k = 1; k <= parts; k++)
            {
                var amount = k == parts ? (share == 1m ? so.TotalAmount : Math.Round(so.TotalAmount * share / 1000) * 1000) - received : Math.Round(so.TotalAmount * share / parts / 1000) * 1000;
                if (amount <= 0) continue;
                var late = slow ? rnd.Next(0, 25) : rnd.Next(-5, 8);
                var at = so.DeliveredAt!.Value.AddDays(Math.Max(1, customer.PaymentTermDays * k / parts + late)).Date.AddHours(15);
                if (at > now) at = now.Date.AddHours(-10);
                received += amount;
                so.Allocate(amount);
                var rc = new CustomerReceipt
                {
                    CustomerId = so.CustomerId, Amount = amount, ReceivedAt = at, Method = Method(amount),
                    CreatedBy = "mai.vu", CreatedAt = at,
                    Note = parts > 1 ? $"Thu đợt {k}/{parts} đơn {so.Code}" : share < 1 ? $"Khách trả trước 50% đơn {so.Code}" : $"Thu tiền đơn {so.Code}"
                };
                rc.Allocations.Add(new ReceiptAllocation { SalesOrder = so, Amount = amount });
                custReceipts.Add(rc);
            }
        }
        foreach (var grp in custReceipts.OrderBy(p => p.ReceivedAt).GroupBy(p => p.ReceivedAt.ToString("yyMM")))
        {
            var n = 0;
            foreach (var rc in grp)
            {
                rc.Code = $"PT{grp.Key}-{++n:0000}";
                var customer = customers.First(c => c.Id == rc.CustomerId);
                Post(rc.ReceivedAt, JournalSource.CustomerReceipt, rc.Code, $"Thu tiền {customer.Name} ({rc.Method})", "mai.vu",
                    JournalLine.Dr(Accounts.ForMethod(rc.Method), rc.Amount), JournalLine.Cr(Accounts.Receivable, rc.Amount, customer.Code));
            }
        }

        // ---- Đơn bán đang xử lý (3 ngày gần nhất): kiểm chính sách thật (hạn mức, nợ quá hạn, dưới giá vốn) ----
        var exposure = salesOrders.Where(o => o.Status == SalesOrderStatus.Delivered).GroupBy(o => o.CustomerId)
            .ToDictionary(g => g.Key, g => (Open: g.Sum(o => o.OpenAmount), Overdue: g.Where(o => o.DueDate < now.Date).Sum(o => o.OpenAmount)));
        var recentCustomers = customers.Where(c => c.IsActive).OrderByDescending(c => exposure.GetValueOrDefault(c.Id).Overdue).Take(6)
            .Concat(customers.Where(c => c.IsActive).OrderBy(_ => rnd.Next()).Take(8)).Distinct().ToList();
        var recentAts = recentCustomers.Select(_ => now.AddHours(-rnd.Next(2, 70))).OrderBy(x => x).ToList();
        foreach (var (customer, at) in recentCustomers.Zip(recentAts))
        {
            var wh = custWh[customer.Id];
            var level = levels.FirstOrDefault(l => l.Id == customer.PriceLevelId);
            // đơn đang xử lý chỉ đặt trong phạm vi tồn của kho xuất, để bấm giao thử trên demo được
            var lines = activeProducts.Where(p => stock[(wh.Id, p.Id)].Quantity > 2).OrderBy(_ => rnd.Next()).Take(rnd.Next(1, 4)).Select(p =>
            {
                var qty = Math.Min(stock[(wh.Id, p.Id)].Quantity - 1, Math.Max(1, (int)(Unit(p) * (0.5 + rnd.NextDouble()))));
                var price = PriceCalculator.PriceLine(p, qty, at, customer, level, rules);
                return SalesOrderLine.Create(p.Id, qty, p.SalePrice, price.UnitPrice, price.UnitPrice, p.VatRate, price.Note);
            }).ToList();
            var so = new SalesOrder
            {
                Code = Next($"SO{at:yyMM}-"), CustomerId = customer.Id, WarehouseId = wh.Id, OrderDate = at.Date,
                CreatedBy = sellers[rnd.Next(sellers.Length)], CreatedAt = at
            };
            so.SetContent(lines, PriceCalculator.Fees(lines.Sum(l => l.LineTotal), at, customer, fees).Select(f => new SalesOrderFee { Name = f.Name, Amount = f.Amount, Note = f.Note }));
            salesOrders.Add(so);
            if (rnd.NextDouble() < .25) continue; // nháp
            var (open, overdue) = exposure.GetValueOrDefault(customer.Id);
            var issues = new List<string>();
            if (customer.CreditLimit > 0 && open + so.TotalAmount > customer.CreditLimit)
                issues.Add($"Vượt hạn mức công nợ: đang nợ {open:N0} ₫ + đơn này {so.TotalAmount:N0} ₫ > hạn mức {customer.CreditLimit:N0} ₫");
            if (overdue > 0) issues.Add($"Khách đang có nợ quá hạn {overdue:N0} ₫");
            foreach (var l in so.Lines.Where(l => l.UnitPrice < products.First(p => p.Id == l.ProductId).CostPrice))
                issues.Add($"{products.First(p => p.Id == l.ProductId).Sku}: Dưới giá vốn bình quân");
            so.Confirm(so.CreatedBy!, at.AddMinutes(15), issues);
            exposure[customer.Id] = (open + so.TotalAmount, overdue);
        }
        // ---- Nộp thuế GTGT đầu ra của từng quý vào ngày 20 tháng đầu quý sau (mô hình đơn giản: hàng mua không tách VAT đầu vào) ----
        for (var q = new DateTime(start.Year, 1, 1, 0, 0, 0, DateTimeKind.Utc); ; q = q.AddMonths(3))
        {
            var payAt = q.AddMonths(3).AddDays(19).AddHours(10);
            if (payAt > now) break;
            var vat = journals.Where(j => j.Source == JournalSource.SalesDelivery && j.Date >= q && j.Date < q.AddMonths(3)).SelectMany(j => j.Lines)
                .Where(l => l.AccountCode == Accounts.VatOutput).Sum(l => l.Credit - l.Debit);
            Post(payAt, JournalSource.Manual, null, $"Nộp thuế GTGT quý {(q.Month - 1) / 3 + 1}/{q.Year}", "mai.vu",
                JournalLine.Dr(Accounts.VatOutput, vat), JournalLine.Cr(Accounts.Bank, vat));
        }

        // ---- Quỹ tiền mặt: cuối mỗi tháng rút tiền gửi về quỹ khi quỹ thấp, nộp bớt vào ngân hàng khi quỹ dư ----
        decimal Delta(JournalEntry j, string acc) => j.Lines.Where(l => l.AccountCode == acc).Sum(l => l.Debit - l.Credit);
        var cash = 0m;
        var byDate = journals.OrderBy(j => j.Date).ToList();
        var idx = 0;
        for (var d = new DateTime(start.Year, start.Month, 1, 0, 0, 0, DateTimeKind.Utc).AddMonths(1); ; d = d.AddMonths(1))
        {
            var at = d.AddDays(-1).AddHours(16);
            if (at > now) break;
            while (idx < byDate.Count && byDate[idx].Date < at) cash += Delta(byDate[idx++], Accounts.Cash);
            // tháng sau chi tiền mặt bao nhiêu thì giữ ngần ấy trong quỹ, cộng một khoản dự phòng
            var nextOut = byDate.Where(j => j.Date >= at && j.Date < at.AddMonths(1)).Sum(j => Math.Max(0, -Delta(j, Accounts.Cash)));
            var target = Math.Ceiling((nextOut + 50_000_000) / 10_000_000) * 10_000_000;
            if (cash < target)
                Post(at, JournalSource.Manual, null, "Rút tiền gửi ngân hàng về quỹ tiền mặt", "mai.vu",
                    JournalLine.Dr(Accounts.Cash, target - cash), JournalLine.Cr(Accounts.Bank, target - cash));
            else if (cash > target + 200_000_000)
                Post(at, JournalSource.Manual, null, "Nộp tiền mặt vào tài khoản ngân hàng", "mai.vu",
                    JournalLine.Dr(Accounts.Bank, cash - target), JournalLine.Cr(Accounts.Cash, cash - target));
            else continue;
            cash = target;
        }

        // ---- Vốn góp bằng tiền đầu kỳ: đủ để tiền gửi ngân hàng không lúc nào âm (giữ tối thiểu 300 triệu) ----
        var bank = 0m;
        var minBank = 0m;
        foreach (var j in journals.OrderBy(j => j.Date)) { bank += Delta(j, Accounts.Bank); minBank = Math.Min(minBank, bank); }
        var capital = Math.Max(1_000_000_000m, Math.Ceiling((300_000_000 - minBank) / 100_000_000) * 100_000_000);
        Post(openingAt, JournalSource.Opening, "TDK", "Chủ sở hữu góp vốn bằng tiền gửi ngân hàng", "mai.vu",
            JournalLine.Dr(Accounts.Bank, capital), JournalLine.Cr(Accounts.OwnerCapital, capital));

        // ---- Số bút toán theo tháng, đúng thứ tự thời gian ----
        foreach (var grp in journals.OrderBy(j => j.Date).GroupBy(j => j.Date.ToString("yyMM")))
        {
            var n = 0;
            foreach (var j in grp) j.Code = $"BT{grp.Key}-{++n:00000}";
        }

        db.GoodsReceipts.AddRange(receipts.OrderBy(g => g.ReceivedAt));
        db.SalesOrders.AddRange(salesOrders.OrderBy(o => o.CreatedAt));
        db.SupplierPayments.AddRange(payments.OrderBy(p => p.PaidAt));
        db.CustomerReceipts.AddRange(custReceipts.OrderBy(p => p.ReceivedAt));
        db.JournalEntries.AddRange(journals.OrderBy(j => j.Date));

        // ---- Khoá sổ các tháng đã quyết toán (tới cuối tháng trước tháng trước) ----
        for (var d = new DateTime(start.Year, start.Month, 1); d < new DateTime(now.Year, now.Month, 1).AddMonths(-1); d = d.AddMonths(1))
            db.AccountingPeriods.Add(new AccountingPeriod { Year = d.Year, Month = d.Month, ClosedBy = "mai.vu", ClosedAt = d.AddMonths(1).AddDays(4).AddHours(17) });

        await db.SaveChangesAsync(ct);
    }

    private static Supplier S(string code, string name, string tax, string phone, string? email, string address, int term, bool active = true) =>
        new() { Code = code, Name = name, TaxCode = tax, Phone = phone, Email = email, Address = address, PaymentTermDays = term, IsActive = active };

    private static Product P(string sku, string name, Category c, string unit, decimal cost, decimal sale, int reorder, bool active = true, int vat = 10) =>
        new() { Sku = sku, Name = name, CategoryId = c.Id, Unit = unit, CostPrice = cost, SalePrice = sale, ReorderLevel = reorder, IsActive = active, VatRate = vat };
}
