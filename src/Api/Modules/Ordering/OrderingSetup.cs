namespace Gearnix.Api.Modules.Ordering;

public static class OrderingSetup
{
    public static IServiceCollection AddOrderingModule(this IServiceCollection services)
    {
        services.AddScoped<CartRepository>();
        services.AddScoped<CartService>();
        return services;
    }
}
