using Hangfire;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MiniErp.Api.Extensions;
using MiniErp.Application.Common.Models;
using MiniErp.Application.Features.AuditLogs;
using MiniErp.Application.Features.Auth;
using MiniErp.Application.Features.Categories;
using MiniErp.Application.Features.Inventory;
using MiniErp.Application.Features.Payments;
using MiniErp.Application.Features.Products;
using MiniErp.Application.Features.PurchaseOrders;
using MiniErp.Application.Features.Reports;
using MiniErp.Application.Features.Suppliers;
using MiniErp.Application.Features.Users;
using MiniErp.Application.Features.Warehouses;

namespace MiniErp.Api.Controllers;

[ApiController, Authorize, Route("api/[controller]")]
public abstract class ApiControllerBase : ControllerBase
{
    private ISender? _sender;
    protected ISender Sender => _sender ??= HttpContext.RequestServices.GetRequiredService<ISender>();
}

[Route("api/auth")]
public class AuthController : ApiControllerBase
{
    /// <summary>Đăng nhập, trả JWT access token.</summary>
    [HttpPost("login"), AllowAnonymous]
    public Task<LoginResult> Login(LoginCommand cmd, CancellationToken ct) => Sender.Send(cmd, ct);

    [HttpGet("me")]
    public Task<CurrentUserDto> Me(CancellationToken ct) => Sender.Send(new GetCurrentUserQuery(), ct);
}

public class CategoriesController : ApiControllerBase
{
    [HttpGet] public Task<PagedResult<CategoryDto>> List([FromQuery] GetCategoriesQuery q, CancellationToken ct) => Sender.Send(q, ct);
    [HttpGet("{id:int}")] public Task<CategoryDto> Get(int id, CancellationToken ct) => Sender.Send(new GetCategoryByIdQuery(id), ct);

    [HttpPost, Authorize(Policy = Policies.MasterDataWrite)]
    public async Task<ActionResult<CategoryDto>> Create(CreateCategoryCommand cmd, CancellationToken ct)
    {
        var dto = await Sender.Send(cmd, ct);
        return CreatedAtAction(nameof(Get), new { id = dto.Id }, dto);
    }

    [HttpPut("{id:int}"), Authorize(Policy = Policies.MasterDataWrite)]
    public Task<CategoryDto> Update(int id, CreateCategoryCommand body, CancellationToken ct) =>
        Sender.Send(new UpdateCategoryCommand(id, body.Code, body.Name, body.Description), ct);

    [HttpDelete("{id:int}"), Authorize(Policy = Policies.MasterDataDelete)]
    public async Task<IActionResult> Delete(int id, CancellationToken ct) { await Sender.Send(new DeleteCategoryCommand(id), ct); return NoContent(); }
}

public class SuppliersController : ApiControllerBase
{
    [HttpGet] public Task<PagedResult<SupplierDto>> List([FromQuery] GetSuppliersQuery q, CancellationToken ct) => Sender.Send(q, ct);
    [HttpGet("{id:int}")] public Task<SupplierDto> Get(int id, CancellationToken ct) => Sender.Send(new GetSupplierByIdQuery(id), ct);

    [HttpPost, Authorize(Policy = Policies.MasterDataWrite)]
    public async Task<ActionResult<SupplierDto>> Create(SaveSupplierModel model, CancellationToken ct)
    {
        var dto = await Sender.Send(new CreateSupplierCommand(model), ct);
        return CreatedAtAction(nameof(Get), new { id = dto.Id }, dto);
    }

    [HttpPut("{id:int}"), Authorize(Policy = Policies.MasterDataWrite)]
    public Task<SupplierDto> Update(int id, SaveSupplierModel model, CancellationToken ct) => Sender.Send(new UpdateSupplierCommand(id, model), ct);

    [HttpDelete("{id:int}"), Authorize(Policy = Policies.MasterDataDelete)]
    public async Task<IActionResult> Delete(int id, CancellationToken ct) { await Sender.Send(new DeleteSupplierCommand(id), ct); return NoContent(); }
}

public class WarehousesController : ApiControllerBase
{
    [HttpGet] public Task<PagedResult<WarehouseDto>> List([FromQuery] GetWarehousesQuery q, CancellationToken ct) => Sender.Send(q, ct);
    [HttpGet("{id:int}")] public Task<WarehouseDto> Get(int id, CancellationToken ct) => Sender.Send(new GetWarehouseByIdQuery(id), ct);

