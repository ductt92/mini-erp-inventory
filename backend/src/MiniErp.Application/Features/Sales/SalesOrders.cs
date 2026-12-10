using System.Linq.Expressions;
using MiniErp.Application.Common.Services;
using MiniErp.Application.Features.Accounting;
using MiniErp.Application.Features.Inventory;

namespace MiniErp.Application.Features.Sales;

public record SalesOrderLineDto(int Id, int ProductId, string Sku, string ProductName, string Unit, int Quantity, decimal ListPrice,
    decimal PolicyPrice, decimal UnitPrice, int VatRate, decimal LineTotal, decimal VatAmount, decimal UnitCost, decimal CostTotal, string? PricingNote);
public record SalesOrderFeeDto(string Name, decimal Amount, string? Note);
public record SalesOrderDto(int Id, string Code, int CustomerId, string CustomerCode, string CustomerName, int WarehouseId, string WarehouseName,
    DateTime OrderDate, SalesOrderStatus Status, decimal Subtotal, decimal FeeAmount, decimal VatAmount, decimal TotalAmount, decimal CostAmount,
    decimal GrossProfit, decimal PaidAmount, decimal OpenAmount, DateTime? DueDate, string? Note, string? ApprovalReason, string? RejectReason,
    string? CreatedBy, string? ConfirmedBy, DateTime? ConfirmedAt, string? ApprovedBy, DateTime? ApprovedAt, string? DeliveredBy, DateTime? DeliveredAt,
    IReadOnlyList<SalesOrderLineDto> Lines, IReadOnlyList<SalesOrderFeeDto> Fees);
public record SalesOrderListItem(int Id, string Code, string CustomerName, string WarehouseName, DateTime OrderDate, SalesOrderStatus Status,
    decimal TotalAmount, decimal GrossProfit, decimal PaidAmount, DateTime? DueDate, string? CreatedBy);

public record GetSalesOrdersQuery : PagedRequest, IRequest<PagedResult<SalesOrderListItem>>
{
    public SalesOrderStatus? Status { get; init; }
    public int? CustomerId { get; init; }
    public DateTime? From { get; init; }
    public DateTime? To { get; init; }
}
public record GetSalesOrderByIdQuery(int Id) : IRequest<SalesOrderDto>;
public record SaveSalesOrderModel(int CustomerId, int WarehouseId, DateTime OrderDate, string? Note, IReadOnlyList<QuoteLineInput> Lines);
public record CreateSalesOrderCommand(SaveSalesOrderModel Model) : IRequest<SalesOrderDto>;
public record UpdateSalesOrderCommand(int Id, SaveSalesOrderModel Model) : IRequest<SalesOrderDto>;
public record DeleteSalesOrderCommand(int Id) : IRequest;
public enum SalesOrderAction { Confirm, Approve, Reject, Deliver, Cancel }
public record ChangeSalesOrderStatusCommand(int Id, SalesOrderAction Action, string? Reason = null) : IRequest<SalesOrderDto>;

public class SaveSalesOrderModelValidator : AbstractValidator<SaveSalesOrderModel>
{
    public SaveSalesOrderModelValidator()
    {
        RuleFor(x => x.CustomerId).GreaterThan(0);
        RuleFor(x => x.WarehouseId).GreaterThan(0);
        RuleFor(x => x.Note).MaximumLength(500);
        RuleFor(x => x.Lines).NotEmpty().WithMessage("Đơn phải có ít nhất 1 dòng hàng.");
        RuleForEach(x => x.Lines).ChildRules(l =>
        {
            l.RuleFor(x => x.ProductId).GreaterThan(0);
            l.RuleFor(x => x.Quantity).GreaterThan(0);
            l.RuleFor(x => x.UnitPrice).GreaterThanOrEqualTo(0).When(x => x.UnitPrice.HasValue);
        });
    }
}
public class CreateSalesOrderValidator : AbstractValidator<CreateSalesOrderCommand>
{
    public CreateSalesOrderValidator() => RuleFor(x => x.Model).SetValidator(new SaveSalesOrderModelValidator());
}
public class UpdateSalesOrderValidator : AbstractValidator<UpdateSalesOrderCommand>
{
    public UpdateSalesOrderValidator() => RuleFor(x => x.Model).SetValidator(new SaveSalesOrderModelValidator());
}
public class QuoteQueryValidator : AbstractValidator<QuoteQuery>
{
    public QuoteQueryValidator()
    {
        RuleFor(x => x.Request.Lines).NotEmpty().WithMessage("Chọn ít nhất 1 sản phẩm.");
        RuleForEach(x => x.Request.Lines).ChildRules(l => { l.RuleFor(x => x.ProductId).GreaterThan(0); l.RuleFor(x => x.Quantity).GreaterThan(0); });
    }
}

