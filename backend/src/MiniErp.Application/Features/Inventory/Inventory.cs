using System.Linq.Expressions;
using MiniErp.Application.Features.Accounting;

namespace MiniErp.Application.Features.Inventory;

public record StockDto(int Id, int WarehouseId, string WarehouseName, int ProductId, string Sku, string ProductName,
    string Unit, int Quantity, int ReorderLevel, bool IsLowStock);
public record StockTransactionDto(int Id, DateTime CreatedAt, string WarehouseName, string Sku, string ProductName,
    StockTransactionType Type, int Quantity, int BalanceAfter, string? ReferenceCode, string? Note, string? CreatedBy,
    decimal UnitCost, decimal Value);

public record GetStockQuery : PagedRequest, IRequest<PagedResult<StockDto>>
{
    public int? WarehouseId { get; init; }
    public int? ProductId { get; init; }
    public bool LowStockOnly { get; init; }
}
public record GetStockTransactionsQuery : PagedRequest, IRequest<PagedResult<StockTransactionDto>>
{
    public int? WarehouseId { get; init; }
    public int? ProductId { get; init; }
    public StockTransactionType? Type { get; init; }
    public DateTime? From { get; init; }
    public DateTime? To { get; init; }
}

/// <summary>Điều chỉnh tồn (kiểm kê): Quantity dương = tăng, âm = giảm.</summary>
public record AdjustStockCommand(int WarehouseId, int ProductId, int Quantity, string Reason) : IRequest<StockTransactionDto>;
/// <summary>Xuất kho (cấp phát / bán): kiểm tra đủ tồn trước khi trừ.</summary>
public record IssueStockCommand(int WarehouseId, int ProductId, int Quantity, string? ReferenceCode, string? Note) : IRequest<StockTransactionDto>;
/// <summary>Chuyển kho: trừ kho nguồn + cộng kho đích trong cùng 1 transaction.</summary>
public record TransferStockCommand(int FromWarehouseId, int ToWarehouseId, int ProductId, int Quantity, string? Note) : IRequest<IReadOnlyList<StockTransactionDto>>;

public class AdjustStockValidator : AbstractValidator<AdjustStockCommand>
{
    public AdjustStockValidator()
    {
        RuleFor(x => x.Quantity).NotEqual(0);
        RuleFor(x => x.Reason).NotEmpty().MaximumLength(300);
    }
}
public class IssueStockValidator : AbstractValidator<IssueStockCommand>
{
    public IssueStockValidator() => RuleFor(x => x.Quantity).GreaterThan(0);
}
public class TransferStockValidator : AbstractValidator<TransferStockCommand>
{
    public TransferStockValidator()
    {
        RuleFor(x => x.Quantity).GreaterThan(0);
        RuleFor(x => x.ToWarehouseId).NotEqual(x => x.FromWarehouseId).WithMessage("Kho nguồn và kho đích phải khác nhau.");
    }
}

