using System.Linq.Expressions;
using MiniErp.Domain.Services;

namespace MiniErp.Application.Features.Sales;

// ----------------------------------------------------------------------------------------------- Quy tắc giá

public record PriceRuleDto(int Id, PriceRuleKind Kind, string? Name, int? CustomerId, string? CustomerName, int? ProductId, string? ProductSku,
    string? ProductName, int? CategoryId, string? CategoryName, decimal? FixedPrice, decimal? DiscountPercent, decimal? ListPrice,
    int MinQuantity, DateTime? ValidFrom, DateTime? ValidTo, bool IsActive);
public record GetPriceRulesQuery : PagedRequest, IRequest<PagedResult<PriceRuleDto>>
{
    public PriceRuleKind? Kind { get; init; }
    /// <summary>Bỏ qua một loại (màn Hợp đồng & khuyến mại không liệt kê giá ưu tiên KH).</summary>
    public PriceRuleKind? ExcludeKind { get; init; }
    public int? CustomerId { get; init; }
    public int? ProductId { get; init; }
}
public record SavePriceRuleModel(PriceRuleKind Kind, string? Name, int? CustomerId, int? ProductId, int? CategoryId, decimal? FixedPrice,
    decimal? DiscountPercent, int MinQuantity, DateTime? ValidFrom, DateTime? ValidTo, bool IsActive);
public record CreatePriceRuleCommand(SavePriceRuleModel Model) : IRequest<PriceRuleDto>;
public record UpdatePriceRuleCommand(int Id, SavePriceRuleModel Model) : IRequest<PriceRuleDto>;
public record DeletePriceRuleCommand(int Id) : IRequest;

