using System.Linq.Expressions;

namespace MiniErp.Application.Features.Sales;

public record CustomerDto(int Id, string Code, string Name, string? TaxCode, string? Phone, string? Email, string? Address,
    int? PriceLevelId, string? PriceLevelCode, int PaymentTermDays, decimal CreditLimit, bool IsActive, DateTime CreatedAt);

public record GetCustomersQuery : PagedRequest, IRequest<PagedResult<CustomerDto>>
{
    public bool? IsActive { get; init; }
    public int? PriceLevelId { get; init; }
}
public record GetCustomerByIdQuery(int Id) : IRequest<CustomerDto>;
public record SaveCustomerModel(string Code, string Name, string? TaxCode, string? Phone, string? Email, string? Address,
    int? PriceLevelId, int PaymentTermDays, decimal CreditLimit, bool IsActive);
public record CreateCustomerCommand(SaveCustomerModel Model) : IRequest<CustomerDto>;
public record UpdateCustomerCommand(int Id, SaveCustomerModel Model) : IRequest<CustomerDto>;
public record DeleteCustomerCommand(int Id) : IRequest;

public class SaveCustomerModelValidator : AbstractValidator<SaveCustomerModel>
{
    public SaveCustomerModelValidator()
    {
        RuleFor(x => x.Code).NotEmpty().MaximumLength(20).Matches("^[A-Za-z0-9_-]+$");
        RuleFor(x => x.Name).NotEmpty().MaximumLength(200);
        RuleFor(x => x.TaxCode).MaximumLength(20);
        RuleFor(x => x.Phone).MaximumLength(20);
        RuleFor(x => x.Email).EmailAddress().When(x => !string.IsNullOrEmpty(x.Email));
        RuleFor(x => x.PaymentTermDays).InclusiveBetween(0, 365);
        RuleFor(x => x.CreditLimit).GreaterThanOrEqualTo(0);
    }
}
public class CreateCustomerValidator : AbstractValidator<CreateCustomerCommand>
{
    public CreateCustomerValidator() => RuleFor(x => x.Model).SetValidator(new SaveCustomerModelValidator());
}
public class UpdateCustomerValidator : AbstractValidator<UpdateCustomerCommand>
{
    public UpdateCustomerValidator() => RuleFor(x => x.Model).SetValidator(new SaveCustomerModelValidator());
}

