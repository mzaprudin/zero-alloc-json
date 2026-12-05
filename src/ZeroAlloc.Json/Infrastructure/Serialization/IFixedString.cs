#pragma warning disable MA0048

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;

namespace GapSonar.Core.Shared.Infrastructure.Serialization;

/// <summary>
/// Interface for fixed-size string structures using inline arrays.
/// Keeps byte-consuming operations within the owner lifetime; concrete types expose explicitly borrowed views.
/// </summary>
public interface IFixedString
{
    /// <summary>
    /// Maximum capacity in bytes.
    /// </summary>
    static abstract int Capacity { get; }

    /// <summary>Copies the valid bytes to caller-owned storage without returning a borrowed view.</summary>
    void CopyTo(Span<byte> destination);

    /// <summary>Writes the valid bytes as one JSON string value while the owner is alive.</summary>
    void WriteJsonValue(Utf8JsonWriter writer);

    /// <summary>Writes a named JSON string property while the owner is alive.</summary>
    void WriteJsonProperty(Utf8JsonWriter writer, ReadOnlySpan<byte> propertyName);

    /// <summary>Passes the valid bytes synchronously to a header collector.</summary>
    void WriteHeader(IHeaderCollector collector, string name);

    /// <summary>
    /// Returns true if the string is empty.
    /// </summary>
    bool IsEmpty { get; }

    /// <summary>
    /// Returns the length of the string.
    /// </summary>
    int Length { get; }


    /// <summary>
    /// Sets the string from UTF-8 bytes.
    /// Validates the full input, then truncates at a Unicode scalar boundary if needed.
    /// </summary>
    void Set(ReadOnlySpan<byte> utf8);

    /// <summary>
    /// Sets the string from UTF-8 bytes.
    /// Validates the full input, then truncates at a Unicode scalar boundary if needed.
    /// </summary>
    void Set(string value);

    /// <summary>
    /// Manually sets the length of valid data in the buffer.
    /// </summary>
    void SetLength(int length);

    /// <summary>Copies valid UTF-8 only when it fits; failure preserves the previous value.</summary>
    bool TrySet(ReadOnlySpan<byte> utf8);

    /// <summary>Copies valid UTF-16 only when its UTF-8 encoding fits; null means empty, as with Set.</summary>
    bool TrySet(string value);

    /// <summary>
    /// Clears the string.
    /// </summary>
    void Clear();

    /// <summary>
    /// Returns the string representation.
    /// Note: This allocates - use only for logging/debugging.
    /// </summary>
    string ToString();

    /// <summary>
    /// Tries to parse the string as a long.
    /// </summary>
    bool TryParseLong(out long result);

    /// <summary>
    /// Tries to parse the string as a double.
    /// </summary>
    bool TryParseDouble(out double result);
}

/// <summary>
/// Constants for fixed string size limits.
/// </summary>
public static class FixedStringSizes
{
    public const int Size8 = 8;
    public const int Size16 = 16;
    public const int Size32 = 32;
    public const int Size64 = 64;
    public const int Size128 = 128;
}

[InlineArray(FixedStringSizes.Size8)] internal struct FixedString8Buffer { private byte _element0; }
[InlineArray(FixedStringSizes.Size16)] internal struct FixedString16Buffer { private byte _element0; }
[InlineArray(FixedStringSizes.Size32)] internal struct FixedString32Buffer { private byte _element0; }
[InlineArray(FixedStringSizes.Size64)] internal struct FixedString64Buffer { private byte _element0; }
[InlineArray(FixedStringSizes.Size128)] internal struct FixedString128Buffer { private byte _element0; }

[StructLayout(LayoutKind.Auto)]
public struct FixedString8 : IFixedString, IEquatable<FixedString8>
{
    private FixedString8Buffer _data;
    private byte _length;

    public FixedString8(string value) => Set(value);
    public FixedString8(ReadOnlySpan<byte> utf8) => Set(utf8);

    public static int Capacity => FixedStringSizes.Size8;
    /// <summary>Returns a writable view whose lifetime is bounded by the mutable owner reference.</summary>
    public static Span<byte> AsSpan(ref FixedString8 value) => value._data[..value._length];
    /// <summary>Returns a read-only view whose lifetime is bounded by the owner reference.</summary>
    public static ReadOnlySpan<byte> AsReadOnlySpan(in FixedString8 value) => value._data[..value._length];
    /// <summary>Returns the full writable buffer; publish its valid length with SetLength after writing.</summary>
    public static Span<byte> AsRawSpan(ref FixedString8 value) => value._data;

