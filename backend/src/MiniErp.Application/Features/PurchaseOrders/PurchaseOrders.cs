using System.Linq.Expressions;
using MiniErp.Application.Features.Inventory;

namespace MiniErp.Application.Features.PurchaseOrders;

public record PurchaseOrderLineDto(int Id, int ProductId, string Sku, string ProductName, string Unit, int Quantity, decimal UnitPrice, decimal LineTotal);
public record PurchaseOrderDto(int Id, string Code, int SupplierId, string SupplierName, int WarehouseId, string WarehouseName,
    DateTime OrderDate, DateTime? ExpectedDate, PurchaseOrderStatus Status, decimal TotalAmount, string? Note,
    string? CreatedBy, string? SubmittedBy, DateTime? SubmittedAt, string? ApprovedBy, DateTime? ApprovedAt,
    string? RejectReason, string? ReceivedBy, DateTime? ReceivedAt, IReadOnlyList<PurchaseOrderLineDto> Lines);
public record PurchaseOrderListItem(int Id, string Code, string SupplierName, string WarehouseName, DateTime OrderDate,
    PurchaseOrderStatus Status, decimal TotalAmount, int LineCount, string? CreatedBy);

public record GetPurchaseOrdersQuery : PagedRequest, IRequest<PagedResult<PurchaseOrderListItem>>
{
    public PurchaseOrderStatus? Status { get; init; }
    public int? SupplierId { get; init; }
    public DateTime? From { get; init; }
    public DateTime? To { get; init; }
}
public record GetPurchaseOrderByIdQuery(int Id) : IRequest<PurchaseOrderDto>;
public record PurchaseOrderLineInput(int ProductId, int Quantity, decimal UnitPrice);
public record SavePurchaseOrderModel(int SupplierId, int WarehouseId, DateTime OrderDate, DateTime? ExpectedDate,
    string? Note, IReadOnlyList<PurchaseOrderLineInput> Lines);
public record CreatePurchaseOrderCommand(SavePurchaseOrderModel Model) : IRequest<PurchaseOrderDto>;
public record UpdatePurchaseOrderCommand(int Id, SavePurchaseOrderModel Model) : IRequest<PurchaseOrderDto>;
public record DeletePurchaseOrderCommand(int Id) : IRequest;

public enum PurchaseOrderAction { Submit, Approve, Reject, Reopen, Cancel, Receive }
public record ChangePurchaseOrderStatusCommand(int Id, PurchaseOrderAction Action, string? Reason = null) : IRequest<PurchaseOrderDto>;

public class SavePurchaseOrderModelValidator : AbstractValidator<SavePurchaseOrderModel>
{
    public SavePurchaseOrderModelValidator()
    {
        RuleFor(x => x.SupplierId).GreaterThan(0);
        RuleFor(x => x.WarehouseId).GreaterThan(0);
        RuleFor(x => x.ExpectedDate).GreaterThanOrEqualTo(x => x.OrderDate).When(x => x.ExpectedDate.HasValue);
        RuleFor(x => x.Note).MaximumLength(500);
        RuleFor(x => x.Lines).NotEmpty().WithMessage("Đơn phải có ít nhất 1 dòng hàng.");
        RuleForEach(x => x.Lines).ChildRules(l =>
        {
            l.RuleFor(x => x.ProductId).GreaterThan(0);
            l.RuleFor(x => x.Quantity).GreaterThan(0);
            l.RuleFor(x => x.UnitPrice).GreaterThanOrEqualTo(0);
        });
    }
}
public class CreatePurchaseOrderValidator : AbstractValidator<CreatePurchaseOrderCommand>
{
    public CreatePurchaseOrderValidator() => RuleFor(x => x.Model).SetValidator(new SavePurchaseOrderModelValidator());
}
public class UpdatePurchaseOrderValidator : AbstractValidator<UpdatePurchaseOrderCommand>
{
    public UpdatePurchaseOrderValidator() => RuleFor(x => x.Model).SetValidator(new SavePurchaseOrderModelValidator());
}

