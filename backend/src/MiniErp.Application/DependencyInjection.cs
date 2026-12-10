using Microsoft.Extensions.DependencyInjection;
using MiniErp.Application.Common.Behaviors;

namespace MiniErp.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        var assembly = typeof(DependencyInjection).Assembly;
        services.AddMediatR(cfg =>
        {
            cfg.RegisterServicesFromAssembly(assembly);
            cfg.AddOpenBehavior(typeof(ValidationBehavior<,>));
        });
        services.AddValidatorsFromAssembly(assembly);
        services.AddScoped<Features.Inventory.InventoryPoster>();
        services.AddScoped<Features.Accounting.LedgerPoster>();
        services.AddScoped<Features.Sales.PricingService>();
        return services;
    }
}