    /// <inheritdoc />
    public readonly void CopyTo(Span<byte> destination) => _data[.._length].CopyTo(destination);
    /// <inheritdoc />
    public readonly void WriteJsonValue(Utf8JsonWriter writer) => writer.WriteStringValue(_data[.._length]);
    /// <inheritdoc />
    public readonly void WriteJsonProperty(Utf8JsonWriter writer, ReadOnlySpan<byte> propertyName) => writer.WriteString(propertyName, _data[.._length]);
    /// <inheritdoc />
    public readonly void WriteHeader(IHeaderCollector collector, string name) => collector.AddHeader(name, _data[.._length]);
    public readonly bool IsEmpty => _length == 0;
    public readonly int Length => _length;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Set(ReadOnlySpan<byte> utf8)
    {
        _length = (byte)FixedStringHelpers.CopyWithTruncation(utf8, _data);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Set(string value)
    {
        _length = (byte)FixedStringHelpers.CopyWithTruncation(value.AsSpan(), _data);
    }

    /// <summary>Publishes a valid length; rejects values outside the inline buffer without changing the owner.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void SetLength(int length)
    {
        if ((uint)length > (uint)Capacity) throw new ArgumentOutOfRangeException(nameof(length));
        if (!FixedStringHelpers.IsValidUtf8(_data[..length])) throw new ArgumentException("The published prefix must be valid UTF-8.", nameof(length));
        _length = (byte)length;
    }
    /// <inheritdoc />
    public bool TrySet(ReadOnlySpan<byte> utf8)
    {
        if (!FixedStringHelpers.TryCopy(utf8, _data, out int length)) return false;
        _length = (byte)length;
        return true;
    }

    /// <inheritdoc />
    public bool TrySet(string value)
    {
        if (!FixedStringHelpers.TryCopy(value.AsSpan(), _data, out int length)) return false;
        _length = (byte)length;
        return true;
    }

    public void Clear() { _length = 0; _data[0] = 0; }
    public override readonly string ToString() => Encoding.UTF8.GetString(_data[.._length]);
    public readonly bool TryParseLong(out long res) => FixedStringHelpers.TryParseLong(_data[.._length], out res);
    public readonly bool TryParseDouble(out double res) => FixedStringHelpers.TryParseDouble(_data[.._length], out res);
    public readonly bool Equals(FixedString8 other) => FixedStringHelpers.Equals(_data[.._length], other._data[..other._length]);
    public override readonly bool Equals(object? obj) => obj is FixedString8 other && Equals(other);
    public override readonly int GetHashCode() => FixedStringHelpers.ComputeHashCode(_data[.._length]);
    public static bool operator ==(FixedString8 left, FixedString8 right) => left.Equals(right);
    public static bool operator !=(FixedString8 left, FixedString8 right) => !left.Equals(right);
    public static implicit operator FixedString8(string s) => new(s);
}

/// <summary>
/// Zero-allocation fixed-size string (16 bytes max).
/// For short identifiers.
/// </summary>
[StructLayout(LayoutKind.Auto)]
public struct FixedString16 : IFixedString, IEquatable<FixedString16>
{
    private FixedString16Buffer _data;
    private byte _length;

    public FixedString16(string value) => Set(value);
    public FixedString16(ReadOnlySpan<byte> utf8) => Set(utf8);

    public static int Capacity => FixedStringSizes.Size16;
    /// <summary>Returns a writable view whose lifetime is bounded by the mutable owner reference.</summary>
    public static Span<byte> AsSpan(ref FixedString16 value) => value._data[..value._length];
    /// <summary>Returns a read-only view whose lifetime is bounded by the owner reference.</summary>
    public static ReadOnlySpan<byte> AsReadOnlySpan(in FixedString16 value) => value._data[..value._length];
    /// <summary>Returns the full writable buffer; publish its valid length with SetLength after writing.</summary>
    public static Span<byte> AsRawSpan(ref FixedString16 value) => value._data;

