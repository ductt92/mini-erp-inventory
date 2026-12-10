namespace MiniErp.Application.Features.Reports;

public record AgingRow(int PartnerId, string PartnerCode, string PartnerName, int Documents, decimal Total, decimal NotDue,
    decimal Days1To30, decimal Days31To60, decimal Days61To90, decimal Over90);
public record AgingReport(string Kind, DateTime AsOf, IReadOnlyList<AgingRow> Rows, AgingRow Total);
public record CustomerDebtRow(int CustomerId, string CustomerCode, string CustomerName, string? PriceLevel, decimal TotalSold, decimal TotalReceived,
    decimal Balance, decimal OverdueAmount, decimal CreditLimit, decimal? AvailableCredit, DateTime? LastDeliveryDate);
public record RevenueCostRow(string Key, string Label, int Quantity, decimal Revenue, decimal Cost, decimal GrossProfit, decimal MarginPercent, int Orders);
public record RevenueCostReport(DateTime From, DateTime To, string GroupBy, IReadOnlyList<RevenueCostRow> Rows, RevenueCostRow Total);
public record MonthlyPoint(string Month, decimal Revenue, decimal Cost, decimal GrossProfit, decimal Purchases);
public record SalesSummary(decimal RevenueThisMonth, decimal GrossProfitThisMonth, decimal ReceivableBalance, decimal OverdueReceivable,
    int PendingSalesApproval, int AwaitingFinalApproval, int OrdersToDeliver, IReadOnlyList<MonthlyPoint> Months);

/// <summary>Tuổi nợ: kind = payable (phải trả NCC theo phiếu nhập) hoặc receivable (phải thu KH theo đơn đã giao).</summary>
public record GetAgingQuery(string Kind) : IRequest<AgingReport>;
public record GetCustomerDebtQuery : IRequest<IReadOnlyList<CustomerDebtRow>>;
/// <summary>Báo cáo doanh thu – giá vốn – lãi gộp; groupBy = month | customer | product | category.</summary>
public record GetRevenueCostQuery(DateTime? From, DateTime? To, string? GroupBy) : IRequest<RevenueCostReport>;
public record GetSalesSummaryQuery : IRequest<SalesSummary>;