public class PriceRuleHandlers(IAppDbContext db) :
    IRequestHandler<GetPriceRulesQuery, PagedResult<PriceRuleDto>>,
    IRequestHandler<CreatePriceRuleCommand, PriceRuleDto>,
    IRequestHandler<UpdatePriceRuleCommand, PriceRuleDto>,
    IRequestHandler<DeletePriceRuleCommand>
{
    private static readonly Dictionary<string, Expression<Func<PriceRule, object>>> Sort = new()
    {
        ["id"] = x => x.Id, ["customerName"] = x => x.Customer!.Name, ["productSku"] = x => x.Product!.Sku, ["validFrom"] = x => x.ValidFrom!,
        ["validTo"] = x => x.ValidTo!, ["minQuantity"] = x => x.MinQuantity
    };

    private static readonly Expression<Func<PriceRule, PriceRuleDto>> ToDto = r => new PriceRuleDto(r.Id, r.Kind, r.Name, r.CustomerId,
        r.Customer != null ? r.Customer.Name : null, r.ProductId, r.Product != null ? r.Product.Sku : null, r.Product != null ? r.Product.Name : null,
        r.CategoryId, r.Category != null ? r.Category.Name : null, r.FixedPrice, r.DiscountPercent, r.Product != null ? r.Product.SalePrice : null,
        r.MinQuantity, r.ValidFrom, r.ValidTo, r.IsActive);

    public Task<PagedResult<PriceRuleDto>> Handle(GetPriceRulesQuery r, CancellationToken ct)
    {
        var q = db.PriceRules.AsNoTracking();
        if (r.Kind.HasValue) q = q.Where(x => x.Kind == r.Kind);
        if (r.ExcludeKind.HasValue) q = q.Where(x => x.Kind != r.ExcludeKind);
        if (r.CustomerId.HasValue) q = q.Where(x => x.CustomerId == r.CustomerId);
        if (r.ProductId.HasValue) q = q.Where(x => x.ProductId == r.ProductId);
        if (!string.IsNullOrWhiteSpace(r.Search))
            q = q.Where(x => (x.Name != null && x.Name.Contains(r.Search)) || (x.Customer != null && x.Customer.Name.Contains(r.Search))
                          || (x.Product != null && (x.Product.Sku.Contains(r.Search) || x.Product.Name.Contains(r.Search))));
        return q.OrderByKey(r.SortBy, r.SortBy == null || r.SortDesc, Sort, "id").Select(ToDto).ToPagedAsync(r, ct);
    }

    public async Task<PriceRuleDto> Handle(CreatePriceRuleCommand r, CancellationToken ct)
    {
        var e = new PriceRule();
        await Apply(e, r.Model, ct);
        db.PriceRules.Add(e);
        await db.SaveChangesAsync(ct);
        return await db.PriceRules.AsNoTracking().Where(x => x.Id == e.Id).Select(ToDto).FirstAsync(ct);
    }

    public async Task<PriceRuleDto> Handle(UpdatePriceRuleCommand r, CancellationToken ct)
    {
        var e = await db.PriceRules.FindAsync([r.Id], ct) ?? throw new NotFoundException("PriceRule", r.Id);
        await Apply(e, r.Model, ct);
        await db.SaveChangesAsync(ct);
        return await db.PriceRules.AsNoTracking().Where(x => x.Id == e.Id).Select(ToDto).FirstAsync(ct);
    }

    public async Task Handle(DeletePriceRuleCommand r, CancellationToken ct)
    {
        var e = await db.PriceRules.FindAsync([r.Id], ct) ?? throw new NotFoundException("PriceRule", r.Id);
        db.PriceRules.Remove(e);
        await db.SaveChangesAsync(ct);
    }

    private async Task Apply(PriceRule e, SavePriceRuleModel m, CancellationToken ct)
    {
        e.Kind = m.Kind; e.Name = m.Name?.Trim(); e.CustomerId = m.CustomerId; e.ProductId = m.ProductId;
        e.CategoryId = m.ProductId.HasValue ? null : m.CategoryId;
        e.FixedPrice = m.FixedPrice; e.DiscountPercent = m.DiscountPercent; e.MinQuantity = m.MinQuantity;
        e.ValidFrom = m.ValidFrom?.Date; e.ValidTo = m.ValidTo?.Date; e.IsActive = m.IsActive;
        e.Validate();
        if (e.CustomerId.HasValue && !await db.Customers.AnyAsync(c => c.Id == e.CustomerId, ct)) throw new NotFoundException("Customer", e.CustomerId);
        if (e.ProductId.HasValue && !await db.Products.AnyAsync(c => c.Id == e.ProductId, ct)) throw new NotFoundException("Product", e.ProductId);
        if (e.CategoryId.HasValue && !await db.Categories.AnyAsync(c => c.Id == e.CategoryId, ct)) throw new NotFoundException("Category", e.CategoryId);
        // giá ưu tiên: mỗi khách × sản phẩm × số lượng tối thiểu chỉ một dòng đang hiệu lực
        if (e.Kind == PriceRuleKind.CustomerPrice && e.IsActive && await db.PriceRules.AnyAsync(x => x.Id != e.Id && x.IsActive
                && x.Kind == PriceRuleKind.CustomerPrice && x.CustomerId == e.CustomerId && x.ProductId == e.ProductId && x.MinQuantity == e.MinQuantity, ct))
            throw new ConflictException("Khách này đã có giá ưu tiên cho sản phẩm và mức số lượng này.");
    }
}

// ----------------------------------------------------------------------------------------------- Phí cố định

public record CustomerFeeDto(int Id, int? CustomerId, string? CustomerName, string Name, CustomerFeeKind Kind, decimal Value,
    decimal? WaiveFromSubtotal, DateTime? ValidFrom, DateTime? ValidTo, bool IsActive);
public record GetCustomerFeesQuery : PagedRequest, IRequest<PagedResult<CustomerFeeDto>>
{
    public int? CustomerId { get; init; }
}
public record SaveCustomerFeeModel(int? CustomerId, string Name, CustomerFeeKind Kind, decimal Value, decimal? WaiveFromSubtotal,
    DateTime? ValidFrom, DateTime? ValidTo, bool IsActive);
public record CreateCustomerFeeCommand(SaveCustomerFeeModel Model) : IRequest<CustomerFeeDto>;
public record UpdateCustomerFeeCommand(int Id, SaveCustomerFeeModel Model) : IRequest<CustomerFeeDto>;
public record DeleteCustomerFeeCommand(int Id) : IRequest;

