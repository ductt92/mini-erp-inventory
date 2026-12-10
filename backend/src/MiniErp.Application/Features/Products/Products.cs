using System.Linq.Expressions;

namespace MiniErp.Application.Features.Products;

public record ProductDto(int Id, string Sku, string Name, int CategoryId, string CategoryName, string Unit,
    decimal CostPrice, decimal SalePrice, int ReorderLevel, bool IsActive, int TotalQuantity, DateTime CreatedAt, int VatRate);
public record ProductLookupDto(int Id, string Sku, string Name, string Unit, decimal CostPrice, decimal SalePrice, int VatRate);

public record GetProductsQuery : PagedRequest, IRequest<PagedResult<ProductDto>>
{
    public int? CategoryId { get; init; }
    public bool? IsActive { get; init; }
}
public record GetProductByIdQuery(int Id) : IRequest<ProductDto>;
/// <summary>Danh sách rút gọn cho dropdown – cache trên Redis, xoá cache khi sản phẩm thay đổi.</summary>
public record GetProductLookupQuery : IRequest<IReadOnlyList<ProductLookupDto>>;
public record SaveProductModel(string Sku, string Name, int CategoryId, string Unit, decimal CostPrice,
    decimal SalePrice, int ReorderLevel, bool IsActive, int VatRate = 10);
public record CreateProductCommand(SaveProductModel Model) : IRequest<ProductDto>;
public record UpdateProductCommand(int Id, SaveProductModel Model) : IRequest<ProductDto>;
public record DeleteProductCommand(int Id) : IRequest;

public class SaveProductModelValidator : AbstractValidator<SaveProductModel>
{
    public SaveProductModelValidator()
    {
        RuleFor(x => x.Sku).NotEmpty().MaximumLength(30).Matches("^[A-Za-z0-9_-]+$");
        RuleFor(x => x.Name).NotEmpty().MaximumLength(200);
        RuleFor(x => x.CategoryId).GreaterThan(0);
        RuleFor(x => x.Unit).NotEmpty().MaximumLength(20);
        RuleFor(x => x.CostPrice).GreaterThanOrEqualTo(0);
        RuleFor(x => x.SalePrice).GreaterThanOrEqualTo(0);
        RuleFor(x => x.ReorderLevel).GreaterThanOrEqualTo(0);
        RuleFor(x => x.VatRate).Must(v => v is 0 or 5 or 8 or 10).WithMessage("Thuế suất GTGT chỉ được 0, 5, 8 hoặc 10%.");
    }
}
public class CreateProductValidator : AbstractValidator<CreateProductCommand>
{
    public CreateProductValidator() => RuleFor(x => x.Model).SetValidator(new SaveProductModelValidator());
}
public class UpdateProductValidator : AbstractValidator<UpdateProductCommand>
{
    public UpdateProductValidator() => RuleFor(x => x.Model).SetValidator(new SaveProductModelValidator());
}

