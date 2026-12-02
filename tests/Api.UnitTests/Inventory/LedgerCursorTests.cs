using Gearnix.Api.Modules.Inventory;

namespace Gearnix.Api.UnitTests.Inventory;

public sealed class LedgerCursorTests
{
    [Fact]
    public void Decode_OfAnEncodedCursor_GivesBackTheSameTimeAndId()
    {
        var original = new LedgerCursor(
            new DateTimeOffset(2026, 12, 2, 9, 30, 15, TimeSpan.Zero).AddTicks(1_234_560), // microsecond precision
            Guid.Parse("01938a4b-7c2d-7e3f-8a1b-2c3d4e5f6a7b"));

        Assert.True(LedgerCursor.TryDecode(original.Encode(), out var decoded));
        Assert.Equal(original, decoded);
    }

    [Fact]
    public void Encode_IsUrlSafeText()
    {
        var text = new LedgerCursor(DateTimeOffset.MaxValue, Guid.Parse("ffffffff-ffff-ffff-ffff-ffffffffffff")).Encode();

        Assert.Equal(32, text.Length); // 24 bytes, base64url without padding
        Assert.All(text, c => Assert.True(char.IsAsciiLetterOrDigit(c) || c is '-' or '_', $"'{c}' is not URL safe"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("not a cursor")] // spaces are not base64url
    [InlineData("AAAA")] // too short: 3 bytes
    [InlineData("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA")] // 31 characters: not a whole number of bytes
    [InlineData("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA")] // 27 bytes: too long
    [InlineData("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAA+/")] // + and / belong to base64, not base64url
    [InlineData("__________8AAAAAAAAAAAAAAAAAAAAA")] // ticks -1: before any valid time
    public void TryDecode_RefusesTextThatIsNotACursor(string text)
    {
        Assert.False(LedgerCursor.TryDecode(text, out _));
    }

    [Fact]
    public void TryDecode_RefusesNull()
    {
        Assert.False(LedgerCursor.TryDecode(null, out _));
    }
}