public class SaveCustomerFeeModelValidator : AbstractValidator<SaveCustomerFeeModel>
{
    public SaveCustomerFeeModelValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(100);
        RuleFor(x => x.Value).GreaterThanOrEqualTo(0);
        RuleFor(x => x.Value).LessThanOrEqualTo(30).When(x => x.Kind == CustomerFeeKind.PercentOfSubtotal).WithMessage("Phí theo % tối đa 30%.");
        RuleFor(x => x.WaiveFromSubtotal).GreaterThan(0).When(x => x.WaiveFromSubtotal.HasValue);
        RuleFor(x => x.ValidTo).GreaterThanOrEqualTo(x => x.ValidFrom).When(x => x.ValidFrom.HasValue && x.ValidTo.HasValue);
    }
}
public class CreateCustomerFeeValidator : AbstractValidator<CreateCustomerFeeCommand>
{
    public CreateCustomerFeeValidator() => RuleFor(x => x.Model).SetValidator(new SaveCustomerFeeModelValidator());
}
public class UpdateCustomerFeeValidator : AbstractValidator<UpdateCustomerFeeCommand>
{
    public UpdateCustomerFeeValidator() => RuleFor(x => x.Model).SetValidator(new SaveCustomerFeeModelValidator());
}

public class CustomerFeeHandlers(IAppDbContext db) :
    IRequestHandler<GetCustomerFeesQuery, PagedResult<CustomerFeeDto>>,
    IRequestHandler<CreateCustomerFeeCommand, CustomerFeeDto>,
    IRequestHandler<UpdateCustomerFeeCommand, CustomerFeeDto>,
    IRequestHandler<DeleteCustomerFeeCommand>
{
    private static readonly Dictionary<string, Expression<Func<CustomerFee, object>>> Sort = new()
    {
        ["id"] = x => x.Id, ["name"] = x => x.Name, ["customerName"] = x => x.Customer!.Name
    };
    private static readonly Expression<Func<CustomerFee, CustomerFeeDto>> ToDto = f => new CustomerFeeDto(f.Id, f.CustomerId,
        f.Customer != null ? f.Customer.Name : null, f.Name, f.Kind, f.Value, f.WaiveFromSubtotal, f.ValidFrom, f.ValidTo, f.IsActive);

    public Task<PagedResult<CustomerFeeDto>> Handle(GetCustomerFeesQuery r, CancellationToken ct)
    {
        var q = db.CustomerFees.AsNoTracking();
        if (r.CustomerId.HasValue) q = q.Where(x => x.CustomerId == r.CustomerId);
        if (!string.IsNullOrWhiteSpace(r.Search)) q = q.Where(x => x.Name.Contains(r.Search) || (x.Customer != null && x.Customer.Name.Contains(r.Search)));
        return q.OrderByKey(r.SortBy, r.SortDesc, Sort, "id").Select(ToDto).ToPagedAsync(r, ct);
    }

    public async Task<CustomerFeeDto> Handle(CreateCustomerFeeCommand r, CancellationToken ct)
    {
        var e = new CustomerFee();
        await Apply(e, r.Model, ct);
        db.CustomerFees.Add(e);
        await db.SaveChangesAsync(ct);
        return await db.CustomerFees.AsNoTracking().Where(x => x.Id == e.Id).Select(ToDto).FirstAsync(ct);
    }

    public async Task<CustomerFeeDto> Handle(UpdateCustomerFeeCommand r, CancellationToken ct)
    {
        var e = await db.CustomerFees.FindAsync([r.Id], ct) ?? throw new NotFoundException("CustomerFee", r.Id);
        await Apply(e, r.Model, ct);
        await db.SaveChangesAsync(ct);
        return await db.CustomerFees.AsNoTracking().Where(x => x.Id == e.Id).Select(ToDto).FirstAsync(ct);
    }

    public async Task Handle(DeleteCustomerFeeCommand r, CancellationToken ct)
    {
        var e = await db.CustomerFees.FindAsync([r.Id], ct) ?? throw new NotFoundException("CustomerFee", r.Id);
        db.CustomerFees.Remove(e);
        await db.SaveChangesAsync(ct);
    }

    private async Task Apply(CustomerFee e, SaveCustomerFeeModel m, CancellationToken ct)
    {
        if (m.CustomerId.HasValue && !await db.Customers.AnyAsync(c => c.Id == m.CustomerId, ct)) throw new NotFoundException("Customer", m.CustomerId);
        e.CustomerId = m.CustomerId; e.Name = m.Name.Trim(); e.Kind = m.Kind; e.Value = m.Value; e.WaiveFromSubtotal = m.WaiveFromSubtotal;
        e.ValidFrom = m.ValidFrom?.Date; e.ValidTo = m.ValidTo?.Date; e.IsActive = m.IsActive;
    }
}

