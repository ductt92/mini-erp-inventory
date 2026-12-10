using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MiniErp.Api.Extensions;
using MiniErp.Application.Common.Models;
using MiniErp.Application.Features.Accounting;
using MiniErp.Application.Features.PurchaseOrders;
using MiniErp.Application.Features.Reports;
using MiniErp.Application.Features.Sales;
using MiniErp.Domain.Enums;

namespace MiniErp.Api.Controllers;

[Route("api/purchase-suggestions")]
public class PurchaseSuggestionsController : ApiControllerBase
{
    /// <summary>Đề xuất mua: hàng có tồn + đang về chạm điểm đặt hàng (theo tốc độ xuất 90 ngày).</summary>
    [HttpGet] public Task<IReadOnlyList<PurchaseSuggestionDto>> List(CancellationToken ct) => Sender.Send(new GetPurchaseSuggestionsQuery(), ct);

    /// <summary>Tạo đơn nháp từ các dòng đề xuất: mỗi cặp NCC × kho một đơn.</summary>
    [HttpPost("drafts"), Authorize(Policy = Policies.Purchasing)]
    public Task<IReadOnlyList<PurchaseOrderListItem>> CreateDrafts(CreateDraftsFromSuggestionsCommand cmd, CancellationToken ct) => Sender.Send(cmd, ct);
}

public class CustomersController : ApiControllerBase
{
    [HttpGet] public Task<PagedResult<CustomerDto>> List([FromQuery] GetCustomersQuery q, CancellationToken ct) => Sender.Send(q, ct);
    [HttpGet("{id:int}")] public Task<CustomerDto> Get(int id, CancellationToken ct) => Sender.Send(new GetCustomerByIdQuery(id), ct);

    [HttpPost, Authorize(Policy = Policies.MasterDataWrite)]
    public async Task<ActionResult<CustomerDto>> Create(SaveCustomerModel model, CancellationToken ct)
    {
        var dto = await Sender.Send(new CreateCustomerCommand(model), ct);
        return CreatedAtAction(nameof(Get), new { id = dto.Id }, dto);
    }

    [HttpPut("{id:int}"), Authorize(Policy = Policies.MasterDataWrite)]
    public Task<CustomerDto> Update(int id, SaveCustomerModel model, CancellationToken ct) => Sender.Send(new UpdateCustomerCommand(id, model), ct);

    [HttpDelete("{id:int}"), Authorize(Policy = Policies.MasterDataDelete)]
    public async Task<IActionResult> Delete(int id, CancellationToken ct) { await Sender.Send(new DeleteCustomerCommand(id), ct); return NoContent(); }
}

[Route("api/price-levels")]
public class PriceLevelsController : ApiControllerBase
{
    [HttpGet] public Task<PagedResult<PriceLevelDto>> List([FromQuery] GetPriceLevelsQuery q, CancellationToken ct) => Sender.Send(q, ct);
    [HttpPost, Authorize(Policy = Policies.Finance)] public Task<PriceLevelDto> Create(SavePriceLevelModel m, CancellationToken ct) => Sender.Send(new CreatePriceLevelCommand(m), ct);
    [HttpPut("{id:int}"), Authorize(Policy = Policies.Finance)] public Task<PriceLevelDto> Update(int id, SavePriceLevelModel m, CancellationToken ct) => Sender.Send(new UpdatePriceLevelCommand(id, m), ct);
    [HttpDelete("{id:int}"), Authorize(Policy = Policies.Finance)]
    public async Task<IActionResult> Delete(int id, CancellationToken ct) { await Sender.Send(new DeletePriceLevelCommand(id), ct); return NoContent(); }
}

[Route("api/price-rules")]
public class PriceRulesController : ApiControllerBase
{
    [HttpGet] public Task<PagedResult<PriceRuleDto>> List([FromQuery] GetPriceRulesQuery q, CancellationToken ct) => Sender.Send(q, ct);
    [HttpPost, Authorize(Policy = Policies.Finance)] public Task<PriceRuleDto> Create(SavePriceRuleModel m, CancellationToken ct) => Sender.Send(new CreatePriceRuleCommand(m), ct);
    [HttpPut("{id:int}"), Authorize(Policy = Policies.Finance)] public Task<PriceRuleDto> Update(int id, SavePriceRuleModel m, CancellationToken ct) => Sender.Send(new UpdatePriceRuleCommand(id, m), ct);
    [HttpDelete("{id:int}"), Authorize(Policy = Policies.Finance)]
    public async Task<IActionResult> Delete(int id, CancellationToken ct) { await Sender.Send(new DeletePriceRuleCommand(id), ct); return NoContent(); }
}

