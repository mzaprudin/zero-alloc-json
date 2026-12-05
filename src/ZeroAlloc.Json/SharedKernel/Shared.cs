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
        if (reader.TokenType == JsonTokenType.Null) return null;
        if (reader.TokenType != JsonTokenType.String) throw new JsonException("Expected a JSON string or null.");
        if (interner is null)
        {
            try { return reader.GetString(); }
            catch (InvalidOperationException error) { throw new JsonException("Invalid JSON string encoding.", error); }
            catch (ArgumentException error) { throw new JsonException("Invalid JSON string encoding.", error); }
        }
        const int CharacterCapacity = JsonReadLimits.StackBufferBytes / sizeof(char);
        char[]? rental = null;
        try
        {
            // CopyString validates UTF-8 and unescapes uniformly for contiguous and segmented input.
            Span<char> chars = byteLength <= CharacterCapacity
                ? stackalloc char[CharacterCapacity] : (rental = ArrayPool<char>.Shared.Rent(byteLength));
            int charCount;
            try { charCount = reader.CopyString(chars); }
            catch (InvalidOperationException error) { throw new JsonException("Invalid JSON string encoding.", error); }
            catch (ArgumentException error) { throw new JsonException("Invalid JSON string encoding.", error); }
            // Caller-owned delegate exceptions retain their identity and diagnostic information.
            return interner(chars[..charCount]);
        }
        finally { if (rental is not null) ArrayPool<char>.Shared.Return(rental); }
    }

}

/// <summary>A bounded, thread-safe string cache. Use an instance owned by a session to limit its lifetime.</summary>
/// <remarks>Budgets count entries and UTF-16 content, not dictionary overhead or total managed heap bytes.
/// An exhausted budget stops retention of new values; it does not reject the input string.
/// Caller-provided interner delegates are responsible for their own retention policy.</remarks>
public sealed class SimpleStringInterner
{
    /// <summary>Maximum retained entries used by the parameterless constructor.</summary>
    public const int DefaultMaxEntries = 16_384;
    /// <summary>Maximum retained UTF-16 code units used by the parameterless constructor.</summary>
    public const long DefaultMaxRetainedChars = 1_048_576;
    /// <summary>Maximum UTF-16 code units in a retained value used by the parameterless constructor.</summary>
    public const int DefaultMaxStringLength = 4096;

    private readonly ConcurrentDictionary<string, string> _pool = new(StringComparer.Ordinal);
    private readonly StringInternerDelegate _internDelegate;
    private readonly object _insertionLock = new();
    private int _entryCount;
    private long _retainedChars;

    /// <summary>Creates a cache with finite default budgets, also used by <see cref="Shared.GlobalInterner"/>.</summary>
    public SimpleStringInterner() : this(DefaultMaxEntries, DefaultMaxRetainedChars, DefaultMaxStringLength)
    {
    }

    /// <summary>Creates a cache with nonnegative entry, aggregate UTF-16 and per-value UTF-16 budgets.</summary>
    /// <remarks>A zero entry budget disables retention. Zero character budgets permit only empty strings.</remarks>
    public SimpleStringInterner(int maxEntries, long maxRetainedChars, int maxStringLength)
    {
        if (maxEntries < 0) throw new ArgumentOutOfRangeException(nameof(maxEntries));
        if (maxRetainedChars < 0) throw new ArgumentOutOfRangeException(nameof(maxRetainedChars));
        if (maxStringLength < 0) throw new ArgumentOutOfRangeException(nameof(maxStringLength));
        MaxEntries = maxEntries;
        MaxRetainedChars = maxRetainedChars;
        MaxStringLength = maxStringLength;
        _internDelegate = Intern;
    }

    /// <summary>Maximum number of retained distinct values.</summary>
    public int MaxEntries { get; }
    /// <summary>Maximum aggregate length of retained values in UTF-16 code units.</summary>
    public long MaxRetainedChars { get; }
    /// <summary>Maximum length of one retained value in UTF-16 code units.</summary>
    public int MaxStringLength { get; }

    /// <summary>Returns entry and character counts from one consistent insertion state.</summary>
    public StringInternerStatistics GetStatistics()
    {
        lock (_insertionLock) return new StringInternerStatistics(_entryCount, _retainedChars);
    }

    /// <summary>Returns a retained equal string, or a new string that is retained only when all budgets allow it.</summary>
    public string Intern(ReadOnlySpan<char> chars) => Intern(chars, null);

    /// <summary>Shares the real insertion path with deterministic tests for exceptions around publication.</summary>
    /// <remarks>The optional insertion operation is internal; production calls use ConcurrentDictionary.TryAdd directly.</remarks>
    internal string Intern(ReadOnlySpan<char> chars, Func<ConcurrentDictionary<string, string>, string, bool>? insertion)
    {
        // .NET 9 feature: AlternateLookup allows querying Dictionary using Span without allocation
        var lookup = _pool.GetAlternateLookup<ReadOnlySpan<char>>();

        if (lookup.TryGetValue(chars, out var existing))
        {
            return existing;
        }

        string newString = new(chars);
        lock (_insertionLock)
        {
            // Only misses contend. A competing insertion may have supplied this value while it was allocated.
            if (lookup.TryGetValue(chars, out existing)) return existing;
            if (_entryCount >= MaxEntries || chars.Length > MaxStringLength ||
                chars.Length > MaxRetainedChars - _retainedChars)
                return newString;

            // Reserve under the sole writer lock before TryAdd: it can publish a node and then throw
            // while growing its tables. The guards above make both additions representable.
            _entryCount++;
            _retainedChars += chars.Length;
            bool added;
            try
            {
                added = insertion is null ? _pool.TryAdd(newString, newString) : insertion(_pool, newString);
            }
            catch
            {
                // A failed resize may leave the new value visible. Retain its reservation if so;
                // otherwise return the unused budget. Neither probe nor arithmetic allocates.
                if (!_pool.ContainsKey(newString))
                {
                    _entryCount--;
                    _retainedChars -= chars.Length;
                }
                throw;
            }
            if (added) return newString;
            _entryCount--;
            _retainedChars -= chars.Length;
            return _pool[newString];
        }
    }

    /// <summary>Decodes a token with the default JSON budgets and this instance's retention budgets.</summary>
    public string? GetStringInterned(ref Utf8JsonReader reader)
    {
        return AbstractParser.GetStringInterned(ref reader, _internDelegate);
    }

    /// <summary>Decodes a token with explicit JSON budgets and this instance's independent retention budgets.</summary>
    public string? GetStringInterned(ref Utf8JsonReader reader, JsonReadLimits limits)
        => AbstractParser.GetStringInterned(ref reader, _internDelegate, limits);
}

/// <summary>A consistent snapshot of retained entry count and UTF-16 content length.</summary>
public readonly record struct StringInternerStatistics(int EntryCount, long RetainedChars);
