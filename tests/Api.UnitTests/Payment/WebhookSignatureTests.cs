using System.Text;

using Gearnix.Api.Modules.Payment;

namespace Gearnix.Api.UnitTests.Payment;

public sealed class WebhookSignatureTests
{
    [Fact]
    public void Compute_KnownInput_MatchesOpenSsl()
    {
        // printf '%s' '1700000000.{"status":"Succeeded"}' | openssl dgst -sha256 -hmac 'a-known-secret'
        const string expected = "7e3aa3841562d0fb36ee6b54e10c8a5d69405cc4fa9e063910df4fc9b0f59eae";

        var signature = WebhookSignature.Compute(
            "a-known-secret", "1700000000", Encoding.UTF8.GetBytes("""{"status":"Succeeded"}"""));

        Assert.Equal(expected, signature);
    }

    [Theory]
    [InlineData("7e3aa3841562d0fb36ee6b54e10c8a5d69405cc4fa9e063910df4fc9b0f59eae", true)]
    [InlineData("7e3aa3841562d0fb36ee6b54e10c8a5d69405cc4fa9e063910df4fc9b0f59eaf", false)] // last character
    [InlineData("7e3aa3841562d0fb", false)] // only the beginning
    [InlineData("", false)]
    public void IsValid_KnownInput_AcceptsOnlyTheWholeSignature(string signature, bool expected)
    {
        Assert.Equal(expected, WebhookSignature.IsValid(
            "a-known-secret", "1700000000", Encoding.UTF8.GetBytes("""{"status":"Succeeded"}"""), signature));
    }
}
