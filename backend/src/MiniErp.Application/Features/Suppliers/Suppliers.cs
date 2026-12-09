using System.Linq.Expressions;

namespace MiniErp.Application.Features.Suppliers;

public record SupplierDto(int Id, string Code, string Name, string? TaxCode, string? Phone, string? Email,
    string? Address, int PaymentTermDays, bool IsActive, DateTime CreatedAt);

public record GetSuppliersQuery : PagedRequest, IRequest<PagedResult<SupplierDto>>
{
    public bool? IsActive { get; init; }
}
public record GetSupplierByIdQuery(int Id) : IRequest<SupplierDto>;
public record SaveSupplierModel(string Code, string Name, string? TaxCode, string? Phone, string? Email,
    string? Address, int PaymentTermDays, bool IsActive);
public record CreateSupplierCommand(SaveSupplierModel Model) : IRequest<SupplierDto>;
public record UpdateSupplierCommand(int Id, SaveSupplierModel Model) : IRequest<SupplierDto>;
public record DeleteSupplierCommand(int Id) : IRequest;

public class SaveSupplierModelValidator : AbstractValidator<SaveSupplierModel>
{
    public SaveSupplierModelValidator()
    {
        RuleFor(x => x.Code).NotEmpty().MaximumLength(20).Matches("^[A-Za-z0-9_-]+$");
        RuleFor(x => x.Name).NotEmpty().MaximumLength(200);
        RuleFor(x => x.TaxCode).MaximumLength(20);
        RuleFor(x => x.Phone).MaximumLength(20);
        RuleFor(x => x.Email).EmailAddress().When(x => !string.IsNullOrEmpty(x.Email));
        RuleFor(x => x.PaymentTermDays).InclusiveBetween(0, 365);
    }
}
public class CreateSupplierValidator : AbstractValidator<CreateSupplierCommand>
{
    public CreateSupplierValidator() => RuleFor(x => x.Model).SetValidator(new SaveSupplierModelValidator());
}
public class UpdateSupplierValidator : AbstractValidator<UpdateSupplierCommand>
{
    public UpdateSupplierValidator() => RuleFor(x => x.Model).SetValidator(new SaveSupplierModelValidator());
}

public class SupplierHandlers(IAppDbContext db) :
    IRequestHandler<GetSuppliersQuery, PagedResult<SupplierDto>>,
    IRequestHandler<GetSupplierByIdQuery, SupplierDto>,
    IRequestHandler<CreateSupplierCommand, SupplierDto>,
    IRequestHandler<UpdateSupplierCommand, SupplierDto>,
    IRequestHandler<DeleteSupplierCommand>
{
    private static readonly Dictionary<string, Expression<Func<Supplier, object>>> Sort = new()
    {
        ["id"] = x => x.Id, ["code"] = x => x.Code, ["name"] = x => x.Name,
        ["paymentTermDays"] = x => x.PaymentTermDays, ["createdAt"] = x => x.CreatedAt
    };

    private static readonly Expression<Func<Supplier, SupplierDto>> ToDto = s =>
        new SupplierDto(s.Id, s.Code, s.Name, s.TaxCode, s.Phone, s.Email, s.Address, s.PaymentTermDays, s.IsActive, s.CreatedAt);

    public Task<PagedResult<SupplierDto>> Handle(GetSuppliersQuery r, CancellationToken ct)
    {
        var q = db.Suppliers.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(r.Search))
            q = q.Where(x => x.Code.Contains(r.Search) || x.Name.Contains(r.Search) || (x.TaxCode != null && x.TaxCode.Contains(r.Search)));
        if (r.IsActive.HasValue) q = q.Where(x => x.IsActive == r.IsActive);
        return q.OrderByKey(r.SortBy, r.SortDesc, Sort, "id").Select(ToDto).ToPagedAsync(r, ct);
    }

    public async Task<SupplierDto> Handle(GetSupplierByIdQuery r, CancellationToken ct) =>
        await db.Suppliers.AsNoTracking().Where(x => x.Id == r.Id).Select(ToDto).FirstOrDefaultAsync(ct)
        ?? throw new NotFoundException("Supplier", r.Id);

    public async Task<SupplierDto> Handle(CreateSupplierCommand r, CancellationToken ct)
    {
        var entity = new Supplier();
        await Apply(entity, r.Model, null, ct);
        db.Suppliers.Add(entity);
        await db.SaveChangesAsync(ct);
        return await Handle(new GetSupplierByIdQuery(entity.Id), ct);
    }

    public async Task<SupplierDto> Handle(UpdateSupplierCommand r, CancellationToken ct)
    {
        var entity = await db.Suppliers.FindAsync([r.Id], ct) ?? throw new NotFoundException("Supplier", r.Id);
        await Apply(entity, r.Model, r.Id, ct);
        await db.SaveChangesAsync(ct);
        return await Handle(new GetSupplierByIdQuery(entity.Id), ct);
    }

    public async Task Handle(DeleteSupplierCommand r, CancellationToken ct)
    {
        var entity = await db.Suppliers.FindAsync([r.Id], ct) ?? throw new NotFoundException("Supplier", r.Id);
        if (await db.PurchaseOrders.AnyAsync(p => p.SupplierId == r.Id, ct) || await db.SupplierPayments.AnyAsync(p => p.SupplierId == r.Id, ct))
            throw new ConflictException("Nhà cung cấp đã có đơn mua / phiếu chi, chỉ có thể ngừng hoạt động (IsActive = false).");
        db.Suppliers.Remove(entity);
        await db.SaveChangesAsync(ct);
    }

    private async Task Apply(Supplier e, SaveSupplierModel m, int? id, CancellationToken ct)
    {
        var code = m.Code.Trim().ToUpperInvariant();
        if (await db.Suppliers.AnyAsync(s => s.Code == code && s.Id != id, ct))
            throw new ConflictException($"Mã nhà cung cấp '{code}' đã tồn tại.");
        e.Code = code; e.Name = m.Name.Trim(); e.TaxCode = m.TaxCode; e.Phone = m.Phone; e.Email = m.Email;
        e.Address = m.Address; e.PaymentTermDays = m.PaymentTermDays; e.IsActive = m.IsActive;
    }
}
