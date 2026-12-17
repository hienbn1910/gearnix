using System.Security.Cryptography;
using System.Text;

namespace Gearnix.Api.Modules.Payment;

/// <summary>The webhook signature (Workflow.md §7.9): proves who sent a webhook and that nobody changed it.</summary>
public static class WebhookSignature
{
    /// <summary>When the webhook was sent, in Unix seconds.</summary>
    public const string TimestampHeader = "X-Timestamp";

    public const string SignatureHeader = "X-Signature";

    /// <summary>
    /// HMAC-SHA256 of <c>"{timestamp}.{rawBody}"</c>, as lower-case hex. The timestamp is signed together with the body,
    /// so an old webhook cannot be sent again with a new time.
    /// </summary>
    public static string Compute(string secret, string timestamp, ReadOnlySpan<byte> rawBody)
    {
        byte[] signedBytes = [.. Encoding.UTF8.GetBytes($"{timestamp}."), .. rawBody];
        return Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), signedBytes));
    }

    /// <summary>
    /// Whether <paramref name="signature"/> belongs to this timestamp and body. The comparison takes equally long wherever the
    /// first difference is, so response times do not help to guess a signature character by character.
    /// </summary>
    public static bool IsValid(string secret, string timestamp, ReadOnlySpan<byte> rawBody, string signature) =>
        CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(Compute(secret, timestamp, rawBody)), Encoding.UTF8.GetBytes(signature));
}
