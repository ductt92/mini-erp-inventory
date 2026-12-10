using MiniErp.Application.Common.Services;

namespace MiniErp.Application.Features.PurchaseOrders;

public record PurchaseSuggestionDto(int ProductId, string Sku, string ProductName, string Unit, string CategoryName,
    int OnHand, int OnOrder, int ReorderLevel, decimal AvgDailyUsage, int ReorderPoint, int TargetLevel, int SuggestedQuantity,
    int? SupplierId, string? SupplierName, decimal UnitPrice, int WarehouseId, string WarehouseName, string Reason);

/// <summary>Đề xuất mua hàng: sản phẩm có (tồn + đang về) chạm điểm đặt hàng, tính theo tốc độ xuất 90 ngày gần nhất.</summary>
public record GetPurchaseSuggestionsQuery : IRequest<IReadOnlyList<PurchaseSuggestionDto>>;

public record SuggestionItemInput(int ProductId, int SupplierId, int WarehouseId, int Quantity, decimal UnitPrice);
/// <summary>Tạo đơn nháp từ các dòng đề xuất đã chọn: mỗi cặp (nhà cung cấp, kho) một đơn.</summary>
public record CreateDraftsFromSuggestionsCommand(IReadOnlyList<SuggestionItemInput> Items) : IRequest<IReadOnlyList<PurchaseOrderListItem>>;

public class CreateDraftsFromSuggestionsValidator : AbstractValidator<CreateDraftsFromSuggestionsCommand>
{
    public CreateDraftsFromSuggestionsValidator()
    {
        RuleFor(x => x.Items).NotEmpty().WithMessage("Chọn ít nhất 1 dòng đề xuất.");
        RuleForEach(x => x.Items).ChildRules(i =>
        {
            i.RuleFor(x => x.SupplierId).GreaterThan(0).WithMessage("Dòng đề xuất chưa có nhà cung cấp.");
            i.RuleFor(x => x.WarehouseId).GreaterThan(0);
            i.RuleFor(x => x.Quantity).GreaterThan(0);
            i.RuleFor(x => x.UnitPrice).GreaterThanOrEqualTo(0);
        });
    }
}

