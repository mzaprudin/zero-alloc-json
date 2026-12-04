using System.Buffers;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using GapSonar.Core.Shared;
using GapSonar.Core.Shared.Infrastructure.Serialization;

namespace RouterBenchmark;

/// <summary>Original symbol extraction with a bounded resource scan before extraction.</summary>
public sealed class JsonMessageRouter : IMessageRouter<int>
{
    private readonly SymbolLookup _symbolLookup;
    private readonly JsonReadLimits _limits;

    /// <summary>Uses the shared finite defaults while preserving the original constructor.</summary>
    public JsonMessageRouter(SymbolLookup symbolLookup) : this(symbolLookup, JsonReadLimits.Default) { }

    /// <summary>Creates a router with explicit immutable resource budgets.</summary>
    public JsonMessageRouter(SymbolLookup symbolLookup, JsonReadLimits limits)
    {
        ArgumentNullException.ThrowIfNull(symbolLookup);
        ArgumentNullException.ThrowIfNull(limits);
        _symbolLookup = symbolLookup;
        _limits = limits;
    }

    /// <summary>Checks resources for the first root value, then uses the original extraction algorithm.</summary>
    public bool Route(ReadOnlySequence<byte> message, out SymbolId symbolId, out int context)
    {
        symbolId = default;
        context = 0;
        if (!RouterResources.Validate(message, _limits)) return false;
        var reader = new Utf8JsonReader(message, new JsonReaderOptions { MaxDepth = _limits.MaxDepth });
        try
        {
            while (reader.Read())
            {
                if (reader.TokenType == JsonTokenType.PropertyName && reader.ValueTextEquals("symbol"u8))
                {
                    if (reader.Read() && reader.TokenType == JsonTokenType.String)
                    {
                        _limits.CheckTokenLength(reader.HasValueSequence ? reader.ValueSequence.Length : reader.ValueSpan.Length);
                        // Sequence/escape extraction semantics are deliberately left to A7.
                        return _symbolLookup(reader.ValueSpan, out symbolId);
                    }
                }
            }
        }
        catch (JsonException) { }
        return false;
    }
}

/// <summary>Original generated-regex extraction, with bounded input and temporary buffers.</summary>
public sealed partial class RegexMessageRouter : IMessageRouter<int>
{
    private readonly SymbolLookup _symbolLookup;
    private readonly JsonReadLimits _limits;

    /// <summary>Uses the shared finite defaults while preserving the original constructor.</summary>
    public RegexMessageRouter(SymbolLookup symbolLookup) : this(symbolLookup, JsonReadLimits.Default) { }

    /// <summary>Creates a router with explicit immutable resource budgets.</summary>
    public RegexMessageRouter(SymbolLookup symbolLookup, JsonReadLimits limits)
    {
        ArgumentNullException.ThrowIfNull(symbolLookup);
        ArgumentNullException.ThrowIfNull(limits);
        _symbolLookup = symbolLookup;
        _limits = limits;
    }

    [GeneratedRegex("\"symbol\":\"[^\"]+\"")]
    private static partial Regex SymbolRegex();

