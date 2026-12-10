using System.Linq.Expressions;
using MiniErp.Application.Common.Services;
using MiniErp.Application.Features.Accounting;
using MiniErp.Domain.Services;

namespace MiniErp.Application.Features.Payments;

public record PaymentAllocationDto(int GoodsReceiptId, string ReceiptCode, string PurchaseOrderCode, DateTime DueDate, decimal Amount);
public record SupplierPaymentDto(int Id, string Code, int SupplierId, string SupplierName, decimal Amount, DateTime PaidAt,
    string? Method, string? Note, string? CreatedBy, IReadOnlyList<PaymentAllocationDto> Allocations);
/// <summary>Phiếu nhập còn nợ của một NCC (để chọn phân bổ).</summary>
public record OpenReceiptDto(int Id, string Code, string PurchaseOrderCode, DateTime ReceivedAt, DateTime DueDate,
    decimal TotalAmount, decimal PaidAmount, decimal OpenAmount, int DaysOverdue);

public record GetPaymentsQuery : PagedRequest, IRequest<PagedResult<SupplierPaymentDto>>
{
    public int? SupplierId { get; init; }
    public DateTime? From { get; init; }
    public DateTime? To { get; init; }
}
public record GetPaymentByIdQuery(int Id) : IRequest<SupplierPaymentDto>;
public record GetOpenReceiptsQuery(int SupplierId) : IRequest<IReadOnlyList<OpenReceiptDto>>;
public record AllocationInput(int DocumentId, decimal Amount);
/// <summary>Allocations rỗng = tự phân bổ FIFO (phiếu nhập đến hạn sớm nhất trả trước).</summary>
public record SavePaymentModel(int SupplierId, decimal Amount, DateTime PaidAt, string? Method, string? Note,
    IReadOnlyList<AllocationInput>? Allocations = null);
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