[Route("api/customer-fees")]
public class CustomerFeesController : ApiControllerBase
{
    [HttpGet] public Task<PagedResult<CustomerFeeDto>> List([FromQuery] GetCustomerFeesQuery q, CancellationToken ct) => Sender.Send(q, ct);
    [HttpPost, Authorize(Policy = Policies.Finance)] public Task<CustomerFeeDto> Create(SaveCustomerFeeModel m, CancellationToken ct) => Sender.Send(new CreateCustomerFeeCommand(m), ct);
    [HttpPut("{id:int}"), Authorize(Policy = Policies.Finance)] public Task<CustomerFeeDto> Update(int id, SaveCustomerFeeModel m, CancellationToken ct) => Sender.Send(new UpdateCustomerFeeCommand(id, m), ct);
    [HttpDelete("{id:int}"), Authorize(Policy = Policies.Finance)]
    public async Task<IActionResult> Delete(int id, CancellationToken ct) { await Sender.Send(new DeleteCustomerFeeCommand(id), ct); return NoContent(); }
}

[Route("api/pricing")]
public class PricingController : ApiControllerBase
{
    /// <summary>Báo giá thử: trả giá từng dòng kèm các bước tính, phí, thuế, lãi gộp và cảnh báo chính sách.</summary>
    [HttpPost("quote")] public Task<QuoteResult> Quote(QuoteRequest req, CancellationToken ct) => Sender.Send(new QuoteQuery(req), ct);
}

[Route("api/sales-orders")]
public class SalesOrdersController : ApiControllerBase
{
    [HttpGet] public Task<PagedResult<SalesOrderListItem>> List([FromQuery] GetSalesOrdersQuery q, CancellationToken ct) => Sender.Send(q, ct);
    [HttpGet("{id:int}")] public Task<SalesOrderDto> Get(int id, CancellationToken ct) => Sender.Send(new GetSalesOrderByIdQuery(id), ct);

    [HttpPost, Authorize(Policy = Policies.Sales)]
    public async Task<ActionResult<SalesOrderDto>> Create(SaveSalesOrderModel model, CancellationToken ct)
    {
        var dto = await Sender.Send(new CreateSalesOrderCommand(model), ct);
        return CreatedAtAction(nameof(Get), new { id = dto.Id }, dto);
    }

    [HttpPut("{id:int}"), Authorize(Policy = Policies.Sales)]
    public Task<SalesOrderDto> Update(int id, SaveSalesOrderModel model, CancellationToken ct) => Sender.Send(new UpdateSalesOrderCommand(id, model), ct);

    [HttpDelete("{id:int}"), Authorize(Policy = Policies.Sales)]
    public async Task<IActionResult> Delete(int id, CancellationToken ct) { await Sender.Send(new DeleteSalesOrderCommand(id), ct); return NoContent(); }

    public record ReasonRequest(string Reason);
    [HttpPost("{id:int}/confirm"), Authorize(Policy = Policies.Sales)]
    public Task<SalesOrderDto> Confirm(int id, CancellationToken ct) => Sender.Send(new ChangeSalesOrderStatusCommand(id, SalesOrderAction.Confirm), ct);
    [HttpPost("{id:int}/approve"), Authorize(Policy = Policies.Approver)]
    public Task<SalesOrderDto> Approve(int id, CancellationToken ct) => Sender.Send(new ChangeSalesOrderStatusCommand(id, SalesOrderAction.Approve), ct);
    [HttpPost("{id:int}/reject"), Authorize(Policy = Policies.Approver)]
    public Task<SalesOrderDto> Reject(int id, ReasonRequest b, CancellationToken ct) => Sender.Send(new ChangeSalesOrderStatusCommand(id, SalesOrderAction.Reject, b.Reason), ct);
    [HttpPost("{id:int}/deliver"), Authorize(Policy = Policies.StockOperator)]
    public Task<SalesOrderDto> Deliver(int id, CancellationToken ct) => Sender.Send(new ChangeSalesOrderStatusCommand(id, SalesOrderAction.Deliver), ct);
    [HttpPost("{id:int}/cancel"), Authorize(Policy = Policies.Sales)]
    public Task<SalesOrderDto> Cancel(int id, CancellationToken ct) => Sender.Send(new ChangeSalesOrderStatusCommand(id, SalesOrderAction.Cancel), ct);
}

