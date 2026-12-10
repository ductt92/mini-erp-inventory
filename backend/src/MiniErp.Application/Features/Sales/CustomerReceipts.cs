using System.Linq.Expressions;
using MiniErp.Application.Common.Services;
using MiniErp.Application.Features.Accounting;
using MiniErp.Application.Features.Payments;
using MiniErp.Domain.Services;

namespace MiniErp.Application.Features.Sales;

public record ReceiptAllocationDto(int SalesOrderId, string SalesOrderCode, DateTime? DueDate, decimal Amount);
public record CustomerReceiptDto(int Id, string Code, int CustomerId, string CustomerName, decimal Amount, DateTime ReceivedAt,
    string? Method, string? Note, string? CreatedBy, IReadOnlyList<ReceiptAllocationDto> Allocations);
public record OpenInvoiceDto(int Id, string Code, DateTime DeliveredAt, DateTime DueDate, decimal TotalAmount, decimal PaidAmount,
    decimal OpenAmount, int DaysOverdue);

public record GetCustomerReceiptsQuery : PagedRequest, IRequest<PagedResult<CustomerReceiptDto>>
{
    public int? CustomerId { get; init; }
    public DateTime? From { get; init; }
    public DateTime? To { get; init; }
}
public record GetCustomerReceiptByIdQuery(int Id) : IRequest<CustomerReceiptDto>;
public record GetOpenInvoicesQuery(int CustomerId) : IRequest<IReadOnlyList<OpenInvoiceDto>>;
public record SaveCustomerReceiptModel(int CustomerId, decimal Amount, DateTime ReceivedAt, string? Method, string? Note,
    IReadOnlyList<AllocationInput>? Allocations = null);
public record CreateCustomerReceiptCommand(SaveCustomerReceiptModel Model) : IRequest<CustomerReceiptDto>;
public record DeleteCustomerReceiptCommand(int Id) : IRequest;

public class CreateCustomerReceiptValidator : AbstractValidator<CreateCustomerReceiptCommand>
{
    public CreateCustomerReceiptValidator()
    {
        RuleFor(x => x.Model.CustomerId).GreaterThan(0);
        RuleFor(x => x.Model.Amount).GreaterThan(0);
        RuleFor(x => x.Model.Method).MaximumLength(30);
        RuleFor(x => x.Model.Note).MaximumLength(500);
    }
}