public class PurchaseSuggestionHandlers(IAppDbContext db, IDateTimeProvider clock) :
    IRequestHandler<GetPurchaseSuggestionsQuery, IReadOnlyList<PurchaseSuggestionDto>>,
    IRequestHandler<CreateDraftsFromSuggestionsCommand, IReadOnlyList<PurchaseOrderListItem>>
{
    /// <summary>Số ngày từ lúc đặt tới lúc hàng về (ước lượng).</summary>
    public const int LeadTimeDays = 7;
    /// <summary>Đặt đủ dùng thêm bao nhiêu ngày sau khi hàng về.</summary>
    public const int CoverDays = 30;
    public const int UsageWindowDays = 90;

    private static readonly PurchaseOrderStatus[] Open =
        [PurchaseOrderStatus.Submitted, PurchaseOrderStatus.AwaitingFinalApproval, PurchaseOrderStatus.Approved, PurchaseOrderStatus.PartiallyReceived];

    public async Task<IReadOnlyList<PurchaseSuggestionDto>> Handle(GetPurchaseSuggestionsQuery r, CancellationToken ct)
    {
        var since = clock.UtcNow.AddDays(-UsageWindowDays);
        var products = await db.Products.AsNoTracking().Where(p => p.IsActive)
            .Select(p => new { p.Id, p.Sku, p.Name, p.Unit, Cat = p.Category!.Name, p.ReorderLevel, p.CostPrice }).ToListAsync(ct);
        var stock = await db.StockItems.AsNoTracking().Where(s => s.Warehouse!.IsActive)
            .Select(s => new { s.ProductId, s.WarehouseId, W = s.Warehouse!.Name, s.Quantity }).ToListAsync(ct);
        var onOrder = (await db.PurchaseOrderLines.AsNoTracking()
                .Join(db.PurchaseOrders.Where(p => Open.Contains(p.Status)), l => l.PurchaseOrderId, p => p.Id,
                    (l, p) => new { l.ProductId, Qty = l.Quantity - l.ReceivedQuantity })
                .ToListAsync(ct))
            .GroupBy(x => x.ProductId).ToDictionary(g => g.Key, g => g.Sum(x => x.Qty));
        var usage = (await db.StockTransactions.AsNoTracking()
                .Where(t => t.CreatedAt >= since && (t.Type == StockTransactionType.Issue || t.Type == StockTransactionType.SalesDelivery))
                .Select(t => new { t.ProductId, t.Quantity }).ToListAsync(ct))
            .GroupBy(x => x.ProductId).ToDictionary(g => g.Key, g => -g.Sum(x => x.Quantity));
        // nhà cung cấp và giá của lần mua gần nhất
        var lastBuys = (await db.PurchaseOrderLines.AsNoTracking()
                .Join(db.PurchaseOrders.Where(p => p.Status != PurchaseOrderStatus.Cancelled && p.Status != PurchaseOrderStatus.Rejected),
                    l => l.PurchaseOrderId, p => p.Id, (l, p) => new { l.ProductId, p.SupplierId, S = p.Supplier!.Name, p.OrderDate, l.UnitPrice, p.Supplier.IsActive })
                .Where(x => x.IsActive).ToListAsync(ct))
            .GroupBy(x => x.ProductId).ToDictionary(g => g.Key, g => g.OrderByDescending(x => x.OrderDate).First());

        var result = new List<PurchaseSuggestionDto>();
        foreach (var p in products)
        {
            var items = stock.Where(s => s.ProductId == p.Id).ToList();
            if (items.Count == 0) continue;
            var onHand = items.Sum(s => s.Quantity);
            var incoming = onOrder.GetValueOrDefault(p.Id);
            var daily = Math.Round(usage.GetValueOrDefault(p.Id) / (decimal)UsageWindowDays, 2);
            var reorderPoint = p.ReorderLevel + (int)Math.Ceiling(daily * LeadTimeDays);
            var target = p.ReorderLevel + (int)Math.Ceiling(daily * (LeadTimeDays + CoverDays));
            var available = onHand + incoming;
            if (available > reorderPoint || target - available <= 0) continue;

            var wh = items.OrderBy(s => s.Quantity).First();
            lastBuys.TryGetValue(p.Id, out var last);
            var reason = onHand <= p.ReorderLevel
                ? $"Tồn {onHand} ≤ ngưỡng {p.ReorderLevel}"
                : $"Tồn + đang về ({available}) chạm điểm đặt hàng {reorderPoint}";
            if (incoming > 0) reason += $"; đang về {incoming}";
            result.Add(new PurchaseSuggestionDto(p.Id, p.Sku, p.Name, p.Unit, p.Cat, onHand, incoming, p.ReorderLevel, daily, reorderPoint,
                target, target - available, last?.SupplierId, last?.S, last?.UnitPrice ?? p.CostPrice, wh.WarehouseId, wh.W, reason));
        }
        return result.OrderBy(x => x.SupplierName ?? "~").ThenByDescending(x => x.SuggestedQuantity).ToList();
    }

    public async Task<IReadOnlyList<PurchaseOrderListItem>> Handle(CreateDraftsFromSuggestionsCommand r, CancellationToken ct)
    {
        var supplierIds = r.Items.Select(i => i.SupplierId).Distinct().ToList();
        var whIds = r.Items.Select(i => i.WarehouseId).Distinct().ToList();
        if (await db.Suppliers.CountAsync(s => supplierIds.Contains(s.Id) && s.IsActive, ct) != supplierIds.Count)
            throw new DomainException("Có nhà cung cấp không tồn tại hoặc đã ngừng hợp tác.");
        if (await db.Warehouses.CountAsync(w => whIds.Contains(w.Id) && w.IsActive, ct) != whIds.Count)
            throw new DomainException("Có kho không tồn tại hoặc đã ngừng hoạt động.");

        var now = clock.UtcNow;
        var created = new List<PurchaseOrder>();
        foreach (var g in r.Items.GroupBy(i => (i.SupplierId, i.WarehouseId)))
        {
            var po = new PurchaseOrder
            {
                Code = await CodeGenerator.NextAsync(db.PurchaseOrders.Select(p => p.Code), db.PurchaseOrders.Local.Select(p => p.Code), $"PO{now:yyMM}-", ct),
                SupplierId = g.Key.SupplierId, WarehouseId = g.Key.WarehouseId, OrderDate = now.Date,
                ExpectedDate = now.Date.AddDays(LeadTimeDays), Note = "Tạo từ đề xuất mua hàng"
            };
            po.SetLines(g.GroupBy(i => i.ProductId).Select(x => PurchaseOrderLine.Create(x.Key, x.Sum(i => i.Quantity), x.First().UnitPrice)));
            db.PurchaseOrders.Add(po);
            created.Add(po);
        }
        await db.SaveChangesAsync(ct);
        var ids = created.Select(p => p.Id).ToList();
        return await db.PurchaseOrders.AsNoTracking().Where(p => ids.Contains(p.Id)).OrderBy(p => p.Id)
            .Select(p => new PurchaseOrderListItem(p.Id, p.Code, p.Supplier!.Name, p.Warehouse!.Name, p.OrderDate, p.Status, p.TotalAmount, p.Lines.Count, p.CreatedBy))
            .ToListAsync(ct);
    }
}