public class PurchaseOrderHandlers(IAppDbContext db, ICurrentUser user, IDateTimeProvider clock, InventoryPoster poster, ICacheService cache) :
    IRequestHandler<GetPurchaseOrdersQuery, PagedResult<PurchaseOrderListItem>>,
    IRequestHandler<GetPurchaseOrderByIdQuery, PurchaseOrderDto>,
    IRequestHandler<CreatePurchaseOrderCommand, PurchaseOrderDto>,
    IRequestHandler<UpdatePurchaseOrderCommand, PurchaseOrderDto>,
    IRequestHandler<DeletePurchaseOrderCommand>,
    IRequestHandler<ChangePurchaseOrderStatusCommand, PurchaseOrderDto>
{
    private static readonly Dictionary<string, Expression<Func<PurchaseOrder, object>>> Sort = new()
    {
        ["id"] = x => x.Id, ["code"] = x => x.Code, ["orderDate"] = x => x.OrderDate, ["status"] = x => x.Status,
        ["totalAmount"] = x => x.TotalAmount, ["supplierName"] = x => x.Supplier!.Name
    };

    public Task<PagedResult<PurchaseOrderListItem>> Handle(GetPurchaseOrdersQuery r, CancellationToken ct)
    {
        var src = db.PurchaseOrders.AsNoTracking().AsQueryable();
        if (r.Status.HasValue) src = src.Where(p => p.Status == r.Status);
        if (r.SupplierId.HasValue) src = src.Where(p => p.SupplierId == r.SupplierId);
        if (r.From.HasValue) src = src.Where(p => p.OrderDate >= r.From);
        if (r.To.HasValue) src = src.Where(p => p.OrderDate < r.To.Value.Date.AddDays(1));
        if (!string.IsNullOrWhiteSpace(r.Search)) src = src.Where(p => p.Code.Contains(r.Search) || p.Supplier!.Name.Contains(r.Search));
        return src.OrderByKey(r.SortBy, r.SortBy == null || r.SortDesc, Sort, "id")
            .Select(p => new PurchaseOrderListItem(p.Id, p.Code, p.Supplier!.Name, p.Warehouse!.Name, p.OrderDate,
                p.Status, p.TotalAmount, p.Lines.Count, p.CreatedBy))
            .ToPagedAsync(r, ct);
    }

    public async Task<PurchaseOrderDto> Handle(GetPurchaseOrderByIdQuery r, CancellationToken ct)
    {
        var p = await db.PurchaseOrders.AsNoTracking().Include(x => x.Supplier).Include(x => x.Warehouse)
            .Include(x => x.Lines).ThenInclude(l => l.Product)
            .FirstOrDefaultAsync(x => x.Id == r.Id, ct) ?? throw new NotFoundException("PurchaseOrder", r.Id);
        return new PurchaseOrderDto(p.Id, p.Code, p.SupplierId, p.Supplier!.Name, p.WarehouseId, p.Warehouse!.Name, p.OrderDate,
            p.ExpectedDate, p.Status, p.TotalAmount, p.Note, p.CreatedBy, p.SubmittedBy, p.SubmittedAt, p.ApprovedBy, p.ApprovedAt,
            p.RejectReason, p.ReceivedBy, p.ReceivedAt,
            p.Lines.OrderBy(l => l.Id).Select(l => new PurchaseOrderLineDto(l.Id, l.ProductId, l.Product!.Sku, l.Product.Name,
                l.Product.Unit, l.Quantity, l.UnitPrice, l.LineTotal)).ToList());
    }

    public async Task<PurchaseOrderDto> Handle(CreatePurchaseOrderCommand r, CancellationToken ct)
    {
        await ValidateReferences(r.Model, ct);
        var po = new PurchaseOrder { Code = await NextCode(ct) };
        Apply(po, r.Model);
        db.PurchaseOrders.Add(po);
        await db.SaveChangesAsync(ct);
        return await Handle(new GetPurchaseOrderByIdQuery(po.Id), ct);
    }

    public async Task<PurchaseOrderDto> Handle(UpdatePurchaseOrderCommand r, CancellationToken ct)
    {
        var po = await Load(r.Id, ct);
        await ValidateReferences(r.Model, ct);
        db.PurchaseOrderLines.RemoveRange(po.Lines);
        Apply(po, r.Model);
        await db.SaveChangesAsync(ct);
        return await Handle(new GetPurchaseOrderByIdQuery(po.Id), ct);
    }

    public async Task Handle(DeletePurchaseOrderCommand r, CancellationToken ct)
    {
        var po = await Load(r.Id, ct);
        if (po.Status is not (PurchaseOrderStatus.Draft or PurchaseOrderStatus.Cancelled or PurchaseOrderStatus.Rejected))
            throw new ConflictException("Chỉ xoá được đơn ở trạng thái Draft, Rejected hoặc Cancelled.");
        db.PurchaseOrders.Remove(po);
        await db.SaveChangesAsync(ct);
    }

    public async Task<PurchaseOrderDto> Handle(ChangePurchaseOrderStatusCommand r, CancellationToken ct)
    {
        var now = clock.UtcNow;
        switch (r.Action)
        {
            case PurchaseOrderAction.Approve or PurchaseOrderAction.Reject
                when !user.IsInRole(UserRole.Admin) && !user.IsInRole(UserRole.Manager):
                throw new ForbiddenAccessException("Chỉ Manager / Admin được duyệt hoặc từ chối đơn.");
            case PurchaseOrderAction.Receive when !user.IsInRole(UserRole.Admin) && !user.IsInRole(UserRole.Warehouse):
                throw new ForbiddenAccessException("Chỉ thủ kho / Admin được nhập kho.");
        }

        if (r.Action == PurchaseOrderAction.Receive)
        {
            // Nhập kho: đổi trạng thái đơn + cộng tồn từng dòng + ghi sổ kho, tất cả trong 1 transaction.
            await db.ExecuteInTransactionAsync(async c =>
            {
                var po = await Load(r.Id, c);
                po.MarkReceived(user.UserName, now);
                foreach (var line in po.Lines)
                    await poster.PostAsync(po.WarehouseId, line.ProductId, line.Quantity, StockTransactionType.PurchaseReceipt, po.Code, null, c);
                await db.SaveChangesAsync(c);
                return true;
            }, ct);
        }
        else
        {
            var po = await Load(r.Id, ct);
            switch (r.Action)
            {
                case PurchaseOrderAction.Submit: po.Submit(user.UserName, now); break;
                case PurchaseOrderAction.Approve: po.Approve(user.UserName, now); break;
                case PurchaseOrderAction.Reject: po.Reject(user.UserName, r.Reason ?? "", now); break;
                case PurchaseOrderAction.Reopen: po.Reopen(); break;
                case PurchaseOrderAction.Cancel: po.Cancel(); break;
            }
            await db.SaveChangesAsync(ct);
        }
        await cache.InvalidateAsync(CacheAreas.Dashboard, ct);
        return await Handle(new GetPurchaseOrderByIdQuery(r.Id), ct);
    }

    private async Task<PurchaseOrder> Load(int id, CancellationToken ct) =>
        await db.PurchaseOrders.Include(p => p.Lines).FirstOrDefaultAsync(p => p.Id == id, ct)
        ?? throw new NotFoundException("PurchaseOrder", id);

    private static void Apply(PurchaseOrder po, SavePurchaseOrderModel m)
    {
        if (!po.IsEditable) throw new DomainException($"Đơn {po.Code} không còn ở trạng thái Draft nên không sửa được.");
        po.SupplierId = m.SupplierId; po.WarehouseId = m.WarehouseId; po.OrderDate = m.OrderDate.Date;
        po.ExpectedDate = m.ExpectedDate?.Date; po.Note = m.Note;
        po.SetLines(m.Lines.Select(l => PurchaseOrderLine.Create(l.ProductId, l.Quantity, l.UnitPrice)));
    }

    private async Task ValidateReferences(SavePurchaseOrderModel m, CancellationToken ct)
    {
        if (!await db.Suppliers.AnyAsync(s => s.Id == m.SupplierId && s.IsActive, ct)) throw new NotFoundException("Supplier", m.SupplierId);
        if (!await db.Warehouses.AnyAsync(w => w.Id == m.WarehouseId && w.IsActive, ct)) throw new NotFoundException("Warehouse", m.WarehouseId);
        var ids = m.Lines.Select(l => l.ProductId).Distinct().ToList();
        var found = await db.Products.CountAsync(p => ids.Contains(p.Id) && p.IsActive, ct);
        if (found != ids.Count) throw new NotFoundException("Product", string.Join(",", ids));
    }

    private async Task<string> NextCode(CancellationToken ct)
    {
        var prefix = $"PO{clock.UtcNow:yyMM}-";
        var last = await db.PurchaseOrders.Where(p => p.Code.StartsWith(prefix)).OrderByDescending(p => p.Code).Select(p => p.Code).FirstOrDefaultAsync(ct);
        var next = last == null ? 1 : int.Parse(last[prefix.Length..]) + 1;
        return $"{prefix}{next:0000}";
    }
}