    [HttpPost, Authorize(Policy = Policies.MasterDataWrite)]
    public async Task<ActionResult<WarehouseDto>> Create(CreateWarehouseCommand cmd, CancellationToken ct)
    {
        var dto = await Sender.Send(cmd, ct);
        return CreatedAtAction(nameof(Get), new { id = dto.Id }, dto);
    }

    [HttpPut("{id:int}"), Authorize(Policy = Policies.MasterDataWrite)]
    public Task<WarehouseDto> Update(int id, CreateWarehouseCommand b, CancellationToken ct) =>
        Sender.Send(new UpdateWarehouseCommand(id, b.Code, b.Name, b.Address, b.IsActive), ct);

    [HttpDelete("{id:int}"), Authorize(Policy = Policies.MasterDataDelete)]
    public async Task<IActionResult> Delete(int id, CancellationToken ct) { await Sender.Send(new DeleteWarehouseCommand(id), ct); return NoContent(); }
}

public class ProductsController : ApiControllerBase
{
    [HttpGet] public Task<PagedResult<ProductDto>> List([FromQuery] GetProductsQuery q, CancellationToken ct) => Sender.Send(q, ct);
    [HttpGet("lookup")] public Task<IReadOnlyList<ProductLookupDto>> Lookup(CancellationToken ct) => Sender.Send(new GetProductLookupQuery(), ct);
    [HttpGet("{id:int}")] public Task<ProductDto> Get(int id, CancellationToken ct) => Sender.Send(new GetProductByIdQuery(id), ct);

    [HttpPost, Authorize(Policy = Policies.MasterDataWrite)]
    public async Task<ActionResult<ProductDto>> Create(SaveProductModel model, CancellationToken ct)
    {
        var dto = await Sender.Send(new CreateProductCommand(model), ct);
        return CreatedAtAction(nameof(Get), new { id = dto.Id }, dto);
    }

    [HttpPut("{id:int}"), Authorize(Policy = Policies.MasterDataWrite)]
    public Task<ProductDto> Update(int id, SaveProductModel model, CancellationToken ct) => Sender.Send(new UpdateProductCommand(id, model), ct);

    [HttpDelete("{id:int}"), Authorize(Policy = Policies.MasterDataDelete)]
    public async Task<IActionResult> Delete(int id, CancellationToken ct) { await Sender.Send(new DeleteProductCommand(id), ct); return NoContent(); }
}

[Route("api/purchase-orders")]
public class PurchaseOrdersController : ApiControllerBase
{
    [HttpGet] public Task<PagedResult<PurchaseOrderListItem>> List([FromQuery] GetPurchaseOrdersQuery q, CancellationToken ct) => Sender.Send(q, ct);
    [HttpGet("{id:int}")] public Task<PurchaseOrderDto> Get(int id, CancellationToken ct) => Sender.Send(new GetPurchaseOrderByIdQuery(id), ct);

    [HttpPost, Authorize(Policy = Policies.Purchasing)]
    public async Task<ActionResult<PurchaseOrderDto>> Create(SavePurchaseOrderModel model, CancellationToken ct)
    {
        var dto = await Sender.Send(new CreatePurchaseOrderCommand(model), ct);
        return CreatedAtAction(nameof(Get), new { id = dto.Id }, dto);
    }

    [HttpPut("{id:int}"), Authorize(Policy = Policies.Purchasing)]
    public Task<PurchaseOrderDto> Update(int id, SavePurchaseOrderModel model, CancellationToken ct) => Sender.Send(new UpdatePurchaseOrderCommand(id, model), ct);

    [HttpDelete("{id:int}"), Authorize(Policy = Policies.Purchasing)]
    public async Task<IActionResult> Delete(int id, CancellationToken ct) { await Sender.Send(new DeletePurchaseOrderCommand(id), ct); return NoContent(); }

    [HttpPost("{id:int}/submit"), Authorize(Policy = Policies.Purchasing)]
    public Task<PurchaseOrderDto> Submit(int id, CancellationToken ct) => Change(id, PurchaseOrderAction.Submit, null, ct);

    [HttpPost("{id:int}/approve"), Authorize(Policy = Policies.Approver)]
    public Task<PurchaseOrderDto> Approve(int id, CancellationToken ct) => Change(id, PurchaseOrderAction.Approve, null, ct);

