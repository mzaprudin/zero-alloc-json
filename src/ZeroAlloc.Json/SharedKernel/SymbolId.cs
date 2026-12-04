#pragma warning disable MA0048

using System.Runtime.CompilerServices;
using System.Buffers;
using GapSonar.Core.Shared.Infrastructure.Serialization;

namespace GapSonar.Core.Shared;

public readonly record struct SymbolKey(string Base, string Quote)
{
    // Кэшируем хэш один раз при создании ключа
    public ulong Hash { get; } = ComputeFastHash(Base, Quote);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ulong ComputeFastHash(string a, string b)
    {
        ulong hash = 0xcbf29ce484222325; // FNV-1a offset
        const ulong prime = 0x100000001b3;

        ReadOnlySpan<char> spanA = a.AsSpan();
        for (int i = 0; i < spanA.Length; i++)
            hash = (hash ^ spanA[i]) * prime;

        hash = (hash ^ '-') * prime;

        ReadOnlySpan<char> spanB = b.AsSpan();
        for (int i = 0; i < spanB.Length; i++)
            hash = (hash ^ spanB[i]) * prime;

        return hash;
    }

    public override string ToString()
        => ToString(JsonReadLimits.Default);

    /// <summary>Formats bounded Base/Quote parts; construction, hashing and caller-owned strings are unchanged.</summary>
    public string ToString(JsonReadLimits limits)
    {
        ArgumentNullException.ThrowIfNull(limits);
        if (Base is null || Quote is null) return "Unknown";

        int length = SymbolFormatting.GetLength(Base.Length, Quote.Length, 0, limits);
        char[]? rental = null;
        Span<char> buffer = length <= SymbolFormatting.StackCharacters
            ? stackalloc char[SymbolFormatting.StackCharacters]
            : (rental = ArrayPool<char>.Shared.Rent(length));
        try
        {
            SymbolFormatting.Copy(Base, Quote, null, buffer);
            return global::GapSonar.Core.Shared.Shared.GlobalInternDelegate(buffer[..length]);
        }
        finally { if (rental is not null) ArrayPool<char>.Shared.Return(rental); }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public override int GetHashCode()
    {
        // Use the precomputed hash for O(1) dictionary lookups
        return (int)Hash;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool Equals(SymbolKey other)
    {
        // Fast fail/success based on hash first
        if (Hash != other.Hash) return false;

        // Full check to avoid collisions
        return string.Equals(Base, other.Base, StringComparison.Ordinal)
            && string.Equals(Quote, other.Quote, StringComparison.Ordinal);
    }
}

/// <summary>
/// Structured symbol identifier representing a trading pair
/// Provides both native (exchange-specific) and normalized representations
/// </summary>
public readonly record struct SymbolId(
    ExchangeId ExchangeId,
    SymbolKey Key,
    SymbolType Type,
    string NativeSymbol
)
{
    public static readonly SymbolId Default = new(ExchangeId.Unknown, default, SymbolType.Spot, string.Empty);

    public ulong Hash { get; } = ComputeFastHash(Key.Hash, ExchangeId);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ulong ComputeFastHash(ulong hash, ExchangeId id)
    {
        const ulong prime = 0x100000001b3;
        hash = (hash ^ (byte)id) * prime;
        return hash;
    }

    // Строку создаём только когда нужно
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public string GetNormalized(Func<ReadOnlySpan<char>, string> intern)
        => GetNormalized(intern, JsonReadLimits.Default);

    /// <summary>Normalizes bounded Base/Quote parts; NativeSymbol remains caller-owned and is not formatted.</summary>
    public string GetNormalized(Func<ReadOnlySpan<char>, string> intern, JsonReadLimits limits)
    {
        ArgumentNullException.ThrowIfNull(limits);
        if (Key.Base is null || Key.Quote is null) return "Unknown";
        return Format(null, intern, limits);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public string GetFullSymbol(Func<ReadOnlySpan<char>, string> intern)
        => GetFullSymbol(intern, JsonReadLimits.Default);

    /// <summary>Formats bounded parts with the type suffix, preserving the caller's limits for Spot.</summary>
    public string GetFullSymbol(Func<ReadOnlySpan<char>, string> intern, JsonReadLimits limits)
    {
        ArgumentNullException.ThrowIfNull(limits);
        if (Key.Base is null || Key.Quote is null) return "Unknown";

        if (Type == SymbolType.Spot)
            return GetNormalized(intern, limits);
        SymbolFormatting.GetLength(Key.Base.Length, Key.Quote.Length, 0, limits);
        return Format(GetTypeString(Type), intern, limits);
    }

    private string Format(string? suffix, Func<ReadOnlySpan<char>, string> intern, JsonReadLimits limits)
    {
        int length = SymbolFormatting.GetLength(Key.Base.Length, Key.Quote.Length, suffix?.Length ?? 0, limits);
        char[]? rental = null;
        Span<char> buffer = length <= SymbolFormatting.StackCharacters
            ? stackalloc char[SymbolFormatting.StackCharacters]
            : (rental = ArrayPool<char>.Shared.Rent(length));
        try
        {
            SymbolFormatting.Copy(Key.Base, Key.Quote, suffix, buffer);
            return intern(buffer[..length]);
        }
        finally { if (rental is not null) ArrayPool<char>.Shared.Return(rental); }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static string GetTypeString(SymbolType type) => type switch
    {
        SymbolType.Spot => nameof(SymbolType.Spot),
        SymbolType.LinearPerpetual => nameof(SymbolType.LinearPerpetual),
        SymbolType.InversePerpetual => nameof(SymbolType.InversePerpetual),
        SymbolType.LinearFuture => nameof(SymbolType.LinearFuture),
        SymbolType.InverseFuture => nameof(SymbolType.InverseFuture),
        SymbolType.Option => nameof(SymbolType.Option),
        _ => type.ToString()
    };

    // public override string ToString() => Type == SymbolType.Spot ? Normalized : string.Intern($"{Normalized}-{Type}");
}

/// <summary>Formatting-only guards; positional record constructors and hash computation retain their API.</summary>
internal static class SymbolFormatting
{
    internal const int StackCharacters = JsonReadLimits.StackBufferBytes / sizeof(char);

    internal static int GetLength(int baseLength, int quoteLength, int suffixLength, JsonReadLimits limits)
    {
        if (baseLength < 0 || baseLength > limits.MaxSymbolPartChars) throw new ArgumentOutOfRangeException(nameof(SymbolKey.Base));
        if (quoteLength < 0 || quoteLength > limits.MaxSymbolPartChars) throw new ArgumentOutOfRangeException(nameof(SymbolKey.Quote));
        if (suffixLength < 0) throw new ArgumentOutOfRangeException(nameof(suffixLength));
        long length = (long)baseLength + 1 + quoteLength + (suffixLength == 0 ? 0L : 1L + suffixLength);
        if (length > int.MaxValue) throw new ArgumentOutOfRangeException(nameof(baseLength), "Combined symbol length exceeds a buffer length.");
        return checked((int)length);
    }

    internal static void Copy(string baseAsset, string quoteAsset, string? suffix, Span<char> output)
    {
        baseAsset.AsSpan().CopyTo(output);
        output[baseAsset.Length] = '-';
        quoteAsset.AsSpan().CopyTo(output[(baseAsset.Length + 1)..]);
        if (string.IsNullOrEmpty(suffix)) return;
        int position = checked(baseAsset.Length + 1 + quoteAsset.Length);
        output[position] = '-';
        suffix.AsSpan().CopyTo(output[(position + 1)..]);
    }
}