    /// <inheritdoc />
    public readonly void CopyTo(Span<byte> destination) => _data[.._length].CopyTo(destination);
    /// <inheritdoc />
    public readonly void WriteJsonValue(Utf8JsonWriter writer) => writer.WriteStringValue(_data[.._length]);
    /// <inheritdoc />
    public readonly void WriteJsonProperty(Utf8JsonWriter writer, ReadOnlySpan<byte> propertyName) => writer.WriteString(propertyName, _data[.._length]);
    /// <inheritdoc />
    public readonly void WriteHeader(IHeaderCollector collector, string name) => collector.AddHeader(name, _data[.._length]);
    public readonly bool IsEmpty => _length == 0;
    public readonly int Length => _length;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Set(ReadOnlySpan<byte> utf8)
    {
        _length = (byte)FixedStringHelpers.CopyWithTruncation(utf8, _data);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Set(string value)
    {
        _length = (byte)FixedStringHelpers.CopyWithTruncation(value.AsSpan(), _data);
    }

    /// <summary>Publishes a valid length; rejects values outside the inline buffer without changing the owner.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void SetLength(int length)
    {
        if ((uint)length > (uint)Capacity) throw new ArgumentOutOfRangeException(nameof(length));
        if (!FixedStringHelpers.IsValidUtf8(_data[..length])) throw new ArgumentException("The published prefix must be valid UTF-8.", nameof(length));
        _length = (byte)length;
    }
    /// <inheritdoc />
    public bool TrySet(ReadOnlySpan<byte> utf8)
    {
        if (!FixedStringHelpers.TryCopy(utf8, _data, out int length)) return false;
        _length = (byte)length;
        return true;
    }

    /// <inheritdoc />
    public bool TrySet(string value)
    {
        if (!FixedStringHelpers.TryCopy(value.AsSpan(), _data, out int length)) return false;
        _length = (byte)length;
        return true;
    }

    public void Clear() { _length = 0; _data[0] = 0; }
    public override readonly string ToString() => Encoding.UTF8.GetString(_data[.._length]);
    public readonly bool TryParseLong(out long res) => FixedStringHelpers.TryParseLong(_data[.._length], out res);
    public readonly bool TryParseDouble(out double res) => FixedStringHelpers.TryParseDouble(_data[.._length], out res);
    public readonly bool Equals(FixedString16 other) => FixedStringHelpers.Equals(_data[.._length], other._data[..other._length]);
    public override readonly bool Equals(object? obj) => obj is FixedString16 other && Equals(other);
    public override readonly int GetHashCode() => FixedStringHelpers.ComputeHashCode(_data[.._length]);
    public static bool operator ==(FixedString16 left, FixedString16 right) => left.Equals(right);
    public static bool operator !=(FixedString16 left, FixedString16 right) => !left.Equals(right);
    public static implicit operator FixedString16(string s) => new(s);
}

[StructLayout(LayoutKind.Auto)]
public struct FixedString32 : IFixedString, IEquatable<FixedString32>
{
    private FixedString32Buffer _data;
    private byte _length;

    public FixedString32(string value) => Set(value);
    public FixedString32(ReadOnlySpan<byte> utf8) => Set(utf8);

    public static int Capacity => FixedStringSizes.Size32;
    /// <summary>Returns a writable view whose lifetime is bounded by the mutable owner reference.</summary>
    public static Span<byte> AsSpan(ref FixedString32 value) => value._data[..value._length];
    /// <summary>Returns a read-only view whose lifetime is bounded by the owner reference.</summary>
    public static ReadOnlySpan<byte> AsReadOnlySpan(in FixedString32 value) => value._data[..value._length];
    /// <summary>Returns the full writable buffer; publish its valid length with SetLength after writing.</summary>
    public static Span<byte> AsRawSpan(ref FixedString32 value) => value._data;