    public record RejectRequest(string Reason);
    [HttpPost("{id:int}/reject"), Authorize(Policy = Policies.Approver)]
    public Task<PurchaseOrderDto> Reject(int id, RejectRequest body, CancellationToken ct) => Change(id, PurchaseOrderAction.Reject, body.Reason, ct);

    [HttpPost("{id:int}/reopen"), Authorize(Policy = Policies.Purchasing)]
    public Task<PurchaseOrderDto> Reopen(int id, CancellationToken ct) => Change(id, PurchaseOrderAction.Reopen, null, ct);

    [HttpPost("{id:int}/cancel"), Authorize(Policy = Policies.Purchasing)]
    public Task<PurchaseOrderDto> Cancel(int id, CancellationToken ct) => Change(id, PurchaseOrderAction.Cancel, null, ct);

    public record ReceiveRequest(IReadOnlyList<ReceiveLineInput>? Lines, string? Note);
    /// <summary>
    /// Thủ kho nhập một đợt: phiếu nhập + cộng tồn + giá vốn bình quân + sổ kho + bút toán trong 1 transaction.
    /// Không gửi body (hoặc lines rỗng) = nhập hết số còn thiếu.
    /// </summary>
    [HttpPost("{id:int}/receive"), Authorize(Policy = Policies.StockOperator)]
    public Task<PurchaseOrderDto> Receive(int id, [FromBody(EmptyBodyBehavior = Microsoft.AspNetCore.Mvc.ModelBinding.EmptyBodyBehavior.Allow)] ReceiveRequest? body,
        CancellationToken ct) =>
        Sender.Send(new ChangePurchaseOrderStatusCommand(id, PurchaseOrderAction.Receive, body?.Note, body?.Lines), ct);

    /// <summary>Chốt đơn thiếu: NCC không giao nốt phần còn lại.</summary>
    [HttpPost("{id:int}/close-short"), Authorize(Policy = Policies.StockOperator)]
    public Task<PurchaseOrderDto> CloseShort(int id, RejectRequest body, CancellationToken ct) => Change(id, PurchaseOrderAction.CloseShort, body.Reason, ct);

    private Task<PurchaseOrderDto> Change(int id, PurchaseOrderAction action, string? reason, CancellationToken ct) =>
        Sender.Send(new ChangePurchaseOrderStatusCommand(id, action, reason), ct);
}

public class InventoryController : ApiControllerBase
{
    [HttpGet("stock")] public Task<PagedResult<StockDto>> Stock([FromQuery] GetStockQuery q, CancellationToken ct) => Sender.Send(q, ct);
    [HttpGet("transactions")] public Task<PagedResult<StockTransactionDto>> Transactions([FromQuery] GetStockTransactionsQuery q, CancellationToken ct) => Sender.Send(q, ct);

    [HttpPost("adjust"), Authorize(Policy = Policies.StockOperator)]
    public Task<StockTransactionDto> Adjust(AdjustStockCommand cmd, CancellationToken ct) => Sender.Send(cmd, ct);

    [HttpPost("issue"), Authorize(Policy = Policies.StockOperator)]
    public Task<StockTransactionDto> Issue(IssueStockCommand cmd, CancellationToken ct) => Sender.Send(cmd, ct);

    [HttpPost("transfer"), Authorize(Policy = Policies.StockOperator)]
    public Task<IReadOnlyList<StockTransactionDto>> Transfer(TransferStockCommand cmd, CancellationToken ct) => Sender.Send(cmd, ct);
}

[Route("api/supplier-payments")]
public class SupplierPaymentsController : ApiControllerBase
{
    [HttpGet] public Task<PagedResult<SupplierPaymentDto>> List([FromQuery] GetPaymentsQuery q, CancellationToken ct) => Sender.Send(q, ct);
    [HttpGet("{id:int}")] public Task<SupplierPaymentDto> Get(int id, CancellationToken ct) => Sender.Send(new GetPaymentByIdQuery(id), ct);
    /// <summary>Phiếu nhập còn nợ của NCC, để chọn phân bổ phiếu chi.</summary>
    [HttpGet("open-receipts")] public Task<IReadOnlyList<OpenReceiptDto>> OpenReceipts(int supplierId, CancellationToken ct) => Sender.Send(new GetOpenReceiptsQuery(supplierId), ct);

