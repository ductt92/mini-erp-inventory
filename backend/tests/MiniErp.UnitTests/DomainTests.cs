using FluentAssertions;
using MiniErp.Domain.Common;
using MiniErp.Domain.Entities;
using MiniErp.Domain.Enums;

namespace MiniErp.UnitTests;

public class PurchaseOrderWorkflowTests
{
    private static readonly DateTime Now = new(2026, 1, 1);

    private static PurchaseOrder NewOrder()
    {
        var po = new PurchaseOrder { Code = "PO-TEST" };
        po.SetLines([PurchaseOrderLine.Create(1, 10, 1000m), PurchaseOrderLine.Create(2, 2, 500m)]);
        return po;
    }

    [Fact]
    public void SetLines_calculates_total()
    {
        NewOrder().TotalAmount.Should().Be(11_000m);
    }

    [Fact]
    public void Happy_path_draft_to_received()
    {
        var po = NewOrder();
        po.Submit("staff", Now);
        po.Approve("manager", Now);
        po.MarkReceived("warehouse", Now);
        po.Status.Should().Be(PurchaseOrderStatus.Received);
        po.ApprovedBy.Should().Be("manager");
        po.ReceivedBy.Should().Be("warehouse");
    }

    [Fact]
    public void Cannot_submit_empty_order()
    {
        var po = new PurchaseOrder { Code = "PO-EMPTY" };
        po.Invoking(p => p.Submit("staff", Now)).Should().Throw<DomainException>();
    }

    [Fact]
    public void Submitter_cannot_approve_own_order()
    {
        var po = NewOrder();
        po.Submit("manager", Now);
        po.Invoking(p => p.Approve("manager", Now)).Should().Throw<DomainException>().WithMessage("*tự duyệt*");
    }

    [Fact]
    public void Cannot_receive_before_approval()
    {
        var po = NewOrder();
        po.Submit("staff", Now);
        po.Invoking(p => p.MarkReceived("warehouse", Now)).Should().Throw<DomainException>();
    }

    [Fact]
    public void Reject_requires_reason_and_can_reopen()
    {
        var po = NewOrder();
        po.Submit("staff", Now);
        po.Invoking(p => p.Reject("manager", " ", Now)).Should().Throw<DomainException>();
        po.Reject("manager", "Giá cao", Now);
        po.Status.Should().Be(PurchaseOrderStatus.Rejected);
        po.Reopen();
        po.Status.Should().Be(PurchaseOrderStatus.Draft);
        po.IsEditable.Should().BeTrue();
    }

    [Fact]
    public void Cannot_edit_lines_after_submit()
    {
        var po = NewOrder();
        po.Submit("staff", Now);
        po.Invoking(p => p.SetLines([PurchaseOrderLine.Create(1, 1, 1m)])).Should().Throw<DomainException>();
    }

    [Fact]
    public void Duplicate_product_lines_are_rejected()
    {
        var po = new PurchaseOrder { Code = "PO-DUP" };
        po.Invoking(p => p.SetLines([PurchaseOrderLine.Create(1, 1, 1m), PurchaseOrderLine.Create(1, 2, 1m)]))
            .Should().Throw<DomainException>();
    }

    [Fact]
    public void Received_order_cannot_be_cancelled()
    {
        var po = NewOrder();
        po.Submit("staff", Now); po.Approve("manager", Now); po.MarkReceived("warehouse", Now);
        po.Invoking(p => p.Cancel()).Should().Throw<DomainException>();
    }
}

public class StockItemTests
{
    [Fact]
    public void Increase_and_decrease_update_quantity()
    {
        var item = StockItem.Create(1, 1);
        item.Increase(10);
        item.Decrease(4);
        item.Quantity.Should().Be(6);
    }

    [Fact]
    public void Cannot_decrease_below_zero()
    {
        var item = StockItem.Create(1, 1);
        item.Increase(3);
        item.Invoking(i => i.Decrease(5)).Should().Throw<DomainException>().WithMessage("*Không đủ tồn kho*");
        item.Quantity.Should().Be(3);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Quantity_must_be_positive(int qty)
    {
        var item = StockItem.Create(1, 1);
        item.Invoking(i => i.Increase(qty)).Should().Throw<DomainException>();
    }
}