public class CustomerHandlers(IAppDbContext db) :
    IRequestHandler<GetCustomersQuery, PagedResult<CustomerDto>>,
    IRequestHandler<GetCustomerByIdQuery, CustomerDto>,
    IRequestHandler<CreateCustomerCommand, CustomerDto>,
    IRequestHandler<UpdateCustomerCommand, CustomerDto>,
    IRequestHandler<DeleteCustomerCommand>
{
    private static readonly Dictionary<string, Expression<Func<Customer, object>>> Sort = new()
    {
        ["id"] = x => x.Id, ["code"] = x => x.Code, ["name"] = x => x.Name, ["paymentTermDays"] = x => x.PaymentTermDays,
        ["priceLevelCode"] = x => x.PriceLevel!.Code
    };

    private static readonly Expression<Func<Customer, CustomerDto>> ToDto = c => new CustomerDto(c.Id, c.Code, c.Name, c.TaxCode, c.Phone,
        c.Email, c.Address, c.PriceLevelId, c.PriceLevel != null ? c.PriceLevel.Code : null, c.PaymentTermDays, c.CreditLimit, c.IsActive, c.CreatedAt);

    public Task<PagedResult<CustomerDto>> Handle(GetCustomersQuery r, CancellationToken ct)
    {
        var q = db.Customers.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(r.Search))
            q = q.Where(x => x.Code.Contains(r.Search) || x.Name.Contains(r.Search) || (x.TaxCode != null && x.TaxCode.Contains(r.Search)));
        if (r.IsActive.HasValue) q = q.Where(x => x.IsActive == r.IsActive);
        if (r.PriceLevelId.HasValue) q = q.Where(x => x.PriceLevelId == r.PriceLevelId);
        return q.OrderByKey(r.SortBy, r.SortDesc, Sort, "id").Select(ToDto).ToPagedAsync(r, ct);
    }

    public async Task<CustomerDto> Handle(GetCustomerByIdQuery r, CancellationToken ct) =>
        await db.Customers.AsNoTracking().Where(x => x.Id == r.Id).Select(ToDto).FirstOrDefaultAsync(ct)
        ?? throw new NotFoundException("Customer", r.Id);

    public async Task<CustomerDto> Handle(CreateCustomerCommand r, CancellationToken ct)
    {
        var e = new Customer();
        await Apply(e, r.Model, null, ct);
        db.Customers.Add(e);
        await db.SaveChangesAsync(ct);
        return await Handle(new GetCustomerByIdQuery(e.Id), ct);
    }

    public async Task<CustomerDto> Handle(UpdateCustomerCommand r, CancellationToken ct)
    {
        var e = await db.Customers.FindAsync([r.Id], ct) ?? throw new NotFoundException("Customer", r.Id);
        await Apply(e, r.Model, r.Id, ct);
        await db.SaveChangesAsync(ct);
        return await Handle(new GetCustomerByIdQuery(e.Id), ct);
    }

    public async Task Handle(DeleteCustomerCommand r, CancellationToken ct)
    {
        var e = await db.Customers.FindAsync([r.Id], ct) ?? throw new NotFoundException("Customer", r.Id);
        if (await db.SalesOrders.AnyAsync(o => o.CustomerId == r.Id, ct) || await db.CustomerReceipts.AnyAsync(o => o.CustomerId == r.Id, ct))
            throw new ConflictException("Khách hàng đã có đơn bán / phiếu thu, chỉ có thể ngừng giao dịch (IsActive = false).");
        db.PriceRules.RemoveRange(db.PriceRules.Where(x => x.CustomerId == r.Id));
        db.CustomerFees.RemoveRange(db.CustomerFees.Where(x => x.CustomerId == r.Id));
        db.Customers.Remove(e);
        await db.SaveChangesAsync(ct);
    }

    private async Task Apply(Customer e, SaveCustomerModel m, int? id, CancellationToken ct)
    {
        var code = m.Code.Trim().ToUpperInvariant();
        if (await db.Customers.AnyAsync(s => s.Code == code && s.Id != id, ct)) throw new ConflictException($"Mã khách hàng '{code}' đã tồn tại.");
        if (m.PriceLevelId.HasValue && !await db.PriceLevels.AnyAsync(l => l.Id == m.PriceLevelId, ct)) throw new NotFoundException("PriceLevel", m.PriceLevelId);
        e.Code = code; e.Name = m.Name.Trim(); e.TaxCode = m.TaxCode; e.Phone = m.Phone; e.Email = m.Email; e.Address = m.Address;
        e.PriceLevelId = m.PriceLevelId; e.PaymentTermDays = m.PaymentTermDays; e.CreditLimit = m.CreditLimit; e.IsActive = m.IsActive;
    }
}

// ----------------------------------------------------------------------------------------------- Mức giá P

public record PriceLevelDto(int Id, string Code, string Name, decimal DiscountPercent, string? Description, int CustomerCount);
public record GetPriceLevelsQuery : PagedRequest, IRequest<PagedResult<PriceLevelDto>>;
public record SavePriceLevelModel(string Code, string Name, decimal DiscountPercent, string? Description);
public record CreatePriceLevelCommand(SavePriceLevelModel Model) : IRequest<PriceLevelDto>;
public record UpdatePriceLevelCommand(int Id, SavePriceLevelModel Model) : IRequest<PriceLevelDto>;
public record DeletePriceLevelCommand(int Id) : IRequest;

