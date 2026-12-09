using System.Linq.Expressions;

namespace MiniErp.Application.Features.Categories;

public record CategoryDto(int Id, string Code, string Name, string? Description, int ProductCount, DateTime CreatedAt);

public record GetCategoriesQuery : PagedRequest, IRequest<PagedResult<CategoryDto>>;
public record GetCategoryByIdQuery(int Id) : IRequest<CategoryDto>;
public record CreateCategoryCommand(string Code, string Name, string? Description) : IRequest<CategoryDto>;
public record UpdateCategoryCommand(int Id, string Code, string Name, string? Description) : IRequest<CategoryDto>;
public record DeleteCategoryCommand(int Id) : IRequest;

public class CategoryValidator : AbstractValidator<CreateCategoryCommand>
{
    public CategoryValidator()
    {
        RuleFor(x => x.Code).NotEmpty().MaximumLength(20).Matches("^[A-Za-z0-9_-]+$");
        RuleFor(x => x.Name).NotEmpty().MaximumLength(100);
        RuleFor(x => x.Description).MaximumLength(500);
    }
}

public class UpdateCategoryValidator : AbstractValidator<UpdateCategoryCommand>
{
    public UpdateCategoryValidator()
    {
        RuleFor(x => x.Code).NotEmpty().MaximumLength(20).Matches("^[A-Za-z0-9_-]+$");
        RuleFor(x => x.Name).NotEmpty().MaximumLength(100);
        RuleFor(x => x.Description).MaximumLength(500);
    }
}

public class CategoryHandlers(IAppDbContext db) :
    IRequestHandler<GetCategoriesQuery, PagedResult<CategoryDto>>,
    IRequestHandler<GetCategoryByIdQuery, CategoryDto>,
    IRequestHandler<CreateCategoryCommand, CategoryDto>,
    IRequestHandler<UpdateCategoryCommand, CategoryDto>,
    IRequestHandler<DeleteCategoryCommand>
{
    private static readonly Dictionary<string, Expression<Func<Category, object>>> Sort = new()
    {
        ["id"] = x => x.Id, ["code"] = x => x.Code, ["name"] = x => x.Name,
        ["productCount"] = x => x.Products.Count, ["createdAt"] = x => x.CreatedAt
    };

    private static readonly Expression<Func<Category, CategoryDto>> ToDto =
        c => new CategoryDto(c.Id, c.Code, c.Name, c.Description, c.Products.Count, c.CreatedAt);

    // Lọc + sắp xếp trên entity trước, project sang DTO sau cùng để EF dịch được ra SQL.
    public Task<PagedResult<CategoryDto>> Handle(GetCategoriesQuery r, CancellationToken ct)
    {
        var q = db.Categories.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(r.Search))
            q = q.Where(x => x.Code.Contains(r.Search) || x.Name.Contains(r.Search));
        return q.OrderByKey(r.SortBy, r.SortDesc, Sort, "id").Select(ToDto).ToPagedAsync(r, ct);
    }

    public async Task<CategoryDto> Handle(GetCategoryByIdQuery r, CancellationToken ct) =>
        await db.Categories.AsNoTracking().Where(x => x.Id == r.Id).Select(ToDto).FirstOrDefaultAsync(ct)
        ?? throw new NotFoundException("Category", r.Id);

    public async Task<CategoryDto> Handle(CreateCategoryCommand r, CancellationToken ct)
    {
        await EnsureUniqueCode(r.Code, null, ct);
        var entity = new Category { Code = r.Code.Trim().ToUpperInvariant(), Name = r.Name.Trim(), Description = r.Description };
        db.Categories.Add(entity);
        await db.SaveChangesAsync(ct);
        return await Handle(new GetCategoryByIdQuery(entity.Id), ct);
    }

    public async Task<CategoryDto> Handle(UpdateCategoryCommand r, CancellationToken ct)
    {
        var entity = await db.Categories.FindAsync([r.Id], ct) ?? throw new NotFoundException("Category", r.Id);
        await EnsureUniqueCode(r.Code, r.Id, ct);
        entity.Code = r.Code.Trim().ToUpperInvariant();
        entity.Name = r.Name.Trim();
        entity.Description = r.Description;
        await db.SaveChangesAsync(ct);
        return await Handle(new GetCategoryByIdQuery(entity.Id), ct);
    }

    public async Task Handle(DeleteCategoryCommand r, CancellationToken ct)
    {
        var entity = await db.Categories.FindAsync([r.Id], ct) ?? throw new NotFoundException("Category", r.Id);
        if (await db.Products.AnyAsync(p => p.CategoryId == r.Id, ct))
            throw new ConflictException("Không thể xoá danh mục đang có sản phẩm.");
        db.Categories.Remove(entity);
        await db.SaveChangesAsync(ct);
    }

    private async Task EnsureUniqueCode(string code, int? exceptId, CancellationToken ct)
    {
        var normalized = code.Trim().ToUpperInvariant();
        if (await db.Categories.AnyAsync(c => c.Code == normalized && c.Id != exceptId, ct))
            throw new ConflictException($"Mã danh mục '{normalized}' đã tồn tại.");
    }
}
