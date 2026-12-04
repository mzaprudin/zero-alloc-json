using System.Buffers;
using System.Buffers.Text;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace GapSonar.Core.Shared.Infrastructure.Serialization;

/// <summary>Prepared enum operations shared by properties and collection elements.</summary>
internal static class EnumCodec<TEnum> where TEnum : struct, Enum
{
    private const int StackBufferBytes = 256;
    private static readonly bool Unsigned;
    private static readonly Func<long, TEnum>? FromSigned;
    private static readonly Func<ulong, TEnum>? FromUnsigned;
    private static readonly Action<Utf8JsonWriter, TEnum> WriteNumber;
    private static readonly Dictionary<TEnum, byte[]> Names = new();
    private static readonly (byte[] Name, TEnum Value)[] ReadNames;

    static EnumCodec()
    {
        Type underlying = Enum.GetUnderlyingType(typeof(TEnum));
        Unsigned = underlying == typeof(byte) || underlying == typeof(ushort) ||
                   underlying == typeof(uint) || underlying == typeof(ulong);
        Type wideType = Unsigned ? typeof(ulong) : typeof(long);
        var number = Expression.Parameter(wideType, "number");
        // Check the actual underlying range before constructing the enum. Expressions
        // emit numeric conversions; no boxed values or reinterpreted references are used.
        var convert = Expression.Convert(Expression.ConvertChecked(number, underlying), typeof(TEnum));
        if (Unsigned) FromUnsigned = Expression.Lambda<Func<ulong, TEnum>>(convert, number).Compile();
        else FromSigned = Expression.Lambda<Func<long, TEnum>>(convert, number).Compile();

        var writer = Expression.Parameter(typeof(Utf8JsonWriter), "writer");
        var value = Expression.Parameter(typeof(TEnum), "value");
        var write = typeof(Utf8JsonWriter).GetMethod(nameof(Utf8JsonWriter.WriteNumberValue), [wideType])!;
        WriteNumber = Expression.Lambda<Action<Utf8JsonWriter, TEnum>>(
            Expression.Call(writer, write, Expression.Convert(Expression.Convert(value, underlying), wideType)), writer, value).Compile();

        // Sorting CLR field names gives aliases a stable canonical name, independent
        // of Enum.GetValues sorting and Enum.ToString's unspecified alias choice.
        var fields = typeof(TEnum).GetFields(BindingFlags.Public | BindingFlags.Static)
            .OrderBy(f => f.Name, StringComparer.Ordinal).ToArray();
        ReadNames = new (byte[], TEnum)[fields.Length];
        for (int i = 0; i < fields.Length; i++)
        {
            var field = fields[i];
            TEnum item = (TEnum)field.GetValue(null)!; // Cold metadata preparation only.
            byte[] name = Encoding.UTF8.GetBytes(field.GetCustomAttribute<JsonPropertyNameAttribute>()?.Name ?? field.Name);
            ReadNames[i] = (name, item);
            Names.TryAdd(item, name);
        }
    }

    /// <summary>Reads one integer or decoded enum name; invalid input never produces a default.</summary>
    public static TEnum Read(ref Utf8JsonReader reader)
    {
        if (reader.TokenType == JsonTokenType.String)
        {
            foreach (var entry in ReadNames)
                if (reader.ValueTextEquals(entry.Name)) return entry.Value;
        }
        else if (reader.TokenType != JsonTokenType.Number)
        {
            throw InvalidValue();
        }

        if (!reader.HasValueSequence && !reader.ValueIsEscaped)
            return Parse(reader.ValueSpan, reader.TokenType == JsonTokenType.String);

        return ReadBuffered(ref reader);
    }

    /// <summary>Keeps temporary storage and its cleanup outside the direct-span/name path.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static TEnum ReadBuffered(ref Utf8JsonReader reader)
    {
        long length = reader.HasValueSequence ? reader.ValueSequence.Length : reader.ValueSpan.Length;
        if (length > int.MaxValue) throw InvalidValue();
        int size = checked((int)length);
        byte[]? rented = null;
        Span<byte> buffer = size <= StackBufferBytes ? stackalloc byte[StackBufferBytes] : (rented = ArrayPool<byte>.Shared.Rent(size));
        try
        {
            int written;
            if (reader.TokenType == JsonTokenType.String) written = reader.CopyString(buffer);
            else
            {
                reader.ValueSequence.CopyTo(buffer);
                written = size;
            }
            return Parse(buffer[..written], reader.TokenType == JsonTokenType.String);
        }
        finally
        {
            if (rented is not null) ArrayPool<byte>.Shared.Return(rented);
        }
    }

    private static TEnum Parse(ReadOnlySpan<byte> bytes, bool allowNames)
    {
        if (allowNames)
            foreach (var entry in ReadNames)
                if (Ascii.EqualsIgnoreCase(bytes, entry.Name)) return entry.Value;

        try
        {
            if (Unsigned)
            {
                if (Utf8Parser.TryParse(bytes, out ulong value, out int consumed) && consumed == bytes.Length)
                    return FromUnsigned!(value);
            }
            else if (Utf8Parser.TryParse(bytes, out long value, out int consumed) && consumed == bytes.Length)
            {
                return FromSigned!(value);
            }
        }
        catch (OverflowException error)
        {
            throw new JsonException($"Value is outside the underlying range of {typeof(TEnum).Name}.", error);
        }
        throw InvalidValue();
    }

    /// <summary>Writes a cached name or the full-width integer; string-only members reject unnamed values.</summary>
    public static void WriteValue(Utf8JsonWriter writer, TEnum value, bool stringOnly)
    {
        if (Names.TryGetValue(value, out var name)) writer.WriteStringValue(name);
        else if (stringOnly) throw new JsonException($"{typeof(TEnum).Name} has no declared name for this value; JsonToString requires a name.");
        else WriteNumber(writer, value);
    }

    /// <summary>Writes a named enum property in one writer call, preserving numeric fallback.</summary>
    public static void WriteProperty(Utf8JsonWriter writer, ReadOnlySpan<byte> propertyName, TEnum value, bool stringOnly)
    {
        if (Names.TryGetValue(value, out var name)) writer.WriteString(propertyName, name);
        else
        {
            writer.WritePropertyName(propertyName);
            if (stringOnly) throw new JsonException($"{typeof(TEnum).Name} has no declared name for this value; JsonToString requires a name.");
            WriteNumber(writer, value);
        }
    }

    private static JsonException InvalidValue() => new($"Expected a declared name or an integer in the underlying range of {typeof(TEnum).Name}.");
}

/// <summary>Bridges unconstrained collection types to a constrained codec once during preparation.</summary>
internal static class EnumDispatch<T>
{
    internal delegate T Reader(ref Utf8JsonReader reader);
    public static readonly Reader Read;
    public static readonly Action<Utf8JsonWriter, T, bool> Write;

    static EnumDispatch()
    {
        Type codec = typeof(EnumCodec<>).MakeGenericType(typeof(T));
        Read = codec.GetMethod(nameof(EnumCodec<DayOfWeek>.Read))!.CreateDelegate<Reader>();
        Write = codec.GetMethod(nameof(EnumCodec<DayOfWeek>.WriteValue))!.CreateDelegate<Action<Utf8JsonWriter, T, bool>>();
    }
}
