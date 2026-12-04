using System.Buffers;
using System.Collections.Concurrent;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using GapSonar.Core.Shared.Infrastructure.Serialization;

namespace GapSonar.Core.Shared;

public static class Shared
{
    public static readonly SimpleStringInterner GlobalInterner = new();
    public static readonly StringInternerDelegate GlobalInternDelegate = GlobalInterner.Intern;
    public static string? GetStringInterned(ref Utf8JsonReader reader) => AbstractParser.GetStringInterned(ref reader, GlobalInternDelegate);

    /// <summary>Decodes a token with explicit resource budgets and the shared interner.</summary>
    public static string? GetStringInterned(ref Utf8JsonReader reader, JsonReadLimits limits) => AbstractParser.GetStringInterned(ref reader, GlobalInternDelegate, limits);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static DateTime ParseHighPrecisionTimestamp(ReadOnlySpan<char> tsSpan)
        => ParseHighPrecisionTimestamp(tsSpan, JsonReadLimits.Default);

    /// <summary>Parses a caller-provided timestamp after checking its encoded UTF-8 size.</summary>
    public static DateTime ParseHighPrecisionTimestamp(ReadOnlySpan<char> tsSpan, JsonReadLimits limits)
    {
        ArgumentNullException.ThrowIfNull(limits);
        limits.CheckTokenLength(tsSpan.Length);
        limits.CheckTokenLength(Encoding.UTF8.GetByteCount(tsSpan));
        return ParseTimestampCharacters(tsSpan);
    }

    private static DateTime ParseTimestampCharacters(ReadOnlySpan<char> tsSpan)
    {
        if (tsSpan.IsEmpty) return default;

        int dotIdx = tsSpan.IndexOf('.');
        if (dotIdx != -1)
        {
            if (long.TryParse(tsSpan[..dotIdx], CultureInfo.InvariantCulture, out long val))
            {
                // Heuristic: If < 10 billion, it's seconds.
                var dt = val < 10_000_000_000L
                    ? DateTimeOffset.FromUnixTimeSeconds(val).UtcDateTime
                    : DateTimeOffset.FromUnixTimeMilliseconds(val).UtcDateTime;

                ReadOnlySpan<char> fracSpan = tsSpan[(dotIdx + 1)..];
                if (long.TryParse(fracSpan, CultureInfo.InvariantCulture, out long frac))
                {
                    // Convert fraction to Ticks
                    // If 'val' was seconds, frac is fraction of a second.
                    // If 'val' was ms, frac is fraction of a millisecond.
                    // To stay consistent with FromUnixTime, let's treat frac as
                    // fraction of the UNIT used.

                    if (val < 10_000_000_000L)
                    {
                        // Fraction of a second (1s = 10,000,000 ticks)
                        long ticks = fracSpan.Length switch
                        {
                            1 => frac * 1000000,
                            2 => frac * 100000,
                            3 => frac * 10000,
                            4 => frac * 1000,
                            5 => frac * 100,
                            6 => frac * 10,
                            7 => frac,
                            _ => (long)(frac * 10000000 / Math.Pow(10, fracSpan.Length))
                        };
                        return dt.AddTicks(ticks);
                    }
                    else
                    {
                        // Fraction of a millisecond (1ms = 10,000 ticks)
                        long ticks = fracSpan.Length switch
                        {
                            1 => frac * 1000,
                            2 => frac * 100,
                            3 => frac * 10,
                            4 => frac,
                            5 => frac / 10,
                            6 => frac / 100,
                            7 => frac / 1000,
                            _ => (long)(frac * 10000 / Math.Pow(10, fracSpan.Length))
                        };
                        return dt.AddTicks(ticks);
                    }
                }
                return dt;
            }
        }
        else if (long.TryParse(tsSpan, CultureInfo.InvariantCulture, out long val))
        {
            return val < 10_000_000_000L
                ? DateTimeOffset.FromUnixTimeSeconds(val).UtcDateTime
                : DateTimeOffset.FromUnixTimeMilliseconds(val).UtcDateTime;
        }

        return default;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static DateTime ParseHighPrecisionTimestamp(ReadOnlySpan<byte> tsSpan)
        => ParseHighPrecisionTimestamp(tsSpan, JsonReadLimits.Default);

    /// <summary>Checks the raw byte budget before the existing short timestamp conversion.</summary>
    public static DateTime ParseHighPrecisionTimestamp(ReadOnlySpan<byte> tsSpan, JsonReadLimits limits)
    {
        ArgumentNullException.ThrowIfNull(limits);
        limits.CheckTokenLength(tsSpan.Length);
        const int CharacterCapacity = JsonReadLimits.StackBufferBytes / sizeof(char);
        // Preserve the previous GetMaxCharCount(length) <= 128 supported-input bound,
        // without asking that API to add to an attacker-controlled Int32 length.
        if (tsSpan.Length >= CharacterCapacity)
            return default;

        Span<char> chars = stackalloc char[CharacterCapacity];

        // 3. Decode
        if (!Encoding.UTF8.TryGetChars(tsSpan, chars, out int actualChars))
            return default;

        // 4. Lookup using Span<char>
        return ParseTimestampCharacters(chars[..actualChars]);
    }
}

public delegate string StringInternerDelegate(ReadOnlySpan<char> chars);

/// <summary>String decoding shared by parsers, with optional caller-owned interning.</summary>
public static class AbstractParser
{
    /// <summary>Decodes JSON escape sequences before consulting the optional interner.</summary>
    public static string? GetStringInterned(ref Utf8JsonReader reader, StringInternerDelegate? interner)
        => GetStringInterned(ref reader, interner, JsonReadLimits.Default);

