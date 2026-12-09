using Hangfire;
using Hangfire.SqlServer;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using MiniErp.Application.Common.Interfaces;
using MiniErp.Infrastructure.Audit;
using MiniErp.Infrastructure.Auth;
using MiniErp.Infrastructure.Caching;
using MiniErp.Infrastructure.Jobs;
using MiniErp.Infrastructure.Persistence;
using MiniErp.Infrastructure.Persistence.Interceptors;
using MiniErp.Infrastructure.Reports;
using MongoDB.Driver;

namespace MiniErp.Infrastructure;

public static class DependencyInjection
{
    /// <summary>
    /// Cấu hình:
    ///  Database:Provider = SqlServer (mặc định) | Sqlite (test)
    ///  ConnectionStrings:SqlServer / Sqlite / Redis ; Mongo:ConnectionString
    ///  Hangfire:Enabled
    /// Redis / Mongo để trống thì tự dùng bản in-memory.
    /// </summary>
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration config)
    {
        services.AddHttpContextAccessor();
        services.AddSingleton<IDateTimeProvider, SystemDateTimeProvider>();
        services.AddScoped<ICurrentUser, HttpCurrentUser>();
        services.AddSingleton<IPasswordHasher, BcryptPasswordHasher>();
        services.Configure<JwtOptions>(config.GetSection(JwtOptions.Section));
        services.AddSingleton<IJwtTokenService, JwtTokenService>();

        // EF Core + interceptors
        services.AddScoped<AuditableEntityInterceptor>();
        services.AddScoped<AuditLogInterceptor>();
        var provider = config["Database:Provider"] ?? "SqlServer";
        services.AddDbContext<AppDbContext>((sp, options) =>
        {
            if (provider.Equals("Sqlite", StringComparison.OrdinalIgnoreCase))
                options.UseSqlite(config.GetConnectionString("Sqlite"));
            else
                options.UseSqlServer(config.GetConnectionString("SqlServer"), sql =>
                {
                    sql.EnableRetryOnFailure(5);
                    sql.MigrationsAssembly(typeof(AppDbContext).Assembly.FullName);
                });
            options.AddInterceptors(sp.GetRequiredService<AuditableEntityInterceptor>(), sp.GetRequiredService<AuditLogInterceptor>());
        });
        services.AddScoped<IAppDbContext>(sp => sp.GetRequiredService<AppDbContext>());
        services.AddScoped<IReportService, ReportService>();

        // MongoDB audit log
        services.Configure<MongoOptions>(config.GetSection(MongoOptions.Section));
        var mongo = config[$"{MongoOptions.Section}:ConnectionString"];
        if (!string.IsNullOrWhiteSpace(mongo))
        {
            services.AddSingleton<IMongoClient>(_ => new MongoClient(mongo));
            services.AddSingleton<IAuditLogService, MongoAuditLogService>();
        }
        else services.AddSingleton<IAuditLogService, InMemoryAuditLogService>();

        // Redis cache
        var redis = config.GetConnectionString("Redis");
        if (!string.IsNullOrWhiteSpace(redis))
            services.AddStackExchangeRedisCache(o => { o.Configuration = redis; o.InstanceName = ""; });
        else services.AddDistributedMemoryCache();
        services.AddSingleton<ICacheService, DistributedCacheService>();

        // Hangfire background jobs (lưu job trên SQL Server)
        services.AddScoped<LowStockAlertJob>();
        if (config.GetValue<bool>("Hangfire:Enabled") && !provider.Equals("Sqlite", StringComparison.OrdinalIgnoreCase))
        {
            services.AddHangfire(h => h
                .SetDataCompatibilityLevel(CompatibilityLevel.Version_180)
                .UseSimpleAssemblyNameTypeSerializer()
                .UseRecommendedSerializerSettings()
                .UseSqlServerStorage(config.GetConnectionString("SqlServer"), new SqlServerStorageOptions { PrepareSchemaIfNecessary = true }));
            services.AddHangfireServer();
        }

        return services;
    }
}