    /// <summary>Checks resources before copying/decoding; historical UTF-16/byte index assumptions remain.</summary>
    public bool Route(ReadOnlySequence<byte> message, out SymbolId symbolId, out int context)
    {
        symbolId = default;
        context = 0;
        if (!RouterResources.Validate(message, _limits)) return false;
        byte[]? byteRental = null;
        char[]? charRental = null;
        try
        {
            ReadOnlySpan<byte> bytes = RouterResources.Contiguous(message, _limits, out byteRental);
            const int CharacterCapacity = JsonReadLimits.StackBufferBytes / sizeof(char);
            Span<char> buffer = bytes.Length <= CharacterCapacity
                ? stackalloc char[CharacterCapacity]
                : (charRental = ArrayPool<char>.Shared.Rent(bytes.Length));
            int written = Encoding.UTF8.GetChars(bytes, buffer);
            ReadOnlySpan<char> chars = buffer[..written];
            foreach (var match in SymbolRegex().EnumerateMatches(chars))
            {
                const int SymbolValueOffset = 10;
                const int SymbolMatchOverhead = 11;
                int valueStart = checked(match.Index + SymbolValueOffset);
                int valueLength = match.Length - SymbolMatchOverhead;
                if (valueLength > 0)
                {
                    _limits.CheckTokenLength(Encoding.UTF8.GetByteCount(chars.Slice(valueStart, valueLength)));
                    return _symbolLookup(bytes.Slice(valueStart, valueLength), out symbolId);
                }
            }
        }
        catch (JsonException) { }
        finally
        {
            if (charRental is not null) ArrayPool<char>.Shared.Return(charRental);
            if (byteRental is not null) ArrayPool<byte>.Shared.Return(byteRental);
        }
        return false;
    }
}

/// <summary>Original compact-ASCII Span.IndexOf extraction with bounded resource use.</summary>
public sealed class CustomMessageRouter : IMessageRouter<int>
{
    private static readonly byte[] SYMBOL_MARKER = "\"symbol\":\""u8.ToArray();
    private readonly SymbolLookup _symbolLookup;
    private readonly JsonReadLimits _limits;

    /// <summary>Uses the shared finite defaults while preserving the original constructor.</summary>
    public CustomMessageRouter(SymbolLookup symbolLookup) : this(symbolLookup, JsonReadLimits.Default) { }

    /// <summary>Creates a router with explicit immutable resource budgets.</summary>
    public CustomMessageRouter(SymbolLookup symbolLookup, JsonReadLimits limits)
    {
        ArgumentNullException.ThrowIfNull(symbolLookup);
        ArgumentNullException.ThrowIfNull(limits);
        _symbolLookup = symbolLookup;
        _limits = limits;
    }

    /// <summary>Checks resources before raw extraction; root/path/escaping semantics remain historical.</summary>
    public bool Route(ReadOnlySequence<byte> message, out SymbolId symbolId, out int context)
    {
        symbolId = default;
        context = 0;
        if (!RouterResources.Validate(message, _limits)) return false;
        byte[]? rental = null;
        try
        {
            ReadOnlySpan<byte> span = RouterResources.Contiguous(message, _limits, out rental);
            int index = span.IndexOf(SYMBOL_MARKER);
            if (index >= 0)
            {
                int valueStart = checked(index + SYMBOL_MARKER.Length);
                var remaining = span[valueStart..];
                int endIndex = remaining.IndexOf((byte)'"');
                if (endIndex >= 0)
                {
                    _limits.CheckTokenLength(endIndex);
                    return _symbolLookup(remaining[..endIndex], out symbolId);
                }
            }
        }
        catch (JsonException) { }
        finally { if (rental is not null) ArrayPool<byte>.Shared.Return(rental); }
        return false;
    }
}

/// <summary>Resource-only scan: it does not promise A7 symbol-path or complete-tail validation.</summary>
internal static class RouterResources
{
    internal static bool Validate(ReadOnlySequence<byte> message, JsonReadLimits limits)
    {
        try
        {
            JsonPopulator.ValidateValue(message, limits);
            return true;
        }
        catch (JsonException) { return false; }
    }

    internal static ReadOnlySpan<byte> Contiguous(ReadOnlySequence<byte> message, JsonReadLimits limits, out byte[]? rental)
    {
        rental = null;
        limits.CheckMessageLength(message.Length);
        int length = JsonReadLimits.CheckedLength(message.Length);
        if (message.IsSingleSegment) return message.FirstSpan;
        rental = ArrayPool<byte>.Shared.Rent(length);
        message.CopyTo(rental.AsSpan(0, length));
        return rental.AsSpan(0, length);
    }
}
