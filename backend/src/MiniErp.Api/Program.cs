using System.Text;
using System.Text.Json.Serialization;
using Hangfire;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;
using MiniErp.Api.Extensions;
using MiniErp.Api.Middleware;
using MiniErp.Application;
using MiniErp.Infrastructure;
using MiniErp.Infrastructure.Auth;
using MiniErp.Infrastructure.Jobs;
using MiniErp.Infrastructure.Persistence;

var builder = WebApplication.CreateBuilder(args);
var config = builder.Configuration;

builder.Services.AddApplication();
builder.Services.AddInfrastructure(config);

builder.Services.AddControllers()
    .AddJsonOptions(o => o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));

// JWT Bearer + phân quyền theo role
var jwt = config.GetSection(JwtOptions.Section).Get<JwtOptions>()!;
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(o =>
    {
        o.MapInboundClaims = false;
        o.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true, ValidIssuer = jwt.Issuer,
            ValidateAudience = true, ValidAudience = jwt.Audience,
            ValidateIssuerSigningKey = true, IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.Key)),
            ValidateLifetime = true, ClockSkew = TimeSpan.FromMinutes(1),
            NameClaimType = System.Security.Claims.ClaimTypes.Name,
            RoleClaimType = System.Security.Claims.ClaimTypes.Role
        };
    });
builder.Services.AddAuthorization(Policies.Register);

builder.Services.AddCors(o => o.AddDefaultPolicy(p => p
    .WithOrigins(config.GetSection("Cors:Origins").Get<string[]>() ?? ["http://localhost:5173"])
    .AllowAnyHeader().AllowAnyMethod().WithExposedHeaders(CorrelationIdMiddleware.Header)));

var health = builder.Services.AddHealthChecks();
if (!string.Equals(config["Database:Provider"], "Sqlite", StringComparison.OrdinalIgnoreCase))
    health.AddSqlServer(config.GetConnectionString("SqlServer")!, name: "sqlserver");

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new OpenApiInfo { Title = "ERP – Purchasing, Sales, Inventory & Accounting API", Version = "v1" });
    c.CustomSchemaIds(t => t.FullName!.Replace('+', '.'));
    var scheme = new OpenApiSecurityScheme
    {
        Name = "Authorization", Type = SecuritySchemeType.Http, Scheme = "bearer", BearerFormat = "JWT", In = ParameterLocation.Header,
        Reference = new OpenApiReference { Type = ReferenceType.SecurityScheme, Id = "Bearer" }
    };
    c.AddSecurityDefinition("Bearer", scheme);
    c.AddSecurityRequirement(new OpenApiSecurityRequirement { [scheme] = Array.Empty<string>() });
});

var app = builder.Build();

// Tạo DB + migrate + seed trước khi Hangfire / request đầu tiên đụng tới database.
if (!config.GetValue<bool>("Database:SkipInitialize"))
    await DbInitializer.InitializeAsync(app.Services, seed: config.GetValue("Database:Seed", true));


app.UseMiddleware<CorrelationIdMiddleware>();
app.UseMiddleware<ExceptionHandlingMiddleware>();

if (app.Environment.IsDevelopment() || config.GetValue<bool>("Swagger:Enabled"))
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseCors();
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();
app.MapHealthChecks("/health");

if (config.GetValue<bool>("Hangfire:Enabled") && app.Services.GetService<IRecurringJobManager>() is { } jobs)
{
    app.UseHangfireDashboard("/hangfire");
    jobs.AddOrUpdate<LowStockAlertJob>("low-stock-alert", j => j.RunAsync(), "0 7 * * *");
}

app.Run();

public partial class Program;