[Route("api/customer-receipts")]
public class CustomerReceiptsController : ApiControllerBase
{
    [HttpGet] public Task<PagedResult<CustomerReceiptDto>> List([FromQuery] GetCustomerReceiptsQuery q, CancellationToken ct) => Sender.Send(q, ct);
    [HttpGet("{id:int}")] public Task<CustomerReceiptDto> Get(int id, CancellationToken ct) => Sender.Send(new GetCustomerReceiptByIdQuery(id), ct);
    [HttpGet("open-invoices")] public Task<IReadOnlyList<OpenInvoiceDto>> OpenInvoices(int customerId, CancellationToken ct) => Sender.Send(new GetOpenInvoicesQuery(customerId), ct);

    [HttpPost, Authorize(Policy = Policies.Finance)]
    public Task<CustomerReceiptDto> Create(SaveCustomerReceiptModel model, CancellationToken ct) => Sender.Send(new CreateCustomerReceiptCommand(model), ct);

    [HttpDelete("{id:int}"), Authorize(Policy = Policies.Finance)]
    public async Task<IActionResult> Delete(int id, CancellationToken ct) { await Sender.Send(new DeleteCustomerReceiptCommand(id), ct); return NoContent(); }
}

[Route("api/accounting"), Authorize(Policy = Policies.Finance)]
public class AccountingController : ApiControllerBase
{
    [HttpGet("accounts")] public Task<IReadOnlyList<AccountDto>> Accounts(CancellationToken ct) => Sender.Send(new GetAccountsQuery(), ct);
    [HttpGet("journal")] public Task<PagedResult<JournalEntryDto>> Journal([FromQuery] GetJournalQuery q, CancellationToken ct) => Sender.Send(q, ct);
    [HttpPost("journal")] public Task<JournalEntryDto> CreateManual(CreateManualEntryCommand cmd, CancellationToken ct) => Sender.Send(cmd, ct);
    [HttpDelete("journal/{id:int}")]
    public async Task<IActionResult> DeleteManual(int id, CancellationToken ct) { await Sender.Send(new DeleteManualEntryCommand(id), ct); return NoContent(); }

    [HttpGet("ledger")]
    public Task<LedgerDto> Ledger(string account, DateTime? from, DateTime? to, string? partner, CancellationToken ct) =>
        Sender.Send(new GetLedgerQuery(account, from, to, partner), ct);
    [HttpGet("trial-balance")] public Task<TrialBalanceDto> TrialBalance(DateTime? from, DateTime? to, CancellationToken ct) => Sender.Send(new GetTrialBalanceQuery(from, to), ct);
    [HttpGet("income-statement")] public Task<IncomeStatementDto> IncomeStatement(DateTime? from, DateTime? to, CancellationToken ct) => Sender.Send(new GetIncomeStatementQuery(from, to), ct);

    [HttpGet("periods")] public Task<IReadOnlyList<PeriodDto>> Periods(CancellationToken ct) => Sender.Send(new GetPeriodsQuery(), ct);
    public record PeriodRequest(int Year, int Month);
    [HttpPost("periods/close"), Authorize(Policy = Policies.AdminOnly)]
    public Task<IReadOnlyList<PeriodDto>> Close(PeriodRequest b, CancellationToken ct) => Sender.Send(new ClosePeriodCommand(b.Year, b.Month), ct);
    [HttpPost("periods/reopen"), Authorize(Policy = Policies.AdminOnly)]
    public Task<IReadOnlyList<PeriodDto>> Reopen(PeriodRequest b, CancellationToken ct) => Sender.Send(new ReopenPeriodCommand(b.Year, b.Month), ct);
}

[Route("api/analytics")]
public class AnalyticsController : ApiControllerBase
{
    [HttpGet("aging"), Authorize(Policy = Policies.Finance)]
    public Task<AgingReport> Aging(string kind = "payable", CancellationToken ct = default) => Sender.Send(new GetAgingQuery(kind), ct);
    [HttpGet("customer-debt"), Authorize(Policy = Policies.Finance)]
    public Task<IReadOnlyList<CustomerDebtRow>> CustomerDebt(CancellationToken ct) => Sender.Send(new GetCustomerDebtQuery(), ct);
    [HttpGet("revenue-cost"), Authorize(Policy = Policies.Finance)]
    public Task<RevenueCostReport> RevenueCost(DateTime? from, DateTime? to, string? groupBy, CancellationToken ct) => Sender.Send(new GetRevenueCostQuery(from, to, groupBy), ct);
    [HttpGet("sales-summary")]
    public Task<SalesSummary> SalesSummary(CancellationToken ct) => Sender.Send(new GetSalesSummaryQuery(), ct);
}