    /// <inheritdoc />
    public readonly void CopyTo(Span<byte> destination) => _data[.._length].CopyTo(destination);
    /// <inheritdoc />
    public readonly void WriteJsonValue(Utf8JsonWriter writer) => writer.WriteStringValue(_data[.._length]);
    /// <inheritdoc />
    public readonly void WriteJsonProperty(Utf8JsonWriter writer, ReadOnlySpan<byte> propertyName) => writer.WriteString(propertyName, _data[.._length]);
    /// <inheritdoc />
    public readonly void WriteHeader(IHeaderCollector collector, string name) => collector.AddHeader(name, _data[.._length]);
    public readonly bool IsEmpty => _length == 0;
    public readonly int Length => _length;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Set(ReadOnlySpan<byte> utf8)
    {
        _length = (byte)FixedStringHelpers.CopyWithTruncation(utf8, _data);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Set(string value)
    {
        _length = (byte)FixedStringHelpers.CopyWithTruncation(value.AsSpan(), _data);
    }

    /// <summary>Publishes a valid length; rejects values outside the inline buffer without changing the owner.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void SetLength(int length)
    {
        if ((uint)length > (uint)Capacity) throw new ArgumentOutOfRangeException(nameof(length));
        if (!FixedStringHelpers.IsValidUtf8(_data[..length])) throw new ArgumentException("The published prefix must be valid UTF-8.", nameof(length));
        _length = (byte)length;
    }
    /// <inheritdoc />
    public bool TrySet(ReadOnlySpan<byte> utf8)
    {
        if (!FixedStringHelpers.TryCopy(utf8, _data, out int length)) return false;
        _length = (byte)length;
        return true;
    }

    /// <inheritdoc />
    public bool TrySet(string value)
    {
        if (!FixedStringHelpers.TryCopy(value.AsSpan(), _data, out int length)) return false;
        _length = (byte)length;
        return true;
    }

    public void Clear() { _length = 0; _data[0] = 0; }
    public override readonly string ToString() => Encoding.UTF8.GetString(_data[.._length]);
    public readonly bool TryParseLong(out long res) => FixedStringHelpers.TryParseLong(_data[.._length], out res);
    public readonly bool TryParseDouble(out double res) => FixedStringHelpers.TryParseDouble(_data[.._length], out res);
    public readonly bool Equals(FixedString32 other) => FixedStringHelpers.Equals(_data[.._length], other._data[..other._length]);
    public override readonly bool Equals(object? obj) => obj is FixedString32 other && Equals(other);
    public override readonly int GetHashCode() => FixedStringHelpers.ComputeHashCode(_data[.._length]);
    public static bool operator ==(FixedString32 left, FixedString32 right) => left.Equals(right);
    public static bool operator !=(FixedString32 left, FixedString32 right) => !left.Equals(right);
    public static implicit operator FixedString32(string s) => new(s);
}

[StructLayout(LayoutKind.Auto)]
public struct FixedString64 : IFixedString, IEquatable<FixedString64>
{
    private FixedString64Buffer _data;
    private byte _length;

    public FixedString64(string value) => Set(value);
    public FixedString64(ReadOnlySpan<byte> utf8) => Set(utf8);

    public static int Capacity => FixedStringSizes.Size64;
    /// <summary>Returns a writable view whose lifetime is bounded by the mutable owner reference.</summary>
    public static Span<byte> AsSpan(ref FixedString64 value) => value._data[..value._length];
    /// <summary>Returns a read-only view whose lifetime is bounded by the owner reference.</summary>
    public static ReadOnlySpan<byte> AsReadOnlySpan(in FixedString64 value) => value._data[..value._length];
    /// <summary>Returns the full writable buffer; publish its valid length with SetLength after writing.</summary>
    public static Span<byte> AsRawSpan(ref FixedString64 value) => value._data;

    /// <inheritdoc />
    public readonly void CopyTo(Span<byte> destination) => _data[.._length].CopyTo(destination);
    /// <inheritdoc />
    public readonly void WriteJsonValue(Utf8JsonWriter writer) => writer.WriteStringValue(_data[.._length]);
    /// <inheritdoc />
    public readonly void WriteJsonProperty(Utf8JsonWriter writer, ReadOnlySpan<byte> propertyName) => writer.WriteString(propertyName, _data[.._length]);
    /// <inheritdoc />
    public readonly void WriteHeader(IHeaderCollector collector, string name) => collector.AddHeader(name, _data[.._length]);
    public readonly bool IsEmpty => _length == 0;
    public readonly int Length => _length;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Set(ReadOnlySpan<byte> utf8)
    {
        _length = (byte)FixedStringHelpers.CopyWithTruncation(utf8, _data);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Set(string value)
    {
        _length = (byte)FixedStringHelpers.CopyWithTruncation(value.AsSpan(), _data);
    }

    /// <summary>Publishes a valid length; rejects values outside the inline buffer without changing the owner.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void SetLength(int length)
    {
        if ((uint)length > (uint)Capacity) throw new ArgumentOutOfRangeException(nameof(length));
        if (!FixedStringHelpers.IsValidUtf8(_data[..length])) throw new ArgumentException("The published prefix must be valid UTF-8.", nameof(length));
        _length = (byte)length;
    }
    /// <inheritdoc />
    public bool TrySet(ReadOnlySpan<byte> utf8)
    {
        if (!FixedStringHelpers.TryCopy(utf8, _data, out int length)) return false;
        _length = (byte)length;
        return true;
    }

    /// <inheritdoc />
    public bool TrySet(string value)
    {
        if (!FixedStringHelpers.TryCopy(value.AsSpan(), _data, out int length)) return false;
        _length = (byte)length;
        return true;
    }

    public void Clear() { _length = 0; _data[0] = 0; }
    public override readonly string ToString() => Encoding.UTF8.GetString(_data[.._length]);
    public readonly bool TryParseLong(out long res) => FixedStringHelpers.TryParseLong(_data[.._length], out res);
    public readonly bool TryParseDouble(out double res) => FixedStringHelpers.TryParseDouble(_data[.._length], out res);
    public readonly bool Equals(FixedString64 other) => FixedStringHelpers.Equals(_data[.._length], other._data[..other._length]);
    public override readonly bool Equals(object? obj) => obj is FixedString64 other && Equals(other);
    public override readonly int GetHashCode() => FixedStringHelpers.ComputeHashCode(_data[.._length]);
    public static bool operator ==(FixedString64 left, FixedString64 right) => left.Equals(right);
    public static bool operator !=(FixedString64 left, FixedString64 right) => !left.Equals(right);
    public static implicit operator FixedString64(string s) => new(s);
}

[StructLayout(LayoutKind.Auto)]
public struct FixedString128 : IFixedString, IEquatable<FixedString128>
{
    private FixedString128Buffer _data;
    private byte _length;

