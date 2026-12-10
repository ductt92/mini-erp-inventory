using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using MiniErp.Application.Common.Exceptions;
using MiniErp.Application.Features.Accounting;
using MiniErp.Application.Features.Inventory;
using MiniErp.Application.Features.Payments;
using MiniErp.Application.Features.PurchaseOrders;
using MiniErp.Application.Features.Sales;
using MiniErp.Domain.Common;
using MiniErp.Domain.Entities;
using MiniErp.Domain.Enums;
using MiniErp.Domain.Services;

namespace MiniErp.UnitTests;

public class TwoLevelApprovalTests
{
    private static PurchaseOrder Big() // 60 triệu > ngưỡng 50 triệu
    {
        var po = new PurchaseOrder { Code = "PO-BIG" };
        po.SetLines([PurchaseOrderLine.Create(1, 3, 20_000_000m)]);
        po.Submit("staff", DateTime.UtcNow);
        return po;
    }

    [Fact]
    public void Order_over_threshold_needs_admin_as_second_approver()
    {
        var po = Big();
        po.Approve("manager", DateTime.UtcNow);
        po.Status.Should().Be(PurchaseOrderStatus.AwaitingFinalApproval);
        po.FirstApprovedBy.Should().Be("manager");

        var byManagerAgain = () => po.Approve("hung.pham", DateTime.UtcNow);
        byManagerAgain.Should().Throw<DomainException>();

        po.Approve("admin", DateTime.UtcNow, isAdmin: true);
        po.Status.Should().Be(PurchaseOrderStatus.Approved);
        po.ApprovedBy.Should().Be("admin");
    }

    [Fact]
    public void Same_person_cannot_approve_both_levels()
    {
        var po = Big();
        po.Approve("admin", DateTime.UtcNow, isAdmin: true);
        var again = () => po.Approve("admin", DateTime.UtcNow, isAdmin: true);
        again.Should().Throw<DomainException>();
    }

    [Fact]
    public void Small_order_is_approved_in_one_step()
    {
        var po = new PurchaseOrder { Code = "PO-S" };
        po.SetLines([PurchaseOrderLine.Create(1, 1, 1_000_000m)]);
        po.Submit("staff", DateTime.UtcNow);
        po.Approve("manager", DateTime.UtcNow);
        po.Status.Should().Be(PurchaseOrderStatus.Approved);
    }
}

public class PartialReceiptTests
{
    private static PurchaseOrder Approved()
    {
        var po = new PurchaseOrder { Id = 7, Code = "PO-P", SupplierId = 1, WarehouseId = 1 };
        po.SetLines([PurchaseOrderLine.Create(1, 10, 100m), PurchaseOrderLine.Create(2, 4, 50m)]);
        po.Submit("staff", DateTime.UtcNow);
        po.Approve("manager", DateTime.UtcNow);
        return po;
    }

    [Fact]
    public void Receiving_in_two_lots_tracks_remaining_and_due_date_per_lot()
    {
        var po = Approved();
        var day1 = new DateTime(2026, 3, 1);
        var g1 = po.Receive(new Dictionary<int, int> { [1] = 6 }, "warehouse", day1, 30, null);
        po.Status.Should().Be(PurchaseOrderStatus.PartiallyReceived);
        g1.TotalAmount.Should().Be(600m);
        g1.DueDate.Should().Be(day1.AddDays(30));
        po.Lines.Single(l => l.ProductId == 1).RemainingQuantity.Should().Be(4);

        var over = () => po.Receive(new Dictionary<int, int> { [1] = 5 }, "warehouse", day1, 30, null);
        over.Should().Throw<DomainException>();

        var g2 = po.Receive(new Dictionary<int, int> { [1] = 4, [2] = 4 }, "warehouse", day1.AddDays(5), 30, null);
        g2.TotalAmount.Should().Be(600m);
        po.Status.Should().Be(PurchaseOrderStatus.Received);
        po.ReceivedAmount.Should().Be(po.TotalAmount);
    }

    [Fact]
    public void Close_short_only_after_partial_receipt()
    {
        var po = Approved();
        var early = () => po.CloseShort("warehouse", "NCC hết hàng", DateTime.UtcNow);
        early.Should().Throw<DomainException>();
        po.Receive(new Dictionary<int, int> { [1] = 10 }, "warehouse", DateTime.UtcNow, 0, null);
        po.CloseShort("warehouse", "NCC hết hàng", DateTime.UtcNow);
        po.ShortCloseReason.Should().Be("NCC hết hàng");
        po.Status.Should().NotBe(PurchaseOrderStatus.PartiallyReceived);
    }
}