/// <summary>Phiếu thu: phân bổ vào các đơn đã giao còn phải thu (FIFO theo hạn hoặc chỉ định), ghi Nợ 111|112 / Có 131.</summary>
public class CustomerReceiptHandlers(IAppDbContext db, IDateTimeProvider clock, LedgerPoster ledger, ICacheService cache) :
    IRequestHandler<GetCustomerReceiptsQuery, PagedResult<CustomerReceiptDto>>,
    IRequestHandler<GetCustomerReceiptByIdQuery, CustomerReceiptDto>,
    IRequestHandler<GetOpenInvoicesQuery, IReadOnlyList<OpenInvoiceDto>>,
    IRequestHandler<CreateCustomerReceiptCommand, CustomerReceiptDto>,
    IRequestHandler<DeleteCustomerReceiptCommand>
{
    private static readonly Dictionary<string, Expression<Func<CustomerReceipt, object>>> Sort = new()
    {
        ["id"] = x => x.Id, ["code"] = x => x.Code, ["receivedAt"] = x => x.ReceivedAt, ["customerName"] = x => x.Customer!.Name
    };
    private static readonly Expression<Func<CustomerReceipt, CustomerReceiptDto>> ToDto = p => new CustomerReceiptDto(p.Id, p.Code, p.CustomerId,
        p.Customer!.Name, p.Amount, p.ReceivedAt, p.Method, p.Note, p.CreatedBy,
        p.Allocations.Select(a => new ReceiptAllocationDto(a.SalesOrderId, a.SalesOrder!.Code, a.SalesOrder.DueDate, a.Amount)).ToList());

    public Task<PagedResult<CustomerReceiptDto>> Handle(GetCustomerReceiptsQuery r, CancellationToken ct)
    {
        var q = db.CustomerReceipts.AsNoTracking();
        if (r.CustomerId.HasValue) q = q.Where(x => x.CustomerId == r.CustomerId);
        if (r.From.HasValue) q = q.Where(x => x.ReceivedAt >= r.From);
        if (r.To.HasValue) q = q.Where(x => x.ReceivedAt < r.To.Value.Date.AddDays(1));
        if (!string.IsNullOrWhiteSpace(r.Search)) q = q.Where(x => x.Code.Contains(r.Search) || x.Customer!.Name.Contains(r.Search));
        return q.OrderByKey(r.SortBy, r.SortBy == null || r.SortDesc, Sort, "id").Select(ToDto).ToPagedAsync(r, ct);
    }

    public async Task<CustomerReceiptDto> Handle(GetCustomerReceiptByIdQuery r, CancellationToken ct) =>
        await db.CustomerReceipts.AsNoTracking().Where(x => x.Id == r.Id).Select(ToDto).FirstOrDefaultAsync(ct)
        ?? throw new NotFoundException("CustomerReceipt", r.Id);

    public async Task<IReadOnlyList<OpenInvoiceDto>> Handle(GetOpenInvoicesQuery r, CancellationToken ct)
    {
        var today = clock.UtcNow.Date;
        var rows = await db.SalesOrders.AsNoTracking().Where(o => o.CustomerId == r.CustomerId && o.Status == SalesOrderStatus.Delivered)
            .Select(o => new { o.Id, o.Code, o.DeliveredAt, o.DueDate, o.TotalAmount, o.PaidAmount }).ToListAsync(ct);
        return rows.Where(o => o.TotalAmount > o.PaidAmount).OrderBy(o => o.DueDate).ThenBy(o => o.Id)
            .Select(o => new OpenInvoiceDto(o.Id, o.Code, o.DeliveredAt!.Value, o.DueDate!.Value, o.TotalAmount, o.PaidAmount, o.TotalAmount - o.PaidAmount,
                Math.Max(0, (today - o.DueDate!.Value.Date).Days)))
            .ToList();
    }

    public async Task<CustomerReceiptDto> Handle(CreateCustomerReceiptCommand r, CancellationToken ct)
    {
        var m = r.Model;
        var customer = await db.Customers.FirstOrDefaultAsync(c => c.Id == m.CustomerId, ct) ?? throw new NotFoundException("Customer", m.CustomerId);
        var id = await db.ExecuteInTransactionAsync(async c =>
        {
            await ledger.EnsureOpenAsync(m.ReceivedAt, c);
            var e = new CustomerReceipt
            {
                Code = await CodeGenerator.NextAsync(db.CustomerReceipts.Select(x => x.Code), [], $"PT{m.ReceivedAt:yyMM}-", c),
                CustomerId = m.CustomerId, Amount = m.Amount, ReceivedAt = m.ReceivedAt, Method = m.Method, Note = m.Note
            };
            var orders = (await db.SalesOrders.Where(o => o.CustomerId == m.CustomerId && o.Status == SalesOrderStatus.Delivered).ToListAsync(c))
                .Where(o => o.OpenAmount > 0).ToList();
            var allocations = m.Allocations is { Count: > 0 }
                ? Allocator.Manual(orders.Select(o => (o.Id, o.OpenAmount)), m.Allocations.Select(a => new Allocation(a.DocumentId, a.Amount)), m.Amount)
                : Allocator.Fifo(orders.Select(o => (o.Id, o.OpenAmount, o.DueDate!.Value)), m.Amount);
            foreach (var a in allocations)
            {
                orders.First(o => o.Id == a.DocumentId).Allocate(a.Amount);
                e.Allocations.Add(new ReceiptAllocation { SalesOrderId = a.DocumentId, Amount = a.Amount });
            }
            db.CustomerReceipts.Add(e);
            await ledger.PostAsync(m.ReceivedAt, JournalSource.CustomerReceipt, e.Code, $"Thu tiền {customer.Name} ({m.Method ?? "Chuyển khoản"})", c,
                JournalLine.Dr(Accounts.ForMethod(m.Method), m.Amount), JournalLine.Cr(Accounts.Receivable, m.Amount, customer.Code));
            await db.SaveChangesAsync(c);
            return e.Id;
        }, ct);
        await cache.InvalidateAsync(CacheAreas.Dashboard, ct);
        return await Handle(new GetCustomerReceiptByIdQuery(id), ct);
    }

    public async Task Handle(DeleteCustomerReceiptCommand r, CancellationToken ct)
    {
        await db.ExecuteInTransactionAsync(async c =>
        {
            var e = await db.CustomerReceipts.Include(x => x.Allocations).FirstOrDefaultAsync(x => x.Id == r.Id, c)
                    ?? throw new NotFoundException("CustomerReceipt", r.Id);
            await ledger.EnsureOpenAsync(e.ReceivedAt, c);
            var ids = e.Allocations.Select(a => a.SalesOrderId).ToList();
            var orders = await db.SalesOrders.Where(o => ids.Contains(o.Id)).ToListAsync(c);
            foreach (var a in e.Allocations) orders.First(o => o.Id == a.SalesOrderId).Unallocate(a.Amount);
            await ledger.UnpostAsync(JournalSource.CustomerReceipt, e.Code, c);
            db.CustomerReceipts.Remove(e);
            await db.SaveChangesAsync(c);
            return true;
        }, ct);
        await cache.InvalidateAsync(CacheAreas.Dashboard, ct);
    }
}
