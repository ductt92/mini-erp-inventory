using System.Linq.Expressions;

namespace MiniErp.Application.Features.Payments;

public record SupplierPaymentDto(int Id, string Code, int SupplierId, string SupplierName, decimal Amount, DateTime PaidAt,
    string? Method, string? Note, string? CreatedBy);

public record GetPaymentsQuery : PagedRequest, IRequest<PagedResult<SupplierPaymentDto>>
{
    public int? SupplierId { get; init; }
    public DateTime? From { get; init; }
    public DateTime? To { get; init; }
}
public record GetPaymentByIdQuery(int Id) : IRequest<SupplierPaymentDto>;
public record SavePaymentModel(int SupplierId, decimal Amount, DateTime PaidAt, string? Method, string? Note);
public record CreatePaymentCommand(SavePaymentModel Model) : IRequest<SupplierPaymentDto>;
public record UpdatePaymentCommand(int Id, SavePaymentModel Model) : IRequest<SupplierPaymentDto>;
public record DeletePaymentCommand(int Id) : IRequest;

public class SavePaymentModelValidator : AbstractValidator<SavePaymentModel>
{
    public SavePaymentModelValidator()
    {
        RuleFor(x => x.SupplierId).GreaterThan(0);
        RuleFor(x => x.Amount).GreaterThan(0);
        RuleFor(x => x.Method).MaximumLength(30);
        RuleFor(x => x.Note).MaximumLength(500);
    }
}
public class CreatePaymentValidator : AbstractValidator<CreatePaymentCommand>
{
    public CreatePaymentValidator() => RuleFor(x => x.Model).SetValidator(new SavePaymentModelValidator());
}
public class UpdatePaymentValidator : AbstractValidator<UpdatePaymentCommand>
{
    public UpdatePaymentValidator() => RuleFor(x => x.Model).SetValidator(new SavePaymentModelValidator());
}

public class PaymentHandlers(IAppDbContext db, IDateTimeProvider clock, ICacheService cache) :
    IRequestHandler<GetPaymentsQuery, PagedResult<SupplierPaymentDto>>,
    IRequestHandler<GetPaymentByIdQuery, SupplierPaymentDto>,
    IRequestHandler<CreatePaymentCommand, SupplierPaymentDto>,
    IRequestHandler<UpdatePaymentCommand, SupplierPaymentDto>,
    IRequestHandler<DeletePaymentCommand>
{
    private static readonly Dictionary<string, Expression<Func<SupplierPayment, object>>> Sort = new()
    {
        ["id"] = x => x.Id, ["code"] = x => x.Code, ["paidAt"] = x => x.PaidAt, ["amount"] = x => x.Amount,
        ["supplierName"] = x => x.Supplier!.Name
    };

    private static readonly Expression<Func<SupplierPayment, SupplierPaymentDto>> ToDto = p =>
        new SupplierPaymentDto(p.Id, p.Code, p.SupplierId, p.Supplier!.Name, p.Amount, p.PaidAt, p.Method, p.Note, p.CreatedBy);

    public Task<PagedResult<SupplierPaymentDto>> Handle(GetPaymentsQuery r, CancellationToken ct)
    {
        var q = db.SupplierPayments.AsNoTracking();
        if (r.SupplierId.HasValue) q = q.Where(x => x.SupplierId == r.SupplierId);
        if (r.From.HasValue) q = q.Where(x => x.PaidAt >= r.From);
        if (r.To.HasValue) q = q.Where(x => x.PaidAt < r.To.Value.Date.AddDays(1));
        if (!string.IsNullOrWhiteSpace(r.Search)) q = q.Where(x => x.Code.Contains(r.Search) || x.Supplier!.Name.Contains(r.Search));
        return q.OrderByKey(r.SortBy, r.SortBy == null || r.SortDesc, Sort, "id").Select(ToDto).ToPagedAsync(r, ct);
    }

    public async Task<SupplierPaymentDto> Handle(GetPaymentByIdQuery r, CancellationToken ct) =>
        await db.SupplierPayments.AsNoTracking().Where(x => x.Id == r.Id).Select(ToDto).FirstOrDefaultAsync(ct)
        ?? throw new NotFoundException("SupplierPayment", r.Id);

    public async Task<SupplierPaymentDto> Handle(CreatePaymentCommand r, CancellationToken ct)
    {
        await EnsureSupplier(r.Model.SupplierId, ct);
        await EnsureNotOverpaid(r.Model.SupplierId, r.Model.Amount, null, ct);
        var prefix = $"PC{clock.UtcNow:yyMM}-";
        var count = await db.SupplierPayments.CountAsync(p => p.Code.StartsWith(prefix), ct);
        var e = new SupplierPayment { Code = $"{prefix}{count + 1:0000}" };
        Apply(e, r.Model);
        db.SupplierPayments.Add(e);
        await db.SaveChangesAsync(ct);
        await cache.InvalidateAsync(CacheAreas.Dashboard, ct);
        return await Handle(new GetPaymentByIdQuery(e.Id), ct);
    }

    public async Task<SupplierPaymentDto> Handle(UpdatePaymentCommand r, CancellationToken ct)
    {
        var e = await db.SupplierPayments.FindAsync([r.Id], ct) ?? throw new NotFoundException("SupplierPayment", r.Id);
        await EnsureSupplier(r.Model.SupplierId, ct);
        await EnsureNotOverpaid(r.Model.SupplierId, r.Model.Amount, e.Id, ct);
        Apply(e, r.Model);
        await db.SaveChangesAsync(ct);
        await cache.InvalidateAsync(CacheAreas.Dashboard, ct);
        return await Handle(new GetPaymentByIdQuery(e.Id), ct);
    }

    public async Task Handle(DeletePaymentCommand r, CancellationToken ct)
    {
        var e = await db.SupplierPayments.FindAsync([r.Id], ct) ?? throw new NotFoundException("SupplierPayment", r.Id);
        db.SupplierPayments.Remove(e);
        await db.SaveChangesAsync(ct);
        await cache.InvalidateAsync(CacheAreas.Dashboard, ct);
    }

    private static void Apply(SupplierPayment e, SavePaymentModel m)
    {
        e.SupplierId = m.SupplierId; e.Amount = m.Amount; e.PaidAt = m.PaidAt; e.Method = m.Method; e.Note = m.Note;
    }

    /// <summary>Không cho chi vượt số đang nợ = tổng đơn đã nhập kho − các phiếu chi khác.</summary>
    private async Task EnsureNotOverpaid(int supplierId, decimal amount, int? excludePaymentId, CancellationToken ct)
    {
        // Cộng ở phía ứng dụng: SQLite (dùng cho test) không SUM được decimal; số chứng từ mỗi NCC nhỏ.
        var purchased = (await db.PurchaseOrders
            .Where(o => o.SupplierId == supplierId && o.Status == PurchaseOrderStatus.Received)
            .Select(o => o.TotalAmount).ToListAsync(ct)).Sum();
        var paid = (await db.SupplierPayments
            .Where(p => p.SupplierId == supplierId && p.Id != excludePaymentId)
            .Select(p => p.Amount).ToListAsync(ct)).Sum();
        var balance = purchased - paid;
        if (amount > balance)
            throw new DomainException($"Số tiền chi ({amount:N0}) vượt quá công nợ hiện tại ({balance:N0}).");
    }

    private async Task EnsureSupplier(int id, CancellationToken ct)
    {
        if (!await db.Suppliers.AnyAsync(s => s.Id == id, ct)) throw new NotFoundException("Supplier", id);
    }
}
