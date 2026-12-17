namespace Gearnix.Api.Composition;

public static class CompositionSetup
{
    /// <summary>Read-only views built from several modules (ADR 0011). Register after the modules they call.</summary>
    public static IServiceCollection AddComposition(this IServiceCollection services)
    {
        services.AddScoped<StockViewsService>();
        services.AddScoped<OrderViewsService>();
        return services;
    }
}
