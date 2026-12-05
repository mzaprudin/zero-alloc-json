#pragma warning disable MA0048

using System.Runtime.CompilerServices;
using System.Buffers;
using System.Buffers.Text;
using System.Text;

namespace GapSonar.Core.Shared.Infrastructure.Serialization;

/// <summary>
/// Helper methods for fixed-size string operations.
/// Provides common functionality for all FixedString types.
/// </summary>
public static class FixedStringHelpers
{
    /// <summary>
    /// Computes FNV-1a hash for a span of bytes.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int ComputeHashCode(ReadOnlySpan<byte> span)
    {
        uint hash = 2166136261;
        foreach (var b in span)
            hash = (hash ^ b) * 16777619;
        return (int)hash;
    }

    /// <summary>
    /// Compares two spans for equality.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool Equals(ReadOnlySpan<byte> left, ReadOnlySpan<byte> right)
    {
        if (left.Length != right.Length)
            return false;
        return left.SequenceEqual(right);
    }

    /// <summary>
    /// Validates the complete UTF-8 input and copies a prefix ending at a Unicode scalar boundary.
    /// Returns the actual length copied.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int CopyWithTruncation(ReadOnlySpan<byte> source, Span<byte> destination)
    {
        if (!IsValidUtf8(source)) throw new ArgumentException("Input must be valid UTF-8.", nameof(source));
        int length = Math.Min(source.Length, destination.Length);
        if (length < source.Length)
            while (length > 0 && (source[length] & 0xC0) == 0x80) length--;
        source[..length].CopyTo(destination);
        return length;
    }

    /// <summary>Validates full UTF-16 input and encodes the largest scalar-aligned prefix that fits.</summary>
    internal static int CopyWithTruncation(ReadOnlySpan<char> source, Span<byte> destination)
    {
        if (!TryGetUtf16Prefix(source, destination.Length, out int chars, out int bytes))
            throw new ArgumentException("Input must be valid UTF-16.", nameof(source));
        Encoding.UTF8.GetBytes(source[..chars], destination);
        return bytes;
    }

    /// <summary>Validates the entire byte sequence without replacement characters or allocation.</summary>
    internal static bool IsValidUtf8(ReadOnlySpan<byte> source)
    {
        int offset = 0;
        while (offset < source.Length)
        {
            if (source[offset] < 0x80) { offset++; continue; }
            if (Rune.DecodeFromUtf8(source[offset..], out _, out int consumed) != OperationStatus.Done) return false;
            offset += consumed;
        }
        return true;
    }

    /// <summary>Failure writes no destination bytes.</summary>
    internal static bool TryCopy(ReadOnlySpan<byte> source, Span<byte> destination, out int length)
    {
        length = 0;
        if (source.Length > destination.Length || !IsValidUtf8(source)) return false;
        source.CopyTo(destination);
        length = source.Length;
        return true;
    }

    /// <summary>Failure writes no destination bytes; null strings reach this method as an empty span.</summary>
    internal static bool TryCopy(ReadOnlySpan<char> source, Span<byte> destination, out int length)
    {
        length = 0;
        if (!TryGetUtf16Prefix(source, destination.Length, out int chars, out int bytes) || chars != source.Length) return false;
        Encoding.UTF8.GetBytes(source, destination);
        length = bytes;
        return true;
    }

    private static bool TryGetUtf16Prefix(ReadOnlySpan<char> source, int capacity, out int prefixChars, out int prefixBytes)
    {
        prefixChars = 0;
        prefixBytes = 0;
        bool fits = true;
        int offset = 0;
        while (offset < source.Length)
        {
            if (Rune.DecodeFromUtf16(source[offset..], out Rune scalar, out int consumed) != OperationStatus.Done) return false;
            offset += consumed;
            if (fits && (long)prefixBytes + scalar.Utf8SequenceLength <= capacity)
            {
                prefixChars = offset;
                prefixBytes += scalar.Utf8SequenceLength;
            }
            else fits = false;
        }
        return true;
    }

    /// <summary>Parses one complete long value; failure returns the default result.</summary>
    internal static bool TryParseLong(ReadOnlySpan<byte> source, out long result)
    {
        if (Utf8Parser.TryParse(source, out result, out int consumed) && consumed == source.Length) return true;
        result = default;
        return false;
    }

    /// <summary>Parses one complete finite double value; failure returns the default result.</summary>
    internal static bool TryParseDouble(ReadOnlySpan<byte> source, out double result)
    {
        if (Utf8Parser.TryParse(source, out result, out int consumed) && consumed == source.Length && double.IsFinite(result)) return true;
        result = default;
        return false;
    }

    /// <summary>
    /// Clears a buffer by setting first byte to zero.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void Clear(Span<byte> buffer)
    {
        if (buffer.Length > 0)
            buffer[0] = 0;
    }

}
