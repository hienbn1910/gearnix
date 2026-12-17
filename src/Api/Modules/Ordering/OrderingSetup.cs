namespace Gearnix.Api.Modules.Ordering;

public static class OrderingSetup
{
    public static IServiceCollection AddOrderingModule(this IServiceCollection services)
    {
        services.AddScoped<CartRepository>();
        services.AddScoped<CartService>();
        services.AddScoped<OrderRepository>();
        services.AddScoped<CheckoutService>();
        services.AddScoped<OrderService>();
        services.AddScoped<OrderFulfilmentService>();
        services.AddScoped<OrderExpiryService>();
        services.AddHostedService<OrderExpiryJob>();
        services.AddScoped<IOrderingService, OrderingService>();
        services.AddOptions<OrderingOptions>()
            .BindConfiguration(OrderingOptions.SectionName)
            .ValidateDataAnnotations()
            .ValidateOnStart();
        return services;
    }
}
