using System.Threading.Channels;

using Microsoft.AspNetCore.Mvc.ApplicationParts;
using Microsoft.AspNetCore.Mvc.Controllers;

namespace Gearnix.Api.Modules.Payment.MockGateway;

public static class MockGatewaySetup
{
    /// <summary>Call this in Development and Demo only: whoever can reach the gateway can pay without money.</summary>
    public static IServiceCollection AddMockGateway(this IServiceCollection services)
    {
        services.AddSingleton(Channel.CreateUnbounded<QueuedWebhook>());
        services.AddSingleton<MockPaymentGateway>();
        services.AddSingleton<IPaymentGateway>(provider => provider.GetRequiredService<MockPaymentGateway>());
        services.AddHostedService<MockWebhookSender>();
        services.AddHttpClient(MockWebhookSender.HttpClientName)
            // A redirect is not an acceptance: following one could turn the POST into a GET and look like a success.
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false })
            .RedactLoggedHeaders([MockWebhookSender.SignatureHeader]); // header logging is off by default, but stay safe
        services.AddOptions<MockGatewayOptions>()
            .BindConfiguration(MockGatewayOptions.SectionName)
            .ValidateDataAnnotations()
            .ValidateOnStart();
        services.AddOptions<PaymentOptions>()
            .BindConfiguration(PaymentOptions.SectionName)
            .ValidateDataAnnotations()
            .ValidateOnStart();
        return services;
    }

    /// <summary>MVC finds every controller by itself; this takes the mock gateway's out, so its route does not exist.</summary>
    public static IServiceCollection RemoveMockGatewayRoutes(this IServiceCollection services)
    {
        services.AddControllers().ConfigureApplicationPartManager(
            manager => manager.FeatureProviders.Add(new WithoutMockGateway()));
        return services;
    }

    private sealed class WithoutMockGateway : IApplicationFeatureProvider<ControllerFeature>
    {
        public void PopulateFeature(IEnumerable<ApplicationPart> parts, ControllerFeature feature)
        {
            foreach (var controller in feature.Controllers.Where(type => type == typeof(MockGatewayController)).ToList())
            {
                feature.Controllers.Remove(controller);
            }
        }
    }
}
