using System.Linq.Expressions;

namespace MiniErp.Application.Features.Warehouses;

public record WarehouseDto(int Id, string Code, string Name, string? Address, bool IsActive, int TotalQuantity, DateTime CreatedAt);

public record GetWarehousesQuery : PagedRequest, IRequest<PagedResult<WarehouseDto>>
{
    public bool? IsActive { get; init; }
}
public record GetWarehouseByIdQuery(int Id) : IRequest<WarehouseDto>;
public record CreateWarehouseCommand(string Code, string Name, string? Address, bool IsActive) : IRequest<WarehouseDto>;
public record UpdateWarehouseCommand(int Id, string Code, string Name, string? Address, bool IsActive) : IRequest<WarehouseDto>;
public record DeleteWarehouseCommand(int Id) : IRequest;

public class CreateWarehouseValidator : AbstractValidator<CreateWarehouseCommand>
{
    public CreateWarehouseValidator()
    {
        RuleFor(x => x.Code).NotEmpty().MaximumLength(20).Matches("^[A-Za-z0-9_-]+$");
        RuleFor(x => x.Name).NotEmpty().MaximumLength(100);
        RuleFor(x => x.Address).MaximumLength(300);
    }
}
public class UpdateWarehouseValidator : AbstractValidator<UpdateWarehouseCommand>
{
    public UpdateWarehouseValidator()
    {
        RuleFor(x => x.Code).NotEmpty().MaximumLength(20).Matches("^[A-Za-z0-9_-]+$");
        RuleFor(x => x.Name).NotEmpty().MaximumLength(100);
        RuleFor(x => x.Address).MaximumLength(300);
    }
}

public class WarehouseHandlers(IAppDbContext db) :
    IRequestHandler<GetWarehousesQuery, PagedResult<WarehouseDto>>,
    IRequestHandler<GetWarehouseByIdQuery, WarehouseDto>,
    IRequestHandler<CreateWarehouseCommand, WarehouseDto>,
    IRequestHandler<UpdateWarehouseCommand, WarehouseDto>,
    IRequestHandler<DeleteWarehouseCommand>
{
    private Dictionary<string, Expression<Func<Warehouse, object>>> Sort => new()
    {
        ["id"] = x => x.Id, ["code"] = x => x.Code, ["name"] = x => x.Name,
        ["totalQuantity"] = x => db.StockItems.Where(s => s.WarehouseId == x.Id).Sum(s => (int?)s.Quantity) ?? 0
    };

    private Expression<Func<Warehouse, WarehouseDto>> ToDto => w => new WarehouseDto(
        w.Id, w.Code, w.Name, w.Address, w.IsActive,
        db.StockItems.Where(s => s.WarehouseId == w.Id).Sum(s => (int?)s.Quantity) ?? 0, w.CreatedAt);

    public Task<PagedResult<WarehouseDto>> Handle(GetWarehousesQuery r, CancellationToken ct)
    {
        var q = db.Warehouses.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(r.Search)) q = q.Where(x => x.Code.Contains(r.Search) || x.Name.Contains(r.Search));
        if (r.IsActive.HasValue) q = q.Where(x => x.IsActive == r.IsActive);
        return q.OrderByKey(r.SortBy, r.SortDesc, Sort, "id").Select(ToDto).ToPagedAsync(r, ct);
    }

    public async Task<WarehouseDto> Handle(GetWarehouseByIdQuery r, CancellationToken ct) =>
        await db.Warehouses.AsNoTracking().Where(x => x.Id == r.Id).Select(ToDto).FirstOrDefaultAsync(ct)
        ?? throw new NotFoundException("Warehouse", r.Id);

    public async Task<WarehouseDto> Handle(CreateWarehouseCommand r, CancellationToken ct)
    {
        var code = await UniqueCode(r.Code, null, ct);
        var e = new Warehouse { Code = code, Name = r.Name.Trim(), Address = r.Address, IsActive = r.IsActive };
        db.Warehouses.Add(e);
        await db.SaveChangesAsync(ct);
        return await Handle(new GetWarehouseByIdQuery(e.Id), ct);
    }

    public async Task<WarehouseDto> Handle(UpdateWarehouseCommand r, CancellationToken ct)
    {
        var e = await db.Warehouses.FindAsync([r.Id], ct) ?? throw new NotFoundException("Warehouse", r.Id);
        e.Code = await UniqueCode(r.Code, r.Id, ct);
        e.Name = r.Name.Trim(); e.Address = r.Address; e.IsActive = r.IsActive;
        await db.SaveChangesAsync(ct);
        return await Handle(new GetWarehouseByIdQuery(e.Id), ct);
    }

    public async Task Handle(DeleteWarehouseCommand r, CancellationToken ct)
    {
        var e = await db.Warehouses.FindAsync([r.Id], ct) ?? throw new NotFoundException("Warehouse", r.Id);
        if (await db.StockTransactions.AnyAsync(t => t.WarehouseId == r.Id, ct) || await db.PurchaseOrders.AnyAsync(p => p.WarehouseId == r.Id, ct))
            throw new ConflictException("Kho đã phát sinh giao dịch, chỉ có thể ngừng hoạt động.");
        db.Warehouses.Remove(e);
        await db.SaveChangesAsync(ct);
    }

    private async Task<string> UniqueCode(string code, int? id, CancellationToken ct)
    {
        var c = code.Trim().ToUpperInvariant();
        if (await db.Warehouses.AnyAsync(w => w.Code == c && w.Id != id, ct)) throw new ConflictException($"Mã kho '{c}' đã tồn tại.");
        return c;
    }
}