    /// <summary>Checks the raw token before decoding; callback spans are borrowed only during the call.</summary>
    public static string? GetStringInterned(ref Utf8JsonReader reader, StringInternerDelegate? interner, JsonReadLimits limits)
    {
        ArgumentNullException.ThrowIfNull(limits);
        int byteLength = limits.CheckTokenLength(reader.HasValueSequence ? reader.ValueSequence.Length : reader.ValueSpan.Length);
        if (interner is null) return reader.GetString();
        if (reader.TokenType == JsonTokenType.Null) return null;
        const int CharacterCapacity = JsonReadLimits.StackBufferBytes / sizeof(char);
        char[]? rental = null;
        // A complete UTF-8 token cannot decode into more UTF-16 code units than raw bytes.
        Span<char> chars = byteLength <= CharacterCapacity
            ? stackalloc char[CharacterCapacity]
            : (rental = ArrayPool<char>.Shared.Rent(byteLength));
        try
        {
            int charCount = reader.ValueIsEscaped ? reader.CopyString(chars)
                : !reader.HasValueSequence ? Encoding.UTF8.GetChars(reader.ValueSpan, chars)
                : DecodeSequence(reader.ValueSequence, chars, byteLength);
            return interner(chars[..charCount]);
        }
        finally { if (rental is not null) ArrayPool<char>.Shared.Return(rental); }
    }

    private static int DecodeSequence(in ReadOnlySequence<byte> sequence, Span<char> chars, int length)
    {
        byte[]? rental = null;
        Span<byte> bytes = length <= JsonReadLimits.StackBufferBytes
            ? stackalloc byte[JsonReadLimits.StackBufferBytes]
            : (rental = ArrayPool<byte>.Shared.Rent(length));
        try
        {
            sequence.CopyTo(bytes);
            return Encoding.UTF8.GetChars(bytes[..length], chars);
        }
        finally { if (rental is not null) ArrayPool<byte>.Shared.Return(rental); }
    }
}

public sealed class SimpleStringInterner
{
    private readonly ConcurrentDictionary<string, string> _pool = new(StringComparer.Ordinal);
    private readonly StringInternerDelegate _internDelegate;

    public SimpleStringInterner()
    {
        _internDelegate = Intern;
    }

    public string Intern(ReadOnlySpan<char> chars)
    {
        // .NET 9 feature: AlternateLookup allows querying Dictionary using Span without allocation
        var lookup = _pool.GetAlternateLookup<ReadOnlySpan<char>>();

        if (lookup.TryGetValue(chars, out var existing))
        {
            return existing;
        }

        string newString = new(chars);
        // TryAdd is thread-safe. If another thread added it in the meantime, we get the existing one.
        return _pool.GetOrAdd(newString, newString);
    }

    public string? GetStringInterned(ref Utf8JsonReader reader)
    {
        return AbstractParser.GetStringInterned(ref reader, _internDelegate);
    }

    /// <summary>Decodes a token with explicit budgets; retained-entry policy is unchanged.</summary>
    public string? GetStringInterned(ref Utf8JsonReader reader, JsonReadLimits limits)
        => AbstractParser.GetStringInterned(ref reader, _internDelegate, limits);
}
