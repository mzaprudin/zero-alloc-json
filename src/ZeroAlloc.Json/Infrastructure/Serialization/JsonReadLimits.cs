using System.Text.Json;

namespace GapSonar.Core.Shared.Infrastructure.Serialization;

/// <summary>Immutable resource budgets for JSON population and related decoding helpers.</summary>
public sealed class JsonReadLimits
{
    internal const int StackBufferBytes = 256;
    internal const int MaximumDepth = 1024;

    /// <summary>Finite defaults covering the retained fixtures with explicit headroom.</summary>
    public static JsonReadLimits Default { get; } = new();

    /// <summary>Creates budgets. Depth is 1..1024; all other budgets must be positive.</summary>
    public JsonReadLimits(long maxMessageBytes = 4 * 1024 * 1024, int maxTokenBytes = 4096,
        int maxDepth = 32, int maxCollectionElements = 4096, int maxSymbolPartChars = 256)
    {
        if (maxMessageBytes <= 0) throw new ArgumentOutOfRangeException(nameof(maxMessageBytes));
        if (maxTokenBytes <= 0) throw new ArgumentOutOfRangeException(nameof(maxTokenBytes));
        if (maxDepth <= 0 || maxDepth > MaximumDepth) throw new ArgumentOutOfRangeException(nameof(maxDepth));
        if (maxCollectionElements <= 0) throw new ArgumentOutOfRangeException(nameof(maxCollectionElements));
        if (maxSymbolPartChars <= 0) throw new ArgumentOutOfRangeException(nameof(maxSymbolPartChars));
        MaxMessageBytes = maxMessageBytes;
        MaxTokenBytes = maxTokenBytes;
        MaxDepth = maxDepth;
        MaxCollectionElements = maxCollectionElements;
        MaxSymbolPartChars = maxSymbolPartChars;
    }

    /// <summary>Maximum UTF-8 bytes in the supplied message, or consumed by one external-reader value.</summary>
    public long MaxMessageBytes { get; }
    /// <summary>Maximum raw token bytes, including property names but excluding string quotes.</summary>
    public int MaxTokenBytes { get; }
    /// <summary>Maximum relative container depth; a root object or array has depth one.</summary>
    public int MaxDepth { get; }
    /// <summary>Maximum direct elements in each JSON array, including arrays in unknown members.</summary>
    public int MaxCollectionElements { get; }
    /// <summary>Maximum UTF-16 characters in each Base/Quote symbol part used during normalization.</summary>
    public int MaxSymbolPartChars { get; }

    internal void CheckMessageLength(long length)
    {
        if (length < 0 || length > MaxMessageBytes) throw new JsonException("JSON message exceeds its byte budget.");
    }

    internal int CheckTokenLength(long length)
    {
        if (length > MaxTokenBytes) throw new JsonException("JSON token exceeds its raw byte budget.");
        return CheckedLength(length);
    }

    internal static int CheckedLength(long length)
    {
        if (length < 0 || length > int.MaxValue) throw new JsonException("JSON token length cannot be represented by a buffer length.");
        return checked((int)length);
    }

    /// <summary>Checks the existing FastList doubling rule before parser-driven growth.</summary>
    internal static int CheckedGrowthCapacity(int capacity)
    {
        if (capacity < 0) throw new JsonException("Collection capacity cannot be negative.");
        return CheckedLength(capacity == 0 ? 4 : (long)capacity * 2);
    }
}
