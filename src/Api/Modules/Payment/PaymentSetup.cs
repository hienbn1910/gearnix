using Gearnix.Api.Common.Hosting;
using Gearnix.Api.Modules.Payment.MockGateway;

namespace Gearnix.Api.Modules.Payment;

public static class PaymentSetup
{
    public static IServiceCollection AddPaymentModule(this IServiceCollection services, IHostEnvironment environment)
    {
        services.AddScoped<PaymentRepository>();
        services.AddScoped<PaymentService>();
        services.AddScoped<PaymentWebhookService>();

        // In every environment: the webhook endpoint always exists, and an empty secret would accept anybody's signature.
        services.AddOptions<PaymentOptions>()
            .BindConfiguration(PaymentOptions.SectionName)
            .ValidateDataAnnotations()
            .ValidateOnStart();
        if (environment.HasDemoData())
        {
            services.AddMockGateway();
            services.AddScoped<RefundService>();
            services.AddHostedService<RefundJob>();
        }
        else
        {
            services.RemoveMockGatewayRoutes();
        }

        return services;
    }
}
