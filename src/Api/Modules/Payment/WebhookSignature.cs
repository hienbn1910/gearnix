using System.Security.Cryptography;
using System.Text;

namespace Gearnix.Api.Modules.Payment;

/// <summary>The webhook signature (Workflow.md §7.9): proves who sent a webhook and that nobody changed it.</summary>
public static class WebhookSignature
{
    /// <summary>
    /// HMAC-SHA256 of <c>"{timestamp}.{rawBody}"</c>, as lower-case hex. The timestamp is signed together with the body,
    /// so an old webhook cannot be sent again with a new time.
    /// </summary>
    public static string Compute(string secret, string timestamp, ReadOnlySpan<byte> rawBody)
    {
        byte[] signedBytes = [.. Encoding.UTF8.GetBytes($"{timestamp}."), .. rawBody];
        return Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), signedBytes));
    }
}
