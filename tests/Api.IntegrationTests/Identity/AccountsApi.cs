using System.Net;
using System.Net.Http.Json;

using Gearnix.Api.IntegrationTests.Infrastructure;

namespace Gearnix.Api.IntegrationTests.Identity;

/// <summary>Real accounts, for tests that show a user's name; most tests only need an id and a role.</summary>
internal static class AccountsApi
{
    /// <summary>Registers a customer through the API; returns the new user id. The roles must have been seeded.</summary>
    public static async Task<Guid> RegisterAccountAsync(GearnixApiFactory factory, string fullName)
    {
        using var client = factory.CreateApiClient();
        var response = await client.PostAsJsonAsync("/api/auth/register",
            new { email = AuthEndpointsTests.UniqueEmail(), password = "correct horse battery", fullName },
            TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var account = await response.Content.ReadFromJsonAsync<AccountBody>(TestContext.Current.CancellationToken);
        return account?.Id ?? throw new InvalidOperationException("Empty account body.");
    }

    private sealed record AccountBody(Guid Id, string FullName);
}