/// <summary>
/// Đơn bán: giá do bộ tính giá quyết định lúc lập (có thể sửa tay); xác nhận thì kiểm chính sách (dưới giá vốn, sửa giá thấp,
/// vượt hạn mức, nợ quá hạn) → cần quản lý duyệt. Giao hàng: trừ kho theo giá vốn bình quân, ghi
/// Nợ 131 / Có 511, 33311 và Nợ 632 / Có 156 trong cùng transaction.
/// </summary>
public class SalesOrderHandlers(IAppDbContext db, ICurrentUser user, IDateTimeProvider clock, PricingService pricing, InventoryPoster poster,
    LedgerPoster ledger, ICacheService cache) :
    IRequestHandler<GetSalesOrdersQuery, PagedResult<SalesOrderListItem>>,
    IRequestHandler<GetSalesOrderByIdQuery, SalesOrderDto>,
    IRequestHandler<CreateSalesOrderCommand, SalesOrderDto>,
    IRequestHandler<UpdateSalesOrderCommand, SalesOrderDto>,
    IRequestHandler<DeleteSalesOrderCommand>,
    IRequestHandler<ChangeSalesOrderStatusCommand, SalesOrderDto>
{
    private static readonly Dictionary<string, Expression<Func<SalesOrder, object>>> Sort = new()
    {
        ["id"] = x => x.Id, ["code"] = x => x.Code, ["orderDate"] = x => x.OrderDate, ["status"] = x => x.Status,
        ["customerName"] = x => x.Customer!.Name, ["dueDate"] = x => x.DueDate!
    };

    public Task<PagedResult<SalesOrderListItem>> Handle(GetSalesOrdersQuery r, CancellationToken ct)
    {
        var q = db.SalesOrders.AsNoTracking();
        if (r.Status.HasValue) q = q.Where(x => x.Status == r.Status);
        if (r.CustomerId.HasValue) q = q.Where(x => x.CustomerId == r.CustomerId);
        if (r.From.HasValue) q = q.Where(x => x.OrderDate >= r.From);
        if (r.To.HasValue) q = q.Where(x => x.OrderDate < r.To.Value.Date.AddDays(1));
        if (!string.IsNullOrWhiteSpace(r.Search)) q = q.Where(x => x.Code.Contains(r.Search) || x.Customer!.Name.Contains(r.Search));
        return q.OrderByKey(r.SortBy, r.SortBy == null || r.SortDesc, Sort, "id")
            .Select(o => new SalesOrderListItem(o.Id, o.Code, o.Customer!.Name, o.Warehouse!.Name, o.OrderDate, o.Status, o.TotalAmount,
                o.Status == SalesOrderStatus.Delivered ? o.Subtotal + o.FeeAmount - o.CostAmount : 0, o.PaidAmount, o.DueDate, o.CreatedBy))
            .ToPagedAsync(r, ct);
    }

    public async Task<SalesOrderDto> Handle(GetSalesOrderByIdQuery r, CancellationToken ct)
    {
        var o = await db.SalesOrders.AsNoTracking().Include(x => x.Customer).Include(x => x.Warehouse).Include(x => x.Fees)
            .Include(x => x.Lines).ThenInclude(l => l.Product)
            .FirstOrDefaultAsync(x => x.Id == r.Id, ct) ?? throw new NotFoundException("SalesOrder", r.Id);
        return new SalesOrderDto(o.Id, o.Code, o.CustomerId, o.Customer!.Code, o.Customer.Name, o.WarehouseId, o.Warehouse!.Name, o.OrderDate,
            o.Status, o.Subtotal, o.FeeAmount, o.VatAmount, o.TotalAmount, o.CostAmount, o.Status == SalesOrderStatus.Delivered ? o.GrossProfit : 0,
            o.PaidAmount, o.OpenAmount, o.DueDate, o.Note, o.ApprovalReason, o.RejectReason, o.CreatedBy, o.ConfirmedBy, o.ConfirmedAt,
            o.ApprovedBy, o.ApprovedAt, o.DeliveredBy, o.DeliveredAt,
            o.Lines.OrderBy(l => l.Id).Select(l => new SalesOrderLineDto(l.Id, l.ProductId, l.Product!.Sku, l.Product.Name, l.Product.Unit,
                l.Quantity, l.ListPrice, l.PolicyPrice, l.UnitPrice, l.VatRate, l.LineTotal, l.VatAmount, l.UnitCost, l.CostTotal, l.PricingNote)).ToList(),
            o.Fees.Select(f => new SalesOrderFeeDto(f.Name, f.Amount, f.Note)).ToList());
    }

    public async Task<SalesOrderDto> Handle(CreateSalesOrderCommand r, CancellationToken ct)
    {
        await EnsureWarehouse(r.Model.WarehouseId, ct);
        var o = new SalesOrder
        {
            Code = await CodeGenerator.NextAsync(db.SalesOrders.Select(x => x.Code), db.SalesOrders.Local.Select(x => x.Code), $"SO{clock.UtcNow:yyMM}-", ct)
        };
        await Apply(o, r.Model, ct);
        db.SalesOrders.Add(o);
        await db.SaveChangesAsync(ct);
        return await Handle(new GetSalesOrderByIdQuery(o.Id), ct);
    }

    public async Task<SalesOrderDto> Handle(UpdateSalesOrderCommand r, CancellationToken ct)
    {
        await EnsureWarehouse(r.Model.WarehouseId, ct);
        var o = await Load(r.Id, ct);
        db.SalesOrderLines.RemoveRange(o.Lines);
        db.SalesOrderFees.RemoveRange(o.Fees);
        await Apply(o, r.Model, ct);
        await db.SaveChangesAsync(ct);
        return await Handle(new GetSalesOrderByIdQuery(o.Id), ct);
    }

    public async Task Handle(DeleteSalesOrderCommand r, CancellationToken ct)
    {
        var o = await Load(r.Id, ct);
        if (o.Status is not (SalesOrderStatus.Draft or SalesOrderStatus.Cancelled))
            throw new ConflictException("Chỉ xoá được đơn bán ở trạng thái Nháp hoặc Đã huỷ.");
        db.SalesOrders.Remove(o);
        await db.SaveChangesAsync(ct);
    }

    public async Task<SalesOrderDto> Handle(ChangeSalesOrderStatusCommand r, CancellationToken ct)
    {
        var now = clock.UtcNow;
        var approver = user.IsInRole(UserRole.Admin) || user.IsInRole(UserRole.Manager);
        switch (r.Action)
        {
            case SalesOrderAction.Approve or SalesOrderAction.Reject when !approver:
                throw new ForbiddenAccessException("Chỉ Manager / Admin được duyệt ngoại lệ đơn bán.");
            case SalesOrderAction.Deliver when !user.IsInRole(UserRole.Admin) && !user.IsInRole(UserRole.Warehouse):
                throw new ForbiddenAccessException("Chỉ thủ kho / Admin được xuất kho giao hàng.");
        }

        if (r.Action == SalesOrderAction.Deliver)
        {
            await db.ExecuteInTransactionAsync(async c =>
            {
                var o = await Load(r.Id, c);
                var customer = await db.Customers.FirstAsync(x => x.Id == o.CustomerId, c);
                // kiểm tra đủ hàng cho cả đơn trước khi trừ, để báo một lần mọi mặt hàng thiếu
                var ids = o.Lines.Select(l => l.ProductId).ToList();
                var onHand = await db.StockItems.Where(s => s.WarehouseId == o.WarehouseId && ids.Contains(s.ProductId))
                    .ToDictionaryAsync(s => s.ProductId, s => s.Quantity, c);
                var skus = await db.Products.Where(p => ids.Contains(p.Id)).ToDictionaryAsync(p => p.Id, p => p.Sku, c);
                var shortages = o.Lines.Where(l => onHand.GetValueOrDefault(l.ProductId) < l.Quantity)
                    .Select(l => $"{skus[l.ProductId]} cần {l.Quantity}, kho còn {onHand.GetValueOrDefault(l.ProductId)}").ToList();
                if (shortages.Count > 0) throw new DomainException("Kho xuất không đủ hàng: " + string.Join("; ", shortages) + ".");
                var costs = new Dictionary<int, decimal>();
                foreach (var l in o.Lines)
                {
                    var tx = await poster.PostAsync(o.WarehouseId, l.ProductId, -l.Quantity, StockTransactionType.SalesDelivery, o.Code, $"Giao cho {customer.Name}", c);
                    costs[l.ProductId] = tx.UnitCost;
                }
                o.Deliver(user.UserName, now, customer.PaymentTermDays, costs);
                await PostDeliveryAsync(ledger, o, customer, now, c);
                await db.SaveChangesAsync(c);
                return true;
            }, ct);
        }
        else
        {
            var o = await Load(r.Id, ct);
            switch (r.Action)
            {
                case SalesOrderAction.Confirm:
                    // tính lại giá theo chính sách ngày xác nhận để chặn đơn nháp lâu ngày dùng giá đã hết hiệu lực
                    var quote = await pricing.QuoteAsync(new QuoteRequest(o.CustomerId, now,
                        o.Lines.Select(l => new QuoteLineInput(l.ProductId, l.Quantity, l.UnitPrice == l.PolicyPrice ? null : l.UnitPrice)).ToList()), o.Id, ct);
                    var stale = quote.Lines.Where(q => !q.IsManualPrice && q.UnitPrice != o.Lines.First(l => l.ProductId == q.ProductId).UnitPrice).ToList();
                    if (stale.Count > 0)
                        throw new DomainException($"Giá đã thay đổi theo chính sách hiện hành ({string.Join(", ", stale.Select(s => s.Sku))}). Mở đơn và lưu lại để cập nhật giá.");
                    o.Confirm(user.UserName, now, quote.Warnings);
                    break;
                case SalesOrderAction.Approve: o.Approve(user.UserName, now); break;
                case SalesOrderAction.Reject: o.Reject(user.UserName, r.Reason ?? "", now); break;
                case SalesOrderAction.Cancel: o.Cancel(); break;
            }
            await db.SaveChangesAsync(ct);
        }
        await cache.InvalidateAsync(CacheAreas.Dashboard, ct);
        return await Handle(new GetSalesOrderByIdQuery(r.Id), ct);
    }

    /// <summary>Bút toán giao hàng: ghi doanh thu, thuế đầu ra, công nợ phải thu và giá vốn.</summary>
    public static async Task PostDeliveryAsync(LedgerPoster ledger, SalesOrder o, Customer customer, DateTime at, CancellationToken ct)
    {
        await ledger.PostAsync(at, JournalSource.SalesDelivery, o.Code, $"Doanh thu đơn {o.Code} – {customer.Name}", ct,
            JournalLine.Dr(Accounts.Receivable, o.TotalAmount, customer.Code),
            JournalLine.Cr(Accounts.Revenue, o.Subtotal + o.FeeAmount),
            JournalLine.Cr(Accounts.VatOutput, o.VatAmount));
        await ledger.PostAsync(at, JournalSource.SalesDelivery, o.Code, $"Giá vốn đơn {o.Code}", ct,
            JournalLine.Dr(Accounts.Cogs, o.CostAmount), JournalLine.Cr(Accounts.Inventory, o.CostAmount));
    }

    private async Task Apply(SalesOrder o, SaveSalesOrderModel m, CancellationToken ct)
    {
        var quote = await pricing.QuoteAsync(new QuoteRequest(m.CustomerId, m.OrderDate, m.Lines), o.Id == 0 ? null : o.Id, ct);
        o.CustomerId = m.CustomerId; o.WarehouseId = m.WarehouseId; o.OrderDate = m.OrderDate.Date; o.Note = m.Note;
        o.SetContent(
            quote.Lines.Select(q => SalesOrderLine.Create(q.ProductId, q.Quantity, q.ListPrice, q.PolicyPrice, q.UnitPrice, q.VatRate,
                Truncate((q.IsManualPrice ? $"Sửa tay (chính sách {q.PolicyPrice:N0}); " : "") + string.Join(" → ", q.Steps.Where(s => s.Applied).Select(s => $"{s.Label}: {s.Price:N0}")), 500))),
            quote.Fees.Select(f => new SalesOrderFee { Name = f.Name, Amount = f.Amount, Note = f.Note }));
    }

    private static string Truncate(string s, int max) => s.Length <= max ? s : s[..max];

    private async Task<SalesOrder> Load(int id, CancellationToken ct) =>
        await db.SalesOrders.Include(o => o.Lines).Include(o => o.Fees).FirstOrDefaultAsync(o => o.Id == id, ct)
        ?? throw new NotFoundException("SalesOrder", id);

    private async Task EnsureWarehouse(int id, CancellationToken ct)
    {
        if (!await db.Warehouses.AnyAsync(w => w.Id == id && w.IsActive, ct)) throw new NotFoundException("Warehouse", id);
    }
}