    public FixedString128(string value) => Set(value);
    public FixedString128(ReadOnlySpan<byte> utf8) => Set(utf8);

    public static int Capacity => FixedStringSizes.Size128;
    /// <summary>Returns a writable view whose lifetime is bounded by the mutable owner reference.</summary>
    public static Span<byte> AsSpan(ref FixedString128 value) => value._data[..value._length];
    /// <summary>Returns a read-only view whose lifetime is bounded by the owner reference.</summary>
    public static ReadOnlySpan<byte> AsReadOnlySpan(in FixedString128 value) => value._data[..value._length];
    /// <summary>Returns the full writable buffer; publish its valid length with SetLength after writing.</summary>
    public static Span<byte> AsRawSpan(ref FixedString128 value) => value._data;

    /// <inheritdoc />
    public readonly void CopyTo(Span<byte> destination) => _data[.._length].CopyTo(destination);
    /// <inheritdoc />
    public readonly void WriteJsonValue(Utf8JsonWriter writer) => writer.WriteStringValue(_data[.._length]);
    /// <inheritdoc />
    public readonly void WriteJsonProperty(Utf8JsonWriter writer, ReadOnlySpan<byte> propertyName) => writer.WriteString(propertyName, _data[.._length]);
    /// <inheritdoc />
    public readonly void WriteHeader(IHeaderCollector collector, string name) => collector.AddHeader(name, _data[.._length]);
    public readonly bool IsEmpty => _length == 0;
    public readonly int Length => _length;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Set(ReadOnlySpan<byte> utf8)
    {
        _length = (byte)FixedStringHelpers.CopyWithTruncation(utf8, _data);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Set(string value)
    {
        _length = (byte)FixedStringHelpers.CopyWithTruncation(value.AsSpan(), _data);
    }

    /// <summary>Publishes a valid length; rejects values outside the inline buffer without changing the owner.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void SetLength(int length)
    {
        if ((uint)length > (uint)Capacity) throw new ArgumentOutOfRangeException(nameof(length));
        if (!FixedStringHelpers.IsValidUtf8(_data[..length])) throw new ArgumentException("The published prefix must be valid UTF-8.", nameof(length));
        _length = (byte)length;
    }
    /// <inheritdoc />
    public bool TrySet(ReadOnlySpan<byte> utf8)
    {
        if (!FixedStringHelpers.TryCopy(utf8, _data, out int length)) return false;
        _length = (byte)length;
        return true;
    }

    /// <inheritdoc />
    public bool TrySet(string value)
    {
        if (!FixedStringHelpers.TryCopy(value.AsSpan(), _data, out int length)) return false;
        _length = (byte)length;
        return true;
    }

    public void Clear() { _length = 0; _data[0] = 0; }
    public override readonly string ToString() => Encoding.UTF8.GetString(_data[.._length]);
    public readonly bool TryParseLong(out long res) => FixedStringHelpers.TryParseLong(_data[.._length], out res);
    public readonly bool TryParseDouble(out double res) => FixedStringHelpers.TryParseDouble(_data[.._length], out res);
    public readonly bool Equals(FixedString128 other) => FixedStringHelpers.Equals(_data[.._length], other._data[..other._length]);
    public override readonly bool Equals(object? obj) => obj is FixedString128 other && Equals(other);
    public override readonly int GetHashCode() => FixedStringHelpers.ComputeHashCode(_data[.._length]);
    public static bool operator ==(FixedString128 left, FixedString128 right) => left.Equals(right);
    public static bool operator !=(FixedString128 left, FixedString128 right) => !left.Equals(right);
    public static implicit operator FixedString128(string s) => new(s);
}