// ----------------------------------------------------------------------------------------------- Báo giá

public record QuoteLineInput(int ProductId, int Quantity, decimal? UnitPrice = null);
public record QuoteRequest(int? CustomerId, DateTime? Date, IReadOnlyList<QuoteLineInput> Lines);
public record QuoteLineDto(int ProductId, string Sku, string ProductName, string Unit, int Quantity, decimal ListPrice, decimal PolicyPrice,
    decimal UnitPrice, bool IsManualPrice, decimal LineTotal, int VatRate, decimal VatAmount, decimal UnitCost, decimal Margin,
    string Source, IReadOnlyList<PricingStep> Steps, IReadOnlyList<string> Warnings);
public record QuoteResult(int? CustomerId, string? CustomerName, string? PriceLevel, DateTime Date, IReadOnlyList<QuoteLineDto> Lines,
    IReadOnlyList<FeeLine> Fees, decimal Subtotal, decimal FeeAmount, decimal VatAmount, decimal TotalAmount, decimal CostAmount,
    decimal GrossProfit, decimal CreditLimit, decimal Outstanding, decimal? AvailableCredit, decimal OverdueAmount, IReadOnlyList<string> Warnings);
public record QuoteQuery(QuoteRequest Request) : IRequest<QuoteResult>;

/// <summary>Tính giá cho đơn bán / báo giá thử: gom dữ liệu rồi gọi bộ tính giá thuần ở Domain.</summary>
public class PricingService(IAppDbContext db, IDateTimeProvider clock)
{
    public async Task<QuoteResult> QuoteAsync(QuoteRequest req, int? excludeOrderId, CancellationToken ct)
    {
        var date = (req.Date ?? clock.UtcNow).Date;
        var customer = req.CustomerId == null ? null
            : await db.Customers.AsNoTracking().Include(c => c.PriceLevel).FirstOrDefaultAsync(c => c.Id == req.CustomerId, ct)
              ?? throw new NotFoundException("Customer", req.CustomerId);
        if (customer is { IsActive: false }) throw new DomainException($"Khách hàng {customer.Code} đã ngừng giao dịch.");

        var ids = req.Lines.Select(l => l.ProductId).Distinct().ToList();
        var products = await db.Products.AsNoTracking().Where(p => ids.Contains(p.Id)).ToDictionaryAsync(p => p.Id, ct);
        var missing = ids.Where(id => !products.ContainsKey(id) || !products[id].IsActive).ToList();
        if (missing.Count > 0) throw new NotFoundException("Product", string.Join(",", missing));
        var cats = products.Values.Select(p => p.CategoryId).Distinct().ToList();
        var rules = await db.PriceRules.AsNoTracking()
            .Where(r => r.IsActive && (r.CustomerId == null || r.CustomerId == req.CustomerId)
                        && ((r.ProductId != null && ids.Contains(r.ProductId.Value)) || (r.CategoryId != null && cats.Contains(r.CategoryId.Value))))
            .ToListAsync(ct);
        var fees = await db.CustomerFees.AsNoTracking().Where(f => f.IsActive && (f.CustomerId == null || f.CustomerId == req.CustomerId)).ToListAsync(ct);

        var lines = new List<QuoteLineDto>();
        foreach (var l in req.Lines)
        {
            var p = products[l.ProductId];
            var price = PriceCalculator.PriceLine(p, l.Quantity, date, customer, customer?.PriceLevel, rules);
            var unit = l.UnitPrice ?? price.UnitPrice;
            var manual = l.UnitPrice.HasValue && l.UnitPrice.Value != price.UnitPrice;
            var warnings = new List<string>();
            if (unit < p.CostPrice) warnings.Add($"Dưới giá vốn bình quân ({p.CostPrice:N0} ₫)");
            if (manual && unit < price.UnitPrice) warnings.Add($"Sửa giá thấp hơn chính sách ({price.UnitPrice:N0} ₫)");
            var total = l.Quantity * unit;
            lines.Add(new QuoteLineDto(p.Id, p.Sku, p.Name, p.Unit, l.Quantity, price.ListPrice, price.UnitPrice, unit, manual, total, p.VatRate,
                Math.Round(total * p.VatRate / 100m, 0), p.CostPrice, unit - p.CostPrice, manual ? "Sửa tay" : price.Source, price.Steps, warnings));
        }
        var subtotal = lines.Sum(x => x.LineTotal);
        var feeLines = PriceCalculator.Fees(subtotal, date, customer, fees);
        var feeAmount = feeLines.Sum(f => f.Amount);
        var vat = lines.Sum(x => x.VatAmount) + Math.Round(feeAmount * SalesOrder.FeeVatRate / 100m, 0);
        var totalAmount = subtotal + feeAmount + vat;
        var cost = lines.Sum(x => x.Quantity * x.UnitCost);

        decimal outstanding = 0, overdue = 0;
        var warningsAll = new List<string>();
        if (customer != null)
        {
            (outstanding, overdue) = await ExposureAsync(customer.Id, excludeOrderId, date, ct);
            if (customer.CreditLimit > 0 && outstanding + totalAmount > customer.CreditLimit)
                warningsAll.Add($"Vượt hạn mức công nợ: đang nợ + đơn chờ giao {outstanding:N0} ₫ + đơn này {totalAmount:N0} ₫ > hạn mức {customer.CreditLimit:N0} ₫");
            if (overdue > 0) warningsAll.Add($"Khách đang có nợ quá hạn {overdue:N0} ₫");
        }
        foreach (var l in lines) warningsAll.AddRange(l.Warnings.Select(w => $"{l.Sku}: {w}"));

        return new QuoteResult(customer?.Id, customer?.Name, customer?.PriceLevel?.Code, date, lines, feeLines, subtotal, feeAmount, vat, totalAmount,
            cost, subtotal + feeAmount - cost, customer?.CreditLimit ?? 0, outstanding,
            customer is { CreditLimit: > 0 } ? customer.CreditLimit - outstanding : null, overdue, warningsAll);
    }