public class ProductHandlers(IAppDbContext db, ICacheService cache) :
    IRequestHandler<GetProductsQuery, PagedResult<ProductDto>>,
    IRequestHandler<GetProductByIdQuery, ProductDto>,
    IRequestHandler<GetProductLookupQuery, IReadOnlyList<ProductLookupDto>>,
    IRequestHandler<CreateProductCommand, ProductDto>,
    IRequestHandler<UpdateProductCommand, ProductDto>,
    IRequestHandler<DeleteProductCommand>
{
    private Dictionary<string, Expression<Func<Product, object>>> Sort => new()
    {
        ["id"] = x => x.Id, ["sku"] = x => x.Sku, ["name"] = x => x.Name, ["categoryName"] = x => x.Category!.Name,
        ["costPrice"] = x => x.CostPrice, ["salePrice"] = x => x.SalePrice,
        ["totalQuantity"] = x => db.StockItems.Where(s => s.ProductId == x.Id).Sum(s => (int?)s.Quantity) ?? 0
    };

    private Expression<Func<Product, ProductDto>> ToDto => p => new ProductDto(
        p.Id, p.Sku, p.Name, p.CategoryId, p.Category!.Name, p.Unit, p.CostPrice, p.SalePrice, p.ReorderLevel, p.IsActive,
        db.StockItems.Where(s => s.ProductId == p.Id).Sum(s => (int?)s.Quantity) ?? 0, p.CreatedAt, p.VatRate);

    public Task<PagedResult<ProductDto>> Handle(GetProductsQuery r, CancellationToken ct)
    {
        var q = db.Products.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(r.Search)) q = q.Where(x => x.Sku.Contains(r.Search) || x.Name.Contains(r.Search));
        if (r.CategoryId.HasValue) q = q.Where(x => x.CategoryId == r.CategoryId);
        if (r.IsActive.HasValue) q = q.Where(x => x.IsActive == r.IsActive);
        return q.OrderByKey(r.SortBy, r.SortDesc, Sort, "id").Select(ToDto).ToPagedAsync(r, ct);
    }

    public async Task<ProductDto> Handle(GetProductByIdQuery r, CancellationToken ct) =>
        await db.Products.AsNoTracking().Where(x => x.Id == r.Id).Select(ToDto).FirstOrDefaultAsync(ct)
        ?? throw new NotFoundException("Product", r.Id);

    public Task<IReadOnlyList<ProductLookupDto>> Handle(GetProductLookupQuery r, CancellationToken ct) =>
        cache.GetOrCreateAsync<IReadOnlyList<ProductLookupDto>>(CacheAreas.Products, "lookup", async () =>
            await db.Products.AsNoTracking().Where(p => p.IsActive).OrderBy(p => p.Sku)
                .Select(p => new ProductLookupDto(p.Id, p.Sku, p.Name, p.Unit, p.CostPrice, p.SalePrice, p.VatRate)).ToListAsync(ct),
            TimeSpan.FromMinutes(30), ct);

    public async Task<ProductDto> Handle(CreateProductCommand r, CancellationToken ct)
    {
        var e = new Product();
        await Apply(e, r.Model, null, ct);
        db.Products.Add(e);
        await db.SaveChangesAsync(ct);
        await cache.InvalidateAsync(CacheAreas.Products, ct);
        return await Handle(new GetProductByIdQuery(e.Id), ct);
    }

    public async Task<ProductDto> Handle(UpdateProductCommand r, CancellationToken ct)
    {
        var e = await db.Products.FindAsync([r.Id], ct) ?? throw new NotFoundException("Product", r.Id);
        await Apply(e, r.Model, r.Id, ct);
        await db.SaveChangesAsync(ct);
        await cache.InvalidateAsync(CacheAreas.Products, ct);
        return await Handle(new GetProductByIdQuery(e.Id), ct);
    }

    public async Task Handle(DeleteProductCommand r, CancellationToken ct)
    {
        var e = await db.Products.FindAsync([r.Id], ct) ?? throw new NotFoundException("Product", r.Id);
        if (await db.StockTransactions.AnyAsync(t => t.ProductId == r.Id, ct) || await db.PurchaseOrderLines.AnyAsync(l => l.ProductId == r.Id, ct))
            throw new ConflictException("Sản phẩm đã phát sinh giao dịch, chỉ có thể ngừng kinh doanh (IsActive = false).");
        db.StockItems.RemoveRange(db.StockItems.Where(s => s.ProductId == r.Id));
        db.Products.Remove(e);
        await db.SaveChangesAsync(ct);
        await cache.InvalidateAsync(CacheAreas.Products, ct);
    }

    private async Task Apply(Product e, SaveProductModel m, int? id, CancellationToken ct)
    {
        var sku = m.Sku.Trim().ToUpperInvariant();
        if (await db.Products.AnyAsync(p => p.Sku == sku && p.Id != id, ct)) throw new ConflictException($"SKU '{sku}' đã tồn tại.");
        if (!await db.Categories.AnyAsync(c => c.Id == m.CategoryId, ct)) throw new NotFoundException("Category", m.CategoryId);
        // giá vốn là bình quân gia quyền do hệ thống tính; chỉ nhập tay được khi sản phẩm chưa phát sinh nhập xuất
        if (id == null || !await db.StockTransactions.AnyAsync(t => t.ProductId == id, ct)) e.CostPrice = m.CostPrice;
        e.Sku = sku; e.Name = m.Name.Trim(); e.CategoryId = m.CategoryId; e.Unit = m.Unit.Trim();
        e.SalePrice = m.SalePrice; e.ReorderLevel = m.ReorderLevel; e.IsActive = m.IsActive; e.VatRate = m.VatRate;
    }
}