public class CalculatorTests
{
    [Fact]
    public void Moving_average_weights_by_quantity()
    {
        CostCalculator.MovingAverage(10, 100m, 30, 120m).Should().Be(115m);
        CostCalculator.MovingAverage(0, 100m, 5, 80m).Should().Be(80m);
        // tồn âm/không còn hàng không kéo giá vốn về số lạ
        CostCalculator.MovingAverage(-3, 100m, 5, 80m).Should().Be(80m);
    }

    [Fact]
    public void Fifo_allocates_oldest_due_first_and_stops_at_amount()
    {
        var d = new DateTime(2026, 1, 1);
        var r = Allocator.Fifo([(1, 500m, d.AddDays(10)), (2, 300m, d), (3, 1000m, d.AddDays(20))], 1000m);
        r.Should().BeEquivalentTo(new[] { new Allocation(2, 300m), new Allocation(1, 500m), new Allocation(3, 200m) }, o => o.WithStrictOrdering());
    }

    [Fact]
    public void Manual_allocation_must_sum_to_amount_and_not_exceed_open()
    {
        var docs = new[] { (1, 500m), (2, 300m) };
        var tooMuch = () => Allocator.Manual(docs, [new Allocation(2, 400m)], 400m);
        tooMuch.Should().Throw<DomainException>();
        var mismatch = () => Allocator.Manual(docs, [new Allocation(1, 100m)], 200m);
        mismatch.Should().Throw<DomainException>();
        Allocator.Manual(docs, [new Allocation(1, 150m), new Allocation(2, 50m)], 200m).Sum(a => a.Amount).Should().Be(200m);
    }

    private static readonly Product Laptop = new() { Id = 1, Sku = "LAP", CategoryId = 9, SalePrice = 20_000_000m, CostPrice = 17_000_000m, VatRate = 10 };
    private static readonly DateTime Day = new(2026, 6, 1);

    [Fact]
    public void Price_level_then_customer_price_then_cheaper_contract()
    {
        var customer = new Customer { Id = 5, Code = "KH5" };
        var p3 = new PriceLevel { Code = "P3", DiscountPercent = 8 };
        PriceCalculator.PriceLine(Laptop, 1, Day, customer, p3, []).UnitPrice.Should().Be(18_400_000m);

        var rules = new List<PriceRule>
        {
            new() { Kind = PriceRuleKind.CustomerPrice, CustomerId = 5, ProductId = 1, FixedPrice = 18_000_000m, ValidFrom = Day.AddDays(-10) },
            // khuyến mại đắt hơn giá đang có → không áp
            new() { Kind = PriceRuleKind.Promotion, CategoryId = 9, DiscountPercent = 5, ValidFrom = Day.AddDays(-1), ValidTo = Day.AddDays(1) }
        };
        var r = PriceCalculator.PriceLine(Laptop, 1, Day, customer, p3, rules);
        r.UnitPrice.Should().Be(18_000_000m);

        rules.Add(new() { Kind = PriceRuleKind.Contract, Name = "HĐ01", CustomerId = 5, CategoryId = 9, DiscountPercent = 15, MinQuantity = 5, ValidFrom = Day.AddDays(-1) });
        PriceCalculator.PriceLine(Laptop, 4, Day, customer, p3, rules).UnitPrice.Should().Be(18_000_000m, "chưa đủ số lượng tối thiểu của hợp đồng");
        PriceCalculator.PriceLine(Laptop, 5, Day, customer, p3, rules).UnitPrice.Should().Be(17_000_000m);
    }

    [Fact]
    public void Expired_rule_is_ignored()
    {
        var rules = new[] { new PriceRule { Kind = PriceRuleKind.Promotion, ProductId = 1, DiscountPercent = 30, ValidFrom = Day.AddDays(-30), ValidTo = Day.AddDays(-1) } };
        PriceCalculator.PriceLine(Laptop, 1, Day, null, null, rules).UnitPrice.Should().Be(20_000_000m);
    }

    [Fact]
    public void Customer_fee_overrides_general_fee_and_waiver_applies()
    {
        var c = new Customer { Id = 3 };
        var fees = new[]
        {
            new CustomerFee { Name = "Phí giao hàng", Kind = CustomerFeeKind.PerOrder, Value = 150_000m, WaiveFromSubtotal = 5_000_000m },
            new CustomerFee { Name = "Phí giao hàng", CustomerId = 3, Kind = CustomerFeeKind.PerOrder, Value = 250_000m },
            new CustomerFee { Name = "Phí xử lý", CustomerId = 3, Kind = CustomerFeeKind.PercentOfSubtotal, Value = 2m, WaiveFromSubtotal = 2_000_000m }
        };
        var small = PriceCalculator.Fees(1_000_000m, Day, c, fees);
        small.Should().BeEquivalentTo(new[] { new { Name = "Phí giao hàng", Amount = 250_000m }, new { Name = "Phí xử lý", Amount = 20_000m } }, o => o.ExcludingMissingMembers());
        PriceCalculator.Fees(1_000_000m, Day, null, fees).Single().Amount.Should().Be(150_000m);
        PriceCalculator.Fees(6_000_000m, Day, null, fees).Single().Should().Match<FeeLine>(f => f.Amount == 0 && f.Note.StartsWith("Miễn"));
    }