public class SavePriceLevelModelValidator : AbstractValidator<SavePriceLevelModel>
{
    public SavePriceLevelModelValidator()
    {
        RuleFor(x => x.Code).NotEmpty().MaximumLength(10);
        RuleFor(x => x.Name).NotEmpty().MaximumLength(100);
        RuleFor(x => x.DiscountPercent).InclusiveBetween(0, 50).WithMessage("Chiết khấu mức giá từ 0 tới 50%.");
    }
}
public class CreatePriceLevelValidator : AbstractValidator<CreatePriceLevelCommand>
{
    public CreatePriceLevelValidator() => RuleFor(x => x.Model).SetValidator(new SavePriceLevelModelValidator());
}
public class UpdatePriceLevelValidator : AbstractValidator<UpdatePriceLevelCommand>
{
    public UpdatePriceLevelValidator() => RuleFor(x => x.Model).SetValidator(new SavePriceLevelModelValidator());
}

public class PriceLevelHandlers(IAppDbContext db) :
    IRequestHandler<GetPriceLevelsQuery, PagedResult<PriceLevelDto>>,
    IRequestHandler<CreatePriceLevelCommand, PriceLevelDto>,
    IRequestHandler<UpdatePriceLevelCommand, PriceLevelDto>,
    IRequestHandler<DeletePriceLevelCommand>
{
    private static readonly Dictionary<string, Expression<Func<PriceLevel, object>>> Sort = new()
    {
        ["id"] = x => x.Id, ["code"] = x => x.Code
    };

    private IQueryable<PriceLevelDto> Query => db.PriceLevels.AsNoTracking().Select(l => new PriceLevelDto(l.Id, l.Code, l.Name,
        l.DiscountPercent, l.Description, db.Customers.Count(c => c.PriceLevelId == l.Id)));

    public Task<PagedResult<PriceLevelDto>> Handle(GetPriceLevelsQuery r, CancellationToken ct) =>
        db.PriceLevels.AsNoTracking().Where(l => string.IsNullOrEmpty(r.Search) || l.Code.Contains(r.Search) || l.Name.Contains(r.Search))
            .OrderByKey(r.SortBy, r.SortDesc, Sort, "code")
            .Select(l => new PriceLevelDto(l.Id, l.Code, l.Name, l.DiscountPercent, l.Description, db.Customers.Count(c => c.PriceLevelId == l.Id)))
            .ToPagedAsync(r, ct);

    public async Task<PriceLevelDto> Handle(CreatePriceLevelCommand r, CancellationToken ct)
    {
        var e = new PriceLevel();
        await Apply(e, r.Model, null, ct);
        db.PriceLevels.Add(e);
        await db.SaveChangesAsync(ct);
        return await Query.FirstAsync(x => x.Id == e.Id, ct);
    }

    public async Task<PriceLevelDto> Handle(UpdatePriceLevelCommand r, CancellationToken ct)
    {
        var e = await db.PriceLevels.FindAsync([r.Id], ct) ?? throw new NotFoundException("PriceLevel", r.Id);
        await Apply(e, r.Model, r.Id, ct);
        await db.SaveChangesAsync(ct);
        return await Query.FirstAsync(x => x.Id == e.Id, ct);
    }

    public async Task Handle(DeletePriceLevelCommand r, CancellationToken ct)
    {
        var e = await db.PriceLevels.FindAsync([r.Id], ct) ?? throw new NotFoundException("PriceLevel", r.Id);
        if (await db.Customers.AnyAsync(c => c.PriceLevelId == r.Id, ct)) throw new ConflictException("Mức giá đang gán cho khách hàng, không xoá được.");
        db.PriceLevels.Remove(e);
        await db.SaveChangesAsync(ct);
    }

    private async Task Apply(PriceLevel e, SavePriceLevelModel m, int? id, CancellationToken ct)
    {
        var code = m.Code.Trim().ToUpperInvariant();
        if (await db.PriceLevels.AnyAsync(s => s.Code == code && s.Id != id, ct)) throw new ConflictException($"Mức giá '{code}' đã tồn tại.");
        e.Code = code; e.Name = m.Name.Trim(); e.DiscountPercent = m.DiscountPercent; e.Description = m.Description;
    }
}
