using Gearnix.Api.Modules.Payment.Dtos;
using Gearnix.Api.Modules.Payment.Entities;
using Gearnix.Api.Modules.Payment.Validators;

namespace Gearnix.Api.UnitTests.Payment;

/// <summary>Missing ids and statuses are covered through the endpoint (WebhookVerificationTests).</summary>
public sealed class PaymentWebhookValidatorTests
{
    [Theory]
    [InlineData(100, true)]
    [InlineData(101, false)]
    public void Validate_ProviderTransactionId_HasAtMost100Characters(int length, bool valid)
    {
        Assert.Equal(valid, IsValid(new string('a', length)));
    }

    [Theory]
    [InlineData("T\01")] // PostgreSQL cannot store NUL in text
    [InlineData("T\n1")]
    public void Validate_ProviderTransactionIdWithControlCharacter_IsInvalid(string transactionId)
    {
        Assert.False(IsValid(transactionId));
    }

    private static bool IsValid(string transactionId) => new PaymentWebhookValidator()
        .Validate(new PaymentWebhook(
            Guid.CreateVersion7(), transactionId, Guid.CreateVersion7(), 100m, PaymentOutcome.Succeeded))
        .IsValid;
}
