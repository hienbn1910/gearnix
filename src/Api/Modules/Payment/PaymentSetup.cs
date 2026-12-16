using Gearnix.Api.Common.Hosting;
using Gearnix.Api.Modules.Payment.MockGateway;

namespace Gearnix.Api.Modules.Payment;

public static class PaymentSetup
{
    public static IServiceCollection AddPaymentModule(this IServiceCollection services, IHostEnvironment environment)
    {
        services.AddScoped<PaymentRepository>();
        services.AddScoped<PaymentService>();
        if (environment.HasDemoData())
        {
            services.AddMockGateway();
        }
        else
        {
            services.RemoveMockGatewayRoutes();
        }

        return services;
    }
}