public class InventoryHandlers(IAppDbContext db, InventoryPoster poster, LedgerPoster ledger, IDateTimeProvider clock, ICacheService cache) :
    IRequestHandler<GetStockQuery, PagedResult<StockDto>>,
    IRequestHandler<GetStockTransactionsQuery, PagedResult<StockTransactionDto>>,
    IRequestHandler<AdjustStockCommand, StockTransactionDto>,
    IRequestHandler<IssueStockCommand, StockTransactionDto>,
    IRequestHandler<TransferStockCommand, IReadOnlyList<StockTransactionDto>>
{
    private static readonly Dictionary<string, Expression<Func<StockItem, object>>> StockSort = new()
    {
        ["id"] = x => x.Id, ["sku"] = x => x.Product!.Sku, ["productName"] = x => x.Product!.Name,
        ["warehouseName"] = x => x.Warehouse!.Name, ["quantity"] = x => x.Quantity
    };
    private static readonly Dictionary<string, Expression<Func<StockTransaction, object>>> TxSort = new()
    {
        ["id"] = x => x.Id, ["createdAt"] = x => x.CreatedAt, ["quantity"] = x => x.Quantity
    };

    public Task<PagedResult<StockDto>> Handle(GetStockQuery r, CancellationToken ct)
    {
        var q = db.StockItems.AsNoTracking();
        if (r.WarehouseId.HasValue) q = q.Where(x => x.WarehouseId == r.WarehouseId);
        if (r.ProductId.HasValue) q = q.Where(x => x.ProductId == r.ProductId);
        if (r.LowStockOnly) q = q.Where(x => x.Quantity <= x.Product!.ReorderLevel);
        if (!string.IsNullOrWhiteSpace(r.Search)) q = q.Where(x => x.Product!.Sku.Contains(r.Search) || x.Product.Name.Contains(r.Search));
        return q.OrderByKey(r.SortBy, r.SortDesc, StockSort, "id")
            .Select(s => new StockDto(s.Id, s.WarehouseId, s.Warehouse!.Name, s.ProductId, s.Product!.Sku, s.Product.Name,
                s.Product.Unit, s.Quantity, s.Product.ReorderLevel, s.Quantity <= s.Product.ReorderLevel))
            .ToPagedAsync(r, ct);
    }

    public Task<PagedResult<StockTransactionDto>> Handle(GetStockTransactionsQuery r, CancellationToken ct)
    {
        var src = db.StockTransactions.AsNoTracking().AsQueryable();
        if (r.WarehouseId.HasValue) src = src.Where(x => x.WarehouseId == r.WarehouseId);
        if (r.ProductId.HasValue) src = src.Where(x => x.ProductId == r.ProductId);
        if (r.Type.HasValue) src = src.Where(x => x.Type == r.Type);
        if (r.From.HasValue) src = src.Where(x => x.CreatedAt >= r.From);
        if (r.To.HasValue) src = src.Where(x => x.CreatedAt < r.To.Value.Date.AddDays(1));
        if (!string.IsNullOrWhiteSpace(r.Search))
            src = src.Where(x => x.Product!.Sku.Contains(r.Search) || x.Product.Name.Contains(r.Search) || (x.ReferenceCode != null && x.ReferenceCode.Contains(r.Search)));
        return src.OrderByKey(r.SortBy, r.SortDesc || r.SortBy == null, TxSort, "id").Select(Map).ToPagedAsync(r, ct);
    }

    public async Task<StockTransactionDto> Handle(AdjustStockCommand r, CancellationToken ct)
    {
        await EnsureExists(r.WarehouseId, r.ProductId, ct);
        var id = await db.ExecuteInTransactionAsync(async c =>
        {
            var tx = await poster.PostAsync(r.WarehouseId, r.ProductId, r.Quantity,
                r.Quantity > 0 ? StockTransactionType.AdjustIncrease : StockTransactionType.AdjustDecrease, null, r.Reason, c);
            // kiểm kê thừa: Nợ 156 / Có 711; thiếu, hư hỏng: Nợ 811 / Có 156
            var amount = Math.Abs(tx.Value);
            var reference = $"KK-{clock.UtcNow:yyyyMMddHHmmss}";
            tx.ReferenceCode = reference;
            if (r.Quantity > 0)
                await ledger.PostAsync(clock.UtcNow, JournalSource.StockAdjust, reference, $"Kiểm kê thừa: {r.Reason}", c,
                    JournalLine.Dr(Accounts.Inventory, amount), JournalLine.Cr(Accounts.OtherIncome, amount));
            else
                await ledger.PostAsync(clock.UtcNow, JournalSource.StockAdjust, reference, $"Kiểm kê thiếu: {r.Reason}", c,
                    JournalLine.Dr(Accounts.OtherExpense, amount), JournalLine.Cr(Accounts.Inventory, amount));
            await db.SaveChangesAsync(c);
            return tx.Id;
        }, ct);
        await cache.InvalidateAsync(CacheAreas.Dashboard, ct);
        return await Get(id, ct);
    }

    public async Task<StockTransactionDto> Handle(IssueStockCommand r, CancellationToken ct)
    {
        await EnsureExists(r.WarehouseId, r.ProductId, ct);
        var id = await db.ExecuteInTransactionAsync(async c =>
        {
            var reference = string.IsNullOrWhiteSpace(r.ReferenceCode) ? $"PX-{clock.UtcNow:yyyyMMddHHmmss}" : r.ReferenceCode.Trim();
            var tx = await poster.PostAsync(r.WarehouseId, r.ProductId, -r.Quantity, StockTransactionType.Issue, reference, r.Note, c);
            // xuất dùng nội bộ cho phòng ban: Nợ 642 / Có 156 theo giá vốn bình quân
            var amount = Math.Abs(tx.Value);
            await ledger.PostAsync(clock.UtcNow, JournalSource.StockIssue, reference, $"Xuất kho dùng nội bộ{(string.IsNullOrWhiteSpace(r.Note) ? "" : ": " + r.Note)}", c,
                JournalLine.Dr(Accounts.AdminExpense, amount), JournalLine.Cr(Accounts.Inventory, amount));
            await db.SaveChangesAsync(c);
            return tx.Id;
        }, ct);
        await cache.InvalidateAsync(CacheAreas.Dashboard, ct);
        return await Get(id, ct);
    }

    public async Task<IReadOnlyList<StockTransactionDto>> Handle(TransferStockCommand r, CancellationToken ct)
    {
        await EnsureExists(r.FromWarehouseId, r.ProductId, ct);
        await EnsureExists(r.ToWarehouseId, r.ProductId, ct);
        var reference = $"TRF-{DateTime.UtcNow:yyyyMMddHHmmss}";
        var ids = await db.ExecuteInTransactionAsync(async c =>
        {
            var outTx = await poster.PostAsync(r.FromWarehouseId, r.ProductId, -r.Quantity, StockTransactionType.TransferOut, reference, r.Note, c);
            var inTx = await poster.PostAsync(r.ToWarehouseId, r.ProductId, r.Quantity, StockTransactionType.TransferIn, reference, r.Note, c);
            await db.SaveChangesAsync(c);
            return new[] { outTx.Id, inTx.Id };
        }, ct);
        return await db.StockTransactions.AsNoTracking().Where(t => ids.Contains(t.Id)).OrderBy(t => t.Id).Select(Map).ToListAsync(ct);
    }

    private static readonly Expression<Func<StockTransaction, StockTransactionDto>> Map = t => new StockTransactionDto(
        t.Id, t.CreatedAt, t.Warehouse!.Name, t.Product!.Sku, t.Product.Name, t.Type, t.Quantity, t.BalanceAfter,
        t.ReferenceCode, t.Note, t.CreatedBy, t.UnitCost, t.Value);

    private async Task<StockTransactionDto> Get(int id, CancellationToken ct) =>
        await db.StockTransactions.AsNoTracking().Where(t => t.Id == id).Select(Map).FirstAsync(ct);

    private async Task EnsureExists(int warehouseId, int productId, CancellationToken ct)
    {
        if (!await db.Warehouses.AnyAsync(w => w.Id == warehouseId && w.IsActive, ct)) throw new NotFoundException("Warehouse", warehouseId);
        if (!await db.Products.AnyAsync(p => p.Id == productId, ct)) throw new NotFoundException("Product", productId);
    }
}
