using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using MiniErp.Application.Common.Exceptions;
using MiniErp.Application.Features.Accounting;
using MiniErp.Application.Features.Inventory;
using MiniErp.Application.Features.Products;
using MiniErp.Application.Features.PurchaseOrders;
using MiniErp.Domain.Common;
using MiniErp.Domain.Enums;

namespace MiniErp.UnitTests;

public class InventoryHandlerTests
{
    [Fact]
    public async Task Issue_more_than_stock_throws_and_rolls_back()
    {
        using var t = new TestDb();
        var (w1, _, p, _) = await t.SeedBasicAsync();
        var user = new FakeUser("warehouse", UserRole.Warehouse);
        var handlers = new InventoryHandlers(t.Db, new InventoryPoster(t.Db, user, new FixedClock()), new LedgerPoster(t.Db), new FixedClock(), new NoCache());

        await handlers.Handle(new AdjustStockCommand(w1.Id, p.Id, 5, "Tồn đầu"), default);
        var act = () => handlers.Handle(new IssueStockCommand(w1.Id, p.Id, 6, null, null), default);

        await act.Should().ThrowAsync<DomainException>();
        (await t.Db.StockItems.SingleAsync()).Quantity.Should().Be(5);
        (await t.Db.StockTransactions.CountAsync()).Should().Be(1);
    }

    [Fact]
    public async Task Transfer_moves_quantity_between_warehouses_atomically()
    {
        using var t = new TestDb();
        var (w1, w2, p, _) = await t.SeedBasicAsync();
        var user = new FakeUser("warehouse", UserRole.Warehouse);
        var handlers = new InventoryHandlers(t.Db, new InventoryPoster(t.Db, user, new FixedClock()), new LedgerPoster(t.Db), new FixedClock(), new NoCache());
        await handlers.Handle(new AdjustStockCommand(w1.Id, p.Id, 10, "Tồn đầu"), default);

        var txs = await handlers.Handle(new TransferStockCommand(w1.Id, w2.Id, p.Id, 4, null), default);

        txs.Should().HaveCount(2);
        txs.Select(x => x.Quantity).Should().BeEquivalentTo([-4, 4]);
        var stock = await t.Db.StockItems.AsNoTracking().ToDictionaryAsync(s => s.WarehouseId, s => s.Quantity);
        stock[w1.Id].Should().Be(6);
        stock[w2.Id].Should().Be(4);
    }
}

public class PurchaseOrderHandlerTests
{
    [Fact]
    public async Task Receive_adds_stock_and_writes_stock_ledger()
    {
        using var t = new TestDb();
        var (w1, _, p, s) = await t.SeedBasicAsync();
        var clock = new FixedClock();

        PurchaseOrderHandlers As(string name, params UserRole[] roles)
        {
            var u = new FakeUser(name, roles);
            return new PurchaseOrderHandlers(t.Db, u, clock, new InventoryPoster(t.Db, u, clock), new LedgerPoster(t.Db), new NoCache());
        }

        var po = await As("staff", UserRole.Staff).Handle(new CreatePurchaseOrderCommand(new SavePurchaseOrderModel(
            s.Id, w1.Id, clock.UtcNow, null, null, [new PurchaseOrderLineInput(p.Id, 12, 95m)])), default);
        po.TotalAmount.Should().Be(1140m);

        await As("staff", UserRole.Staff).Handle(new ChangePurchaseOrderStatusCommand(po.Id, PurchaseOrderAction.Submit), default);

        var staffApprove = () => As("staff", UserRole.Staff).Handle(new ChangePurchaseOrderStatusCommand(po.Id, PurchaseOrderAction.Approve), default);
        await staffApprove.Should().ThrowAsync<ForbiddenAccessException>();

        await As("manager", UserRole.Manager).Handle(new ChangePurchaseOrderStatusCommand(po.Id, PurchaseOrderAction.Approve), default);
        var received = await As("warehouse", UserRole.Warehouse).Handle(new ChangePurchaseOrderStatusCommand(po.Id, PurchaseOrderAction.Receive), default);

        received.Status.Should().Be(PurchaseOrderStatus.Received);
        (await t.Db.StockItems.SingleAsync()).Quantity.Should().Be(12);
        var tx = await t.Db.StockTransactions.SingleAsync();
        tx.Type.Should().Be(StockTransactionType.PurchaseReceipt);
        var receipt = await t.Db.GoodsReceipts.SingleAsync();
        receipt.Code.Should().Be("PN2606-0001");
        receipt.TotalAmount.Should().Be(1140m);
        receipt.DueDate.Should().Be(clock.UtcNow.Date.AddDays(30));
        tx.ReferenceCode.Should().Be(receipt.Code);
        tx.UnitCost.Should().Be(95m);
        // giá vốn bình quân: kho trống nên lấy đúng giá nhập
        (await t.Db.Products.AsNoTracking().SingleAsync()).CostPrice.Should().Be(95m);
        var entry = await t.Db.JournalEntries.Include(e => e.Lines).SingleAsync();
        entry.Lines.Should().ContainSingle(l => l.AccountCode == "156" && l.Debit == 1140m);
        entry.Lines.Should().ContainSingle(l => l.AccountCode == "331" && l.Credit == 1140m && l.PartnerCode == "S1");
    }

    [Fact]
    public async Task Order_codes_are_sequential_per_month()
    {
        using var t = new TestDb();
        var (w1, _, p, s) = await t.SeedBasicAsync();
        var clock = new FixedClock();
        var u = new FakeUser("staff", UserRole.Staff);
        var h = new PurchaseOrderHandlers(t.Db, u, clock, new InventoryPoster(t.Db, u, clock), new LedgerPoster(t.Db), new NoCache());
        var model = new SavePurchaseOrderModel(s.Id, w1.Id, clock.UtcNow, null, null, [new PurchaseOrderLineInput(p.Id, 1, 1m)]);

        var a = await h.Handle(new CreatePurchaseOrderCommand(model), default);
        var b = await h.Handle(new CreatePurchaseOrderCommand(model), default);

        a.Code.Should().Be("PO2606-0001");
        b.Code.Should().Be("PO2606-0002");
    }
}

public class ProductHandlerTests
{
    [Fact]
    public async Task Duplicate_sku_is_conflict()
    {
        using var t = new TestDb();
        var (_, _, p, _) = await t.SeedBasicAsync();
        var h = new ProductHandlers(t.Db, new NoCache());
        var act = () => h.Handle(new CreateProductCommand(new SaveProductModel(" p1 ", "Khác", p.CategoryId, "cái", 1, 2, 0, true)), default);
        await act.Should().ThrowAsync<ConflictException>();
    }

    [Fact]
    public async Task Validator_rejects_negative_price_and_bad_sku()
    {
        var v = new CreateProductValidator();
        var r = await v.ValidateAsync(new CreateProductCommand(new SaveProductModel("bad sku!", "", 0, "", -1, 0, -1, true)));
        r.Errors.Select(e => e.PropertyName).Should().Contain(["Model.Sku", "Model.Name", "Model.CategoryId", "Model.CostPrice", "Model.ReorderLevel"]);
    }
}