    [Fact]
    public void Journal_entry_must_balance()
    {
        var unbalanced = () => JournalEntry.Create(Day, JournalSource.Manual, null, "x", [JournalLine.Dr("642", 100m), JournalLine.Cr("111", 90m)]);
        unbalanced.Should().Throw<DomainException>();
        var bothSides = () => JournalEntry.Create(Day, JournalSource.Manual, null, "x", [new JournalLine { AccountCode = "642", Debit = 5, Credit = 5 }, JournalLine.Cr("111", 5m)]);
        bothSides.Should().Throw<DomainException>();
        JournalEntry.Create(Day, JournalSource.Manual, null, "x", [JournalLine.Dr("642", 100m), JournalLine.Cr("111", 100m)]).TotalAmount.Should().Be(100m);
    }
}

/// <summary>Luồng bán hàng → giao → thu tiền và mua → nhập → chi tiền trên DB thật (SQLite), kiểm tra sổ cái khớp sổ chi tiết.</summary>
public class SalesAndLedgerFlowTests
{
    private sealed class Ctx(TestDb t)
    {
        public readonly FixedClock Clock = new();
        public FakeUser User(string name, params UserRole[] roles) => new(name, roles);
        public InventoryPoster Poster(FakeUser u) => new(t.Db, u, Clock);
        public SalesOrderHandlers Sales(FakeUser u) => new(t.Db, u, Clock, new PricingService(t.Db, Clock), Poster(u), new LedgerPoster(t.Db), new NoCache());
        public InventoryHandlers Inventory(FakeUser u) => new(t.Db, Poster(u), new LedgerPoster(t.Db), Clock, new NoCache());
        public CustomerReceiptHandlers Receipts() => new(t.Db, Clock, new LedgerPoster(t.Db), new NoCache());
        public AccountingHandlers Accounting(FakeUser u) => new(t.Db, u, Clock, new LedgerPoster(t.Db));
    }

    private static async Task<(TestDb T, Ctx C, Warehouse W, Product P, Customer Cus)> SetupAsync(decimal creditLimit = 0)
    {
        var t = new TestDb();
        var (w, _, p, _) = await t.SeedBasicAsync();
        p.SalePrice = 150m;
        var level = new PriceLevel { Code = "P1", Name = "P1", DiscountPercent = 10 };
        t.Db.PriceLevels.Add(level);
        await t.Db.SaveChangesAsync();
        var cus = new Customer { Code = "KH1", Name = "Khách 1", PriceLevelId = level.Id, PaymentTermDays = 15, CreditLimit = creditLimit };
        t.Db.Customers.Add(cus);
        await t.Db.SaveChangesAsync();
        var c = new Ctx(t);
        await c.Inventory(c.User("warehouse", UserRole.Warehouse)).Handle(new AdjustStockCommand(w.Id, p.Id, 20, "Tồn đầu"), default);
        return (t, c, w, p, cus);
    }