    [HttpPost, Authorize(Policy = Policies.Finance)]
    public async Task<ActionResult<SupplierPaymentDto>> Create(SavePaymentModel model, CancellationToken ct)
    {
        var dto = await Sender.Send(new CreatePaymentCommand(model), ct);
        return CreatedAtAction(nameof(Get), new { id = dto.Id }, dto);
    }

    [HttpPut("{id:int}"), Authorize(Policy = Policies.Finance)]
    public Task<SupplierPaymentDto> Update(int id, SavePaymentModel model, CancellationToken ct) => Sender.Send(new UpdatePaymentCommand(id, model), ct);

    [HttpDelete("{id:int}"), Authorize(Policy = Policies.Finance)]
    public async Task<IActionResult> Delete(int id, CancellationToken ct) { await Sender.Send(new DeletePaymentCommand(id), ct); return NoContent(); }
}

[Authorize(Policy = Policies.AdminOnly)]
public class UsersController : ApiControllerBase
{
    [HttpGet] public Task<PagedResult<UserDto>> List([FromQuery] GetUsersQuery q, CancellationToken ct) => Sender.Send(q, ct);
    [HttpGet("{id:int}")] public Task<UserDto> Get(int id, CancellationToken ct) => Sender.Send(new GetUserByIdQuery(id), ct);

    [HttpPost]
    public async Task<ActionResult<UserDto>> Create(CreateUserCommand cmd, CancellationToken ct)
    {
        var dto = await Sender.Send(cmd, ct);
        return CreatedAtAction(nameof(Get), new { id = dto.Id }, dto);
    }

    public record UpdateUserRequest(string FullName, string? Email, MiniErp.Domain.Enums.UserRole Role, bool IsActive, string? Password);
    [HttpPut("{id:int}")]
    public Task<UserDto> Update(int id, UpdateUserRequest b, CancellationToken ct) =>
        Sender.Send(new UpdateUserCommand(id, b.FullName, b.Email, b.Role, b.IsActive, b.Password), ct);

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id, CancellationToken ct) { await Sender.Send(new DeleteUserCommand(id), ct); return NoContent(); }
}

public class ReportsController(IServiceProvider services) : ApiControllerBase
{
    [HttpGet("dashboard")] public Task<DashboardSummary> Dashboard(CancellationToken ct) => Sender.Send(new GetDashboardQuery(), ct);
    [HttpGet("inventory-valuation")] public Task<IReadOnlyList<InventoryValuationRow>> Valuation(int? warehouseId, CancellationToken ct) => Sender.Send(new GetInventoryValuationQuery(warehouseId), ct);
    [HttpGet("low-stock")] public Task<IReadOnlyList<LowStockRow>> LowStock(CancellationToken ct) => Sender.Send(new GetLowStockQuery(), ct);

    [HttpGet("supplier-debt"), Authorize(Policy = Policies.Finance)]
    public Task<IReadOnlyList<SupplierDebtRow>> SupplierDebt(DateTime? asOf, CancellationToken ct) => Sender.Send(new GetSupplierDebtQuery(asOf), ct);

    /// <summary>Chạy ngay job cảnh báo tồn thấp: qua Hangfire nếu bật, ngược lại chạy trực tiếp.</summary>
    [HttpPost("low-stock/run-alert"), Authorize(Policy = Policies.Approver)]
    public async Task<IActionResult> RunLowStockAlert()
    {
        var client = services.GetService<Hangfire.IBackgroundJobClient>();
        if (client != null)
            return Accepted(new { jobId = client.Enqueue<MiniErp.Infrastructure.Jobs.LowStockAlertJob>(j => j.RunAsync()) });
        var count = await services.GetRequiredService<MiniErp.Infrastructure.Jobs.LowStockAlertJob>().RunAsync();
        return Ok(new { alerts = count });
    }
}

[Route("api/audit-logs"), Authorize(Policy = Policies.Approver)]
public class AuditLogsController : ApiControllerBase
{
    [HttpGet] public Task<PagedResult<AuditLogEntry>> List([FromQuery] AuditLogQuery q, CancellationToken ct) => Sender.Send(new GetAuditLogsQuery(q), ct);
    [HttpGet("stats")] public Task<AuditStats> Stats(int days = 30, CancellationToken ct = default) => Sender.Send(new GetAuditStatsQuery(days), ct);
}
