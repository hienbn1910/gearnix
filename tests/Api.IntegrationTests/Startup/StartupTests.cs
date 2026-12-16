using Gearnix.Api.IntegrationTests.Infrastructure;

using Microsoft.Extensions.Options;

namespace Gearnix.Api.IntegrationTests.Startup;

public sealed class StartupTests
{
    [Fact]
    public async Task Start_ConnectionStringMissing_FailsWithValidationError()
    {
        await using var factory = new GearnixApiFactory(connectionString: null);

        var error = Assert.Throws<OptionsValidationException>(() => factory.CreateClient());

        Assert.Contains("ConnectionString", error.Message);
    }

    [Theory]
    [InlineData("MockGateway:WebhookUrl", "")]
    [InlineData("MockGateway:WebhookUrl", "/api/payments/webhook")] // not absolute: the gateway is an outside caller
    [InlineData("Payment:WebhookSecret", "")]
    [InlineData("Payment:WebhookSecret", "too-short")]
    public async Task Start_GatewayEnabledWithBadSetting_FailsWithValidationError(string key, string value)
    {
        await using var factory = new GearnixApiFactory(
            GearnixApiFactory.UnreachableConnectionString, "Demo", new Dictionary<string, string?> { [key] = value });

        var error = Assert.Throws<OptionsValidationException>(() => factory.CreateClient());

        Assert.Contains(key.Split(':')[1], error.Message);
        if (value.Length > 0)
        {
            Assert.DoesNotContain(value, error.Message); // a secret must not end up in the logs
        }
    }

    [Fact]
    public async Task Start_EnvironmentWithoutGateway_NeedsNoGatewaySettings()
    {
        await using var factory = new GearnixApiFactory(
            GearnixApiFactory.UnreachableConnectionString,
            settings: new Dictionary<string, string?> { ["MockGateway:WebhookUrl"] = "", ["Payment:WebhookSecret"] = "" });

        using var client = factory.CreateClient();
    }
}
