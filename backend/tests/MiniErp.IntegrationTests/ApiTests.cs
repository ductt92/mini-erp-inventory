using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace MiniErp.IntegrationTests;

/// <summary>Chạy cả API thật trong bộ nhớ (WebApplicationFactory) với SQLite file tạm, cache + audit in-memory.</summary>
public class ApiFactory : WebApplicationFactory<Program>
{
    private readonly string _dbPath = Path.Combine(Path.GetTempPath(), $"minierp-test-{Guid.NewGuid():N}.db");

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("Database:Provider", "Sqlite");
        builder.UseSetting("ConnectionStrings:Sqlite", $"Data Source={_dbPath}");
        builder.UseSetting("ConnectionStrings:Redis", "");
        builder.UseSetting("Mongo:ConnectionString", "");
        builder.UseSetting("Hangfire:Enabled", "false");
        builder.UseSetting("Jwt:Key", "integration-test-secret-key-at-least-32-characters");
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        if (File.Exists(_dbPath)) File.Delete(_dbPath);
    }
}

public class ApiTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    private async Task<HttpClient> ClientAs(string username)
    {
        var client = factory.CreateClient();
        var res = await client.PostAsJsonAsync("/api/auth/login", new { username, password = "Password@123" });
        res.EnsureSuccessStatusCode();
        var body = await res.Content.ReadFromJsonAsync<JsonElement>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", body.GetProperty("accessToken").GetString());
        return client;
    }

    [Fact]
    public async Task Wrong_password_returns_401()
    {
        var res = await factory.CreateClient().PostAsJsonAsync("/api/auth/login", new { username = "admin", password = "wrong" });
        res.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Anonymous_request_returns_401()
    {
        (await factory.CreateClient().GetAsync("/api/products")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Category_full_crud()
    {
        var c = await ClientAs("admin");

        var created = await c.PostAsJsonAsync("/api/categories", new { code = "it-cat", name = "Integration" });
        created.StatusCode.Should().Be(HttpStatusCode.Created);
        var id = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt32();

        var list = await c.GetFromJsonAsync<JsonElement>("/api/categories?search=IT-CAT");
        list.GetProperty("total").GetInt32().Should().Be(1);

        var updated = await c.PutAsJsonAsync($"/api/categories/{id}", new { code = "IT-CAT2", name = "Integration 2" });
        updated.StatusCode.Should().Be(HttpStatusCode.OK);
        (await updated.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString().Should().Be("IT-CAT2");

        (await c.DeleteAsync($"/api/categories/{id}")).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await c.GetAsync($"/api/categories/{id}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Validation_errors_return_400_problem_details()
    {
        var c = await ClientAs("admin");
        var res = await c.PostAsJsonAsync("/api/products", new { sku = "", name = "", categoryId = 0, unit = "", costPrice = -1 });
        res.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("errors").EnumerateObject().Should().NotBeEmpty();
    }

    [Fact]
    public async Task Staff_cannot_delete_master_data()
    {
        var c = await ClientAs("staff");
        (await c.DeleteAsync("/api/products/1")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Purchase_order_workflow_updates_stock()
    {
        var staff = await ClientAs("staff");
        var manager = await ClientAs("manager");
        var warehouse = await ClientAs("warehouse");

        async Task<int> Qty() => (await warehouse.GetFromJsonAsync<JsonElement>("/api/inventory/stock?warehouseId=1&productId=3"))
            .GetProperty("items")[0].GetProperty("quantity").GetInt32();
        var before = await Qty();

        var res = await staff.PostAsJsonAsync("/api/purchase-orders", new
        {
            supplierId = 1, warehouseId = 1, orderDate = DateTime.UtcNow.Date,
            lines = new[] { new { productId = 3, quantity = 7, unitPrice = 250000 } }
        });
        res.StatusCode.Should().Be(HttpStatusCode.Created);
        var id = (await res.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt32();

        (await staff.PostAsync($"/api/purchase-orders/{id}/submit", null)).EnsureSuccessStatusCode();
        (await staff.PostAsync($"/api/purchase-orders/{id}/approve", null)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await warehouse.PostAsync($"/api/purchase-orders/{id}/receive", null)).StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await manager.PostAsync($"/api/purchase-orders/{id}/approve", null)).EnsureSuccessStatusCode();
        var received = await warehouse.PostAsync($"/api/purchase-orders/{id}/receive", null);
        received.EnsureSuccessStatusCode();
        (await received.Content.ReadFromJsonAsync<JsonElement>(Json)).GetProperty("status").GetString().Should().Be("Received");

        (await Qty()).Should().Be(before + 7);
    }

    [Fact]
    public async Task Issuing_more_than_stock_returns_422()
    {
        var c = await ClientAs("warehouse");
        var res = await c.PostAsJsonAsync("/api/inventory/issue", new { warehouseId = 1, productId = 1, quantity = 1_000_000 });
        res.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task Payment_exceeding_supplier_debt_returns_422()
    {
        var c = await ClientAs("manager");
        var res = await c.PostAsJsonAsync("/api/supplier-payments", new { supplierId = 1, amount = 999_999_999_999m, paidAt = DateTime.UtcNow });
        res.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task Reports_and_audit_logs_work_without_sql_server()
    {
        var c = await ClientAs("manager");
        (await c.GetAsync("/api/reports/dashboard")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await c.GetAsync("/api/reports/supplier-debt")).StatusCode.Should().Be(HttpStatusCode.OK);
        var logs = await c.GetFromJsonAsync<JsonElement>("/api/audit-logs?pageSize=5");
        logs.GetProperty("total").GetInt32().Should().BeGreaterThan(0);
    }
}