    /// <summary>Dư nợ = phải thu các đơn đã giao + giá trị đơn đã xác nhận chưa giao; quá hạn = phần phải thu đã qua hạn.</summary>
    public async Task<(decimal Outstanding, decimal Overdue)> ExposureAsync(int customerId, int? excludeOrderId, DateTime today, CancellationToken ct)
    {
        var orders = await db.SalesOrders.AsNoTracking()
            .Where(o => o.CustomerId == customerId && o.Id != excludeOrderId
                        && (o.Status == SalesOrderStatus.Delivered || o.Status == SalesOrderStatus.Confirmed || o.Status == SalesOrderStatus.PendingApproval))
            .Select(o => new { o.Status, o.TotalAmount, o.PaidAmount, o.DueDate }).ToListAsync(ct);
        var outstanding = orders.Sum(o => o.Status == SalesOrderStatus.Delivered ? o.TotalAmount - o.PaidAmount : o.TotalAmount);
        var overdue = orders.Where(o => o.Status == SalesOrderStatus.Delivered && o.DueDate < today).Sum(o => o.TotalAmount - o.PaidAmount);
        return (outstanding, overdue);
    }
}

public class QuoteHandler(PricingService pricing) : IRequestHandler<QuoteQuery, QuoteResult>
{
    public Task<QuoteResult> Handle(QuoteQuery r, CancellationToken ct) => pricing.QuoteAsync(r.Request, null, ct);
}