/// <summary>
/// Phiếu chi NCC: phân bổ vào từng phiếu nhập còn nợ (FIFO hoặc chỉ định), ghi bút toán Nợ 331 / Có 111|112.
/// Không chi vượt số đang nợ. Huỷ / sửa phiếu thì gỡ phân bổ và bỏ ghi bút toán (kỳ còn mở).
/// </summary>
public class PaymentHandlers(IAppDbContext db, IDateTimeProvider clock, LedgerPoster ledger, ICacheService cache) :
    IRequestHandler<GetPaymentsQuery, PagedResult<SupplierPaymentDto>>,
    IRequestHandler<GetPaymentByIdQuery, SupplierPaymentDto>,
    IRequestHandler<GetOpenReceiptsQuery, IReadOnlyList<OpenReceiptDto>>,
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
        new SupplierPaymentDto(p.Id, p.Code, p.SupplierId, p.Supplier!.Name, p.Amount, p.PaidAt, p.Method, p.Note, p.CreatedBy,
            p.Allocations.Select(a => new PaymentAllocationDto(a.GoodsReceiptId, a.GoodsReceipt!.Code, a.GoodsReceipt.PurchaseOrder!.Code,
                a.GoodsReceipt.DueDate, a.Amount)).ToList());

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

    public async Task<IReadOnlyList<OpenReceiptDto>> Handle(GetOpenReceiptsQuery r, CancellationToken ct)
    {
        var today = clock.UtcNow.Date;
        var rows = await db.GoodsReceipts.AsNoTracking().Where(g => g.SupplierId == r.SupplierId)
            .Select(g => new { g.Id, g.Code, Po = g.PurchaseOrder!.Code, g.ReceivedAt, g.DueDate, g.TotalAmount, g.PaidAmount })
            .ToListAsync(ct);
        return rows.Where(g => g.TotalAmount > g.PaidAmount).OrderBy(g => g.DueDate).ThenBy(g => g.Id)
            .Select(g => new OpenReceiptDto(g.Id, g.Code, g.Po, g.ReceivedAt, g.DueDate, g.TotalAmount, g.PaidAmount,
                g.TotalAmount - g.PaidAmount, Math.Max(0, (today - g.DueDate.Date).Days)))
            .ToList();
    }

    public async Task<SupplierPaymentDto> Handle(CreatePaymentCommand r, CancellationToken ct)
    {
        var supplier = await db.Suppliers.FirstOrDefaultAsync(s => s.Id == r.Model.SupplierId, ct) ?? throw new NotFoundException("Supplier", r.Model.SupplierId);
        var id = await db.ExecuteInTransactionAsync(async c =>
        {
            var prefix = $"PC{r.Model.PaidAt:yyMM}-";
            var e = new SupplierPayment { Code = await CodeGenerator.NextAsync(db.SupplierPayments.Select(p => p.Code), [], prefix, c) };
            Apply(e, r.Model);
            db.SupplierPayments.Add(e);
            await AllocateAndPost(e, supplier, r.Model.Allocations, c);
            await db.SaveChangesAsync(c);
            return e.Id;
        }, ct);
        await cache.InvalidateAsync(CacheAreas.Dashboard, ct);
        return await Handle(new GetPaymentByIdQuery(id), ct);
    }

    public async Task<SupplierPaymentDto> Handle(UpdatePaymentCommand r, CancellationToken ct)
    {
        var supplier = await db.Suppliers.FirstOrDefaultAsync(s => s.Id == r.Model.SupplierId, ct) ?? throw new NotFoundException("Supplier", r.Model.SupplierId);
        await db.ExecuteInTransactionAsync(async c =>
        {
            var e = await Load(r.Id, c);
            await Reverse(e, c);
            await db.SaveChangesAsync(c);
            Apply(e, r.Model);
            await AllocateAndPost(e, supplier, r.Model.Allocations, c);
            await db.SaveChangesAsync(c);
            return true;
        }, ct);
        await cache.InvalidateAsync(CacheAreas.Dashboard, ct);
        return await Handle(new GetPaymentByIdQuery(r.Id), ct);
    }

    public async Task Handle(DeletePaymentCommand r, CancellationToken ct)
    {
        await db.ExecuteInTransactionAsync(async c =>
        {
            var e = await Load(r.Id, c);
            await Reverse(e, c);
            db.SupplierPayments.Remove(e);
            await db.SaveChangesAsync(c);
            return true;
        }, ct);
        await cache.InvalidateAsync(CacheAreas.Dashboard, ct);
    }

    private async Task<SupplierPayment> Load(int id, CancellationToken ct) =>
        await db.SupplierPayments.Include(p => p.Allocations).FirstOrDefaultAsync(p => p.Id == id, ct)
        ?? throw new NotFoundException("SupplierPayment", id);

    private static void Apply(SupplierPayment e, SavePaymentModel m)
    {
        e.SupplierId = m.SupplierId; e.Amount = m.Amount; e.PaidAt = m.PaidAt; e.Method = m.Method; e.Note = m.Note;
    }

    /// <summary>Phân bổ vào phiếu nhập còn nợ và ghi bút toán. Chi vượt tổng nợ → lỗi nghiệp vụ.</summary>
    private async Task AllocateAndPost(SupplierPayment e, Supplier supplier, IReadOnlyList<AllocationInput>? requested, CancellationToken ct)
    {
        await ledger.EnsureOpenAsync(e.PaidAt, ct);
        // lọc phần còn nợ ở phía ứng dụng: SQLite (bản demo / test) so sánh decimal không chuẩn
        var receipts = (await db.GoodsReceipts.Where(g => g.SupplierId == e.SupplierId).ToListAsync(ct)).Where(g => g.OpenAmount > 0).ToList();
        var allocations = requested is { Count: > 0 }
            ? Allocator.Manual(receipts.Select(g => (g.Id, g.OpenAmount)), requested.Select(a => new Allocation(a.DocumentId, a.Amount)), e.Amount)
            : Allocator.Fifo(receipts.Select(g => (g.Id, g.OpenAmount, g.DueDate)), e.Amount);
        foreach (var a in allocations)
        {
            receipts.First(g => g.Id == a.DocumentId).Allocate(a.Amount);
            e.Allocations.Add(new PaymentAllocation { GoodsReceiptId = a.DocumentId, Amount = a.Amount });
        }
        await ledger.PostAsync(e.PaidAt, JournalSource.SupplierPayment, e.Code, $"Chi trả {supplier.Name} ({e.Method ?? "Chuyển khoản"})", ct,
            JournalLine.Dr(Accounts.Payable, e.Amount, supplier.Code), JournalLine.Cr(Accounts.ForMethod(e.Method), e.Amount));
    }

    private async Task Reverse(SupplierPayment e, CancellationToken ct)
    {
        await ledger.EnsureOpenAsync(e.PaidAt, ct);
        var ids = e.Allocations.Select(a => a.GoodsReceiptId).ToList();
        var receipts = await db.GoodsReceipts.Where(g => ids.Contains(g.Id)).ToListAsync(ct);
        foreach (var a in e.Allocations) receipts.First(g => g.Id == a.GoodsReceiptId).Unallocate(a.Amount);
        db.PaymentAllocations.RemoveRange(e.Allocations);
        e.Allocations.Clear();
        await ledger.UnpostAsync(JournalSource.SupplierPayment, e.Code, ct);
    }
}