    [Fact]
    public async Task Deliver_posts_revenue_vat_and_cogs_and_receipt_clears_receivable()
    {
        var (t, c, w, p, cus) = await SetupAsync();
        using var _ = t;
        var seller = c.User("quan", UserRole.Staff);
        var so = await c.Sales(seller).Handle(new CreateSalesOrderCommand(new SaveSalesOrderModel(cus.Id, w.Id, c.Clock.UtcNow, null,
            [new QuoteLineInput(p.Id, 4, null)])), default);
        so.Lines.Single().UnitPrice.Should().Be(100m, "giá niêm yết 150 − 10% mức P1 = 135, làm tròn tới 100 đồng");

        await c.Sales(seller).Handle(new ChangeSalesOrderStatusCommand(so.Id, SalesOrderAction.Confirm), default);
        var delivered = await c.Sales(c.User("warehouse", UserRole.Warehouse)).Handle(new ChangeSalesOrderStatusCommand(so.Id, SalesOrderAction.Deliver), default);
        delivered.Status.Should().Be(SalesOrderStatus.Delivered);
        delivered.CostAmount.Should().Be(400m); // 4 × giá vốn 100
        (await t.Db.StockItems.SingleAsync(s => s.WarehouseId == w.Id)).Quantity.Should().Be(16);

        var tb = await c.Accounting(c.User("admin", UserRole.Admin)).Handle(new GetTrialBalanceQuery(null, null), default);
        tb.Total.PeriodDebit.Should().Be(tb.Total.PeriodCredit);
        tb.Reconciliations.Should().OnlyContain(r => Math.Abs(r.Difference) < 1);
        tb.Rows.Single(r => r.Code == "131").ClosingDebit.Should().Be(delivered.TotalAmount);
        tb.Rows.Single(r => r.Code == "632").ClosingDebit.Should().Be(400m);

        var rc = await c.Receipts().Handle(new CreateCustomerReceiptCommand(new SaveCustomerReceiptModel(cus.Id, delivered.TotalAmount, c.Clock.UtcNow, "Tiền mặt", null)), default);
        rc.Allocations.Single().SalesOrderId.Should().Be(so.Id);
        tb = await c.Accounting(c.User("admin", UserRole.Admin)).Handle(new GetTrialBalanceQuery(null, null), default);
        tb.Rows.Single(r => r.Code == "131").ClosingDebit.Should().Be(0);
        tb.Rows.Single(r => r.Code == "111").ClosingDebit.Should().Be(delivered.TotalAmount);
    }

    [Fact]
    public async Task Order_over_credit_limit_waits_for_approval_by_someone_else()
    {
        var (t, c, w, p, cus) = await SetupAsync(creditLimit: 100m);
        using var _ = t;
        var seller = c.User("quan", UserRole.Staff);
        var so = await c.Sales(seller).Handle(new CreateSalesOrderCommand(new SaveSalesOrderModel(cus.Id, w.Id, c.Clock.UtcNow, null,
            [new QuoteLineInput(p.Id, 2, null)])), default);
        var confirmed = await c.Sales(seller).Handle(new ChangeSalesOrderStatusCommand(so.Id, SalesOrderAction.Confirm), default);
        confirmed.Status.Should().Be(SalesOrderStatus.PendingApproval);
        confirmed.ApprovalReason.Should().Contain("hạn mức");

        var deliverEarly = () => c.Sales(c.User("warehouse", UserRole.Warehouse)).Handle(new ChangeSalesOrderStatusCommand(so.Id, SalesOrderAction.Deliver), default);
        await deliverEarly.Should().ThrowAsync<DomainException>();
        var selfApprove = () => c.Sales(c.User("quan", UserRole.Manager)).Handle(new ChangeSalesOrderStatusCommand(so.Id, SalesOrderAction.Approve), default);
        await selfApprove.Should().ThrowAsync<Exception>();
        (await c.Sales(c.User("manager", UserRole.Manager)).Handle(new ChangeSalesOrderStatusCommand(so.Id, SalesOrderAction.Approve), default))
            .Status.Should().Be(SalesOrderStatus.Confirmed);
    }

    [Fact]
    public async Task Closed_period_blocks_postings_and_manual_entry_cannot_touch_subledger_accounts()
    {
        var (t, c, _, _, _) = await SetupAsync();
        using var _ = t;
        var admin = c.User("admin", UserRole.Admin);
        var acc = c.Accounting(admin);
        // FixedClock = 01/06/2026 → tháng 5 đã kết thúc, khoá được
        await acc.Handle(new ClosePeriodCommand(2026, 5), default);
        var inClosed = () => acc.Handle(new CreateManualEntryCommand(new DateTime(2026, 5, 20), "x",
            [new ManualLineInput("642", 10m, 0, null), new ManualLineInput("111", 0, 10m, null)]), default);
        await inClosed.Should().ThrowAsync<DomainException>();
        var currentMonth = () => acc.Handle(new ClosePeriodCommand(2026, 6), default);
        await currentMonth.Should().ThrowAsync<DomainException>();

        var subledger = () => acc.Handle(new CreateManualEntryCommand(c.Clock.UtcNow, "x",
            [new ManualLineInput("131", 10m, 0, null), new ManualLineInput("111", 0, 10m, null)]), default);
        await subledger.Should().ThrowAsync<DomainException>();

        var ok = await acc.Handle(new CreateManualEntryCommand(c.Clock.UtcNow, "Chi tiếp khách",
            [new ManualLineInput("642", 10m, 0, null), new ManualLineInput("111", 0, 10m, null)]), default);
        ok.Code.Should().StartWith("BT2606-");

        await acc.Handle(new ReopenPeriodCommand(2026, 5), default);
        (await acc.Handle(new GetPeriodsQuery(), default)).Should().NotContain(x => x.Year == 2026 && x.Month == 5 && x.IsClosed);
    }
}