/// <summary>Báo cáo tính bằng LINQ, cộng ở phía ứng dụng để chạy được cả trên SQLite (bản demo) lẫn SQL Server.</summary>
public class AnalyticsHandlers(IAppDbContext db, IDateTimeProvider clock) :
    IRequestHandler<GetAgingQuery, AgingReport>,
    IRequestHandler<GetCustomerDebtQuery, IReadOnlyList<CustomerDebtRow>>,
    IRequestHandler<GetRevenueCostQuery, RevenueCostReport>,
    IRequestHandler<GetSalesSummaryQuery, SalesSummary>
{
    private record OpenDoc(int PartnerId, string Code, string Name, decimal Open, DateTime Due);

    public async Task<AgingReport> Handle(GetAgingQuery r, CancellationToken ct)
    {
        var today = clock.UtcNow.Date;
        var payable = !string.Equals(r.Kind, "receivable", StringComparison.OrdinalIgnoreCase);
        List<OpenDoc> docs = payable
            ? (await db.GoodsReceipts.AsNoTracking().Select(g => new { g.SupplierId, g.Supplier!.Code, g.Supplier.Name, g.TotalAmount, g.PaidAmount, g.DueDate }).ToListAsync(ct))
                .Select(g => new OpenDoc(g.SupplierId, g.Code, g.Name, g.TotalAmount - g.PaidAmount, g.DueDate)).ToList()
            : (await db.SalesOrders.AsNoTracking().Where(o => o.Status == SalesOrderStatus.Delivered)
                    .Select(o => new { o.CustomerId, o.Customer!.Code, o.Customer.Name, o.TotalAmount, o.PaidAmount, o.DueDate }).ToListAsync(ct))
                .Select(o => new OpenDoc(o.CustomerId, o.Code, o.Name, o.TotalAmount - o.PaidAmount, o.DueDate!.Value)).ToList();

        AgingRow Row(int id, string code, string name, IReadOnlyCollection<OpenDoc> ds)
        {
            decimal Bucket(int min, int max) => ds.Where(d => (today - d.Due.Date).Days >= min && (today - d.Due.Date).Days <= max).Sum(d => d.Open);
            return new AgingRow(id, code, name, ds.Count, ds.Sum(d => d.Open), ds.Where(d => d.Due.Date >= today).Sum(d => d.Open),
                Bucket(1, 30), Bucket(31, 60), Bucket(61, 90), Bucket(91, int.MaxValue));
        }
        var open = docs.Where(d => d.Open > 0).ToList();
        var rows = open.GroupBy(d => d.PartnerId).Select(g => Row(g.Key, g.First().Code, g.First().Name, g.ToList()))
            .OrderByDescending(x => x.Total).ToList();
        return new AgingReport(payable ? "payable" : "receivable", today, rows, Row(0, "", "Tổng cộng", open));
    }

    public async Task<IReadOnlyList<CustomerDebtRow>> Handle(GetCustomerDebtQuery r, CancellationToken ct)
    {
        var today = clock.UtcNow.Date;
        var customers = await db.Customers.AsNoTracking().Include(c => c.PriceLevel).ToListAsync(ct);
        var orders = await db.SalesOrders.AsNoTracking().Where(o => o.Status == SalesOrderStatus.Delivered)
            .Select(o => new { o.CustomerId, o.TotalAmount, o.PaidAmount, o.DueDate, o.DeliveredAt }).ToListAsync(ct);
        var receipts = (await db.CustomerReceipts.AsNoTracking().Select(x => new { x.CustomerId, x.Amount }).ToListAsync(ct))
            .GroupBy(x => x.CustomerId).ToDictionary(g => g.Key, g => g.Sum(x => x.Amount));
        return customers.Select(c =>
        {
            var os = orders.Where(o => o.CustomerId == c.Id).ToList();
            var balance = os.Sum(o => o.TotalAmount - o.PaidAmount);
            return new CustomerDebtRow(c.Id, c.Code, c.Name, c.PriceLevel?.Code, os.Sum(o => o.TotalAmount), receipts.GetValueOrDefault(c.Id), balance,
                os.Where(o => o.DueDate < today).Sum(o => o.TotalAmount - o.PaidAmount), c.CreditLimit,
                c.CreditLimit > 0 ? c.CreditLimit - balance : null, os.Max(o => o.DeliveredAt));
        }).Where(x => x.TotalSold > 0 || x.TotalReceived > 0).OrderByDescending(x => x.Balance).ToList();
    }

    public async Task<RevenueCostReport> Handle(GetRevenueCostQuery r, CancellationToken ct)
    {
        var now = clock.UtcNow;
        var from = (r.From ?? new DateTime(now.Year, 1, 1)).Date;
        var to = (r.To ?? now).Date.AddDays(1);
        var groupBy = (r.GroupBy ?? "month").ToLowerInvariant();
        var lines = await db.SalesOrderLines.AsNoTracking()
            .Join(db.SalesOrders.Where(o => o.Status == SalesOrderStatus.Delivered && o.DeliveredAt >= from && o.DeliveredAt < to),
                l => l.SalesOrderId, o => o.Id,
                (l, o) => new { o.Id, o.DeliveredAt, o.CustomerId, C = o.Customer!.Name, CCode = o.Customer.Code, l.ProductId, P = l.Product!.Name, l.Product.Sku,
                    Cat = l.Product.Category!.Name, l.Quantity, l.UnitPrice, l.UnitCost })
            .ToListAsync(ct);
        var fees = await db.SalesOrderFees.AsNoTracking()
            .Join(db.SalesOrders.Where(o => o.Status == SalesOrderStatus.Delivered && o.DeliveredAt >= from && o.DeliveredAt < to),
                f => f.SalesOrderId, o => o.Id, (f, o) => new { o.Id, o.DeliveredAt, o.CustomerId, C = o.Customer!.Name, CCode = o.Customer.Code, f.Amount })
            .ToListAsync(ct);

        var items = lines.Select(l => (OrderId: l.Id, Month: l.DeliveredAt!.Value.ToString("yyyy-MM"), Customer: (l.CCode, l.C), Product: (l.Sku, l.P), l.Cat,
                Qty: l.Quantity, Revenue: l.Quantity * l.UnitPrice, Cost: l.Quantity * l.UnitCost))
            .Concat(fees.Select(f => (OrderId: f.Id, Month: f.DeliveredAt!.Value.ToString("yyyy-MM"), Customer: (f.CCode, f.C), Product: ("FEE", "Phí theo đơn"),
                Cat: "Phí theo đơn", Qty: 0, Revenue: f.Amount, Cost: 0m)))
            .ToList();
        RevenueCostRow Make(string key, string label, IEnumerable<(int OrderId, string Month, (string, string) Customer, (string, string) Product, string Cat, int Qty, decimal Revenue, decimal Cost)> g)
        {
            var list = g.ToList();
            var rev = list.Sum(x => x.Revenue);
            var cost = list.Sum(x => x.Cost);
            return new RevenueCostRow(key, label, list.Sum(x => x.Qty), rev, cost, rev - cost, rev == 0 ? 0 : Math.Round((rev - cost) / rev * 100, 2),
                list.Select(x => x.OrderId).Distinct().Count());
        }
        var rows = groupBy switch
        {
            "customer" => items.GroupBy(x => x.Customer).Select(g => Make(g.Key.Item1, g.Key.Item2, g)).OrderByDescending(x => x.Revenue).ToList(),
            "product" => items.GroupBy(x => x.Product).Select(g => Make(g.Key.Item1, g.Key.Item2, g)).OrderByDescending(x => x.Revenue).ToList(),
            "category" => items.GroupBy(x => x.Cat).Select(g => Make(g.Key, g.Key, g)).OrderByDescending(x => x.Revenue).ToList(),
            _ => items.GroupBy(x => x.Month).Select(g => Make(g.Key, $"Tháng {g.Key[5..]}/{g.Key[..4]}", g)).OrderBy(x => x.Key).ToList()
        };
        return new RevenueCostReport(from, to.AddDays(-1), groupBy, rows, Make("", "Tổng cộng", items));
    }

    public async Task<SalesSummary> Handle(GetSalesSummaryQuery r, CancellationToken ct)
    {
        var now = clock.UtcNow;
        var monthStart = new DateTime(now.Year, now.Month, 1);
        var since = monthStart.AddMonths(-11);
        var delivered = await db.SalesOrders.AsNoTracking().Where(o => o.Status == SalesOrderStatus.Delivered)
            .Select(o => new { o.DeliveredAt, o.Subtotal, o.FeeAmount, o.CostAmount, o.TotalAmount, o.PaidAmount, o.DueDate }).ToListAsync(ct);
        var purchases = await db.GoodsReceipts.AsNoTracking().Where(g => g.ReceivedAt >= since).Select(g => new { g.ReceivedAt, g.TotalAmount }).ToListAsync(ct);
        var months = Enumerable.Range(0, 12).Select(i => since.AddMonths(i)).Select(m =>
        {
            var os = delivered.Where(o => o.DeliveredAt >= m && o.DeliveredAt < m.AddMonths(1)).ToList();
            var rev = os.Sum(o => o.Subtotal + o.FeeAmount);
            var cost = os.Sum(o => o.CostAmount);
            return new MonthlyPoint(m.ToString("yyyy-MM"), rev, cost, rev - cost,
                purchases.Where(p => p.ReceivedAt >= m && p.ReceivedAt < m.AddMonths(1)).Sum(p => p.TotalAmount));
        }).ToList();
        var cur = months[^1];
        return new SalesSummary(cur.Revenue, cur.GrossProfit, delivered.Sum(o => o.TotalAmount - o.PaidAmount),
            delivered.Where(o => o.DueDate < now.Date).Sum(o => o.TotalAmount - o.PaidAmount),
            await db.SalesOrders.CountAsync(o => o.Status == SalesOrderStatus.PendingApproval, ct),
            await db.PurchaseOrders.CountAsync(o => o.Status == PurchaseOrderStatus.AwaitingFinalApproval, ct),
            await db.SalesOrders.CountAsync(o => o.Status == SalesOrderStatus.Confirmed, ct), months);
    }
}
