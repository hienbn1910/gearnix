using System.Buffers.Binary;
using System.Buffers.Text;

namespace Gearnix.Api.Modules.Inventory;

/// <summary>
/// Where the next page of a stock ledger starts: the <c>CreatedAt</c> and <c>Id</c> of the last movement already
/// shown. The next page holds the movements that sort after it, newest first: <c>(created_at, id) &lt; (cursor)</c>.
/// <para>
/// Sent to the client as an opaque base64url string, so the client never builds or reads one: 8 bytes of UTC ticks,
/// then the 16 bytes of the id. A string that does not decode to exactly that is refused. A cursor is not signed: an
/// edited but well-formed one only moves the start of the page, and every movement it can reach is one the caller may
/// read anyway.
/// </para>
/// </summary>
public readonly record struct LedgerCursor(DateTimeOffset CreatedAt, Guid Id)
{
    private const int TicksLength = sizeof(long);
    private const int ByteLength = TicksLength + 16;

    public string Encode()
    {
        Span<byte> bytes = stackalloc byte[ByteLength];
        BinaryPrimitives.WriteInt64BigEndian(bytes, CreatedAt.UtcTicks);
        Id.TryWriteBytes(bytes[TicksLength..], bigEndian: true, out _);
        return Base64Url.EncodeToString(bytes);
    }

    public static bool TryDecode(string? text, out LedgerCursor cursor)
    {
        cursor = default;
        Span<byte> bytes = stackalloc byte[ByteLength];
        // IsValid first: the decoder throws, rather than returning false, on characters outside base64url.
        if (string.IsNullOrEmpty(text)
            || !Base64Url.IsValid(text, out var decodedLength)
            || decodedLength != ByteLength
            || !Base64Url.TryDecodeFromChars(text, bytes, out _)
            // The decoder also takes "+", "/" and padding; only the exact text Encode writes is a cursor.
            || Base64Url.EncodeToString(bytes) != text)
        {
            return false;
        }

        var ticks = BinaryPrimitives.ReadInt64BigEndian(bytes);
        if (ticks < DateTimeOffset.MinValue.UtcTicks || ticks > DateTimeOffset.MaxValue.UtcTicks)
        {
            return false;
        }

        cursor = new LedgerCursor(
            new DateTimeOffset(ticks, TimeSpan.Zero), new Guid(bytes[TicksLength..], bigEndian: true));
        return true;
    }
}
