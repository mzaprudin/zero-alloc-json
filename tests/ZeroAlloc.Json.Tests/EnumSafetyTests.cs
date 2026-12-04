using System.Buffers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using GapSonar.Core.Shared.Infrastructure.Serialization;

namespace GapSonar.TransportLab.Tests;

/// <summary>Exercises full-width enum conversions and shared property/collection dispatch.</summary>
public sealed class EnumSafetyTests
{
    [Fact]
    public void UnderlyingRanges_ReadAndWriteAllEightTypes()
    {
        CheckRange<S8>("-128", "127", "-129", "128", (S8)sbyte.MinValue, (S8)sbyte.MaxValue);
        CheckRange<U8>("0", "255", "-1", "256", (U8)byte.MinValue, (U8)byte.MaxValue);
        CheckRange<S16>("-32768", "32767", "-32769", "32768", (S16)short.MinValue, (S16)short.MaxValue);
        CheckRange<U16>("0", "65535", "-1", "65536", (U16)ushort.MinValue, (U16)ushort.MaxValue);
        CheckRange<S32>("-2147483648", "2147483647", "-2147483649", "2147483648", (S32)int.MinValue, (S32)int.MaxValue);
        CheckRange<U32>("0", "4294967295", "-1", "4294967296", (U32)uint.MinValue, (U32)uint.MaxValue);
        CheckRange<S64>("-9223372036854775808", "9223372036854775807", "-9223372036854775809", "9223372036854775808", (S64)long.MinValue, (S64)long.MaxValue);
        CheckRange<U64>("0", "18446744073709551615", "-1", "18446744073709551616", (U64)ulong.MinValue, (U64)ulong.MaxValue);
    }

    [Fact]
    public void Names_AliasesEscapingFlagsSparseAndEmptyEnums()
    {
        foreach (string input in new[] { "\"negative\"", "\"NEGATIVE\"", "\"\\u006eegATIVE\"", "-1", "\"-1\"", "\"\\u002d1\"" })
            CheckInput(input, Named.Negative);
        CheckInput("\"quote\\\"\\\\name\"", Named.Escaped);
        CheckInput("\"\\u0442\\u0435\\u0441\\u0442\"", Named.Unicode);
        CheckInput("\"A\"", Aliases.A);
        CheckInput("\"zee\"", Aliases.Z);
        Assert.Equal("{\"Value\":\"A\"}", Write(new Model<Aliases> { Value = Aliases.Z }));
        Assert.Equal("{\"Value\":\"negative\"}", Write(new Model<Named> { Value = Named.Negative }));
        Assert.Equal("{\"Value\":\"High\"}", Write(new Model<Sparse> { Value = Sparse.High }));
        Assert.Equal("{\"Value\":\"Low\"}", Write(new Model<Sparse> { Value = Sparse.Low }));
        Assert.Equal("{\"Value\":42}", Write(new Model<Empty> { Value = (Empty)42 }));
        CheckInput("42", (Empty)42);
        CheckInput("3", Bits.Read | Bits.Write);
        Assert.Equal("{\"Value\":3}", Write(new Model<Bits> { Value = Bits.Read | Bits.Write }));
        Assert.Equal("{\"Value\":\"All\"}", Write(new Model<Bits> { Value = Bits.All }));
        CheckInput("\"All\"", Bits.All);
        CheckInput("\"+1\"", S8.One);
        CheckInput("\"High\"", U16.High);
        CheckInput("40000", U16.High);
        Assert.Equal("{\"Value\":\"High\"}", Write(new Model<U16> { Value = U16.High }));
    }

    [Theory]
    [InlineData("\"\"")]
    [InlineData("\"unknown\"")]
    [InlineData("\"12suffix\"")]
    [InlineData("\"1\\u0032suffix\"")]
    [InlineData("\"1.0\"")]
    [InlineData("1.0")]
    [InlineData("1e0")]
    [InlineData("true")]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("{}")]
    public void InvalidTokens_ThrowBeforeSetter(string input) => CheckInvalid<S8>(input);

    [Fact]
    public void AbsentMember_PreservesValue_AndInvalidElementDoesNotBecomeDefault()
    {
        var target = new Model<S64> { Value = (S64)long.MinValue };
        JsonPopulator.Populate("{}"u8, target);
        Assert.Equal((S64)long.MinValue, target.Value);
        var collections = new Collections<Named>();
        Assert.Throws<JsonException>(() => JsonPopulator.Populate("{\"List\":[\"negative\",\"unknown\"]}"u8, collections));
        Assert.Equal(new[] { Named.Negative }, collections.List);
        Assert.Throws<JsonException>(() => JsonPopulator.Populate("{\"Fast\":[\"negative\",\"unknown\"]}"u8, collections));
        Assert.Single(collections.Fast);
        Assert.Equal(Named.Negative, collections.Fast[0]);
    }

    [Fact]
    public void StringOnlyAttributes_UseCanonicalNamesAndRejectUnnamedValues()
    {
        Assert.Equal("{\"Value\":\"negative\"}", Write(new StringModel { Value = Named.Negative }));
        Assert.Throws<JsonException>(() => Write(new StringModel { Value = (Named)99 }));
        Assert.Equal("[\"negative\"]", Write(new StringPositional { Value = Named.Negative }));
        Assert.Throws<JsonException>(() => Write(new StringPositional { Value = (Named)99 }));
        var list = new StringCollections { List = [Named.Negative] };
        list.Fast.Add(Named.Unicode);
        using (var doc = JsonDocument.Parse(Write(list)))
        {
            Assert.Equal("negative", doc.RootElement.GetProperty("List")[0].GetString());
            Assert.Equal("тест", doc.RootElement.GetProperty("Fast")[0].GetString());
        }
        list.List.Add((Named)99);
        Assert.Throws<JsonException>(() => Write(list));
        list.List.RemoveAt(1);
        list.Fast.Add((Named)99);
        Assert.Throws<JsonException>(() => Write(list));
        Assert.Throws<JsonException>(() => Write(new StringPositionalCollections { List = [(Named)99] }));
        var read = new StringModel();
        JsonPopulator.Populate("{\"Value\":99}"u8, read);
        Assert.Equal((Named)99, read.Value); // Attribute controls writing only.
    }

    [Theory]
    [InlineData(Named.Escaped, "quote\"\\name")]
    [InlineData(Named.Unicode, "тест")]
    public void EnumProperties_EscapeBothPropertyAndDeclaredName(Named value, string expectedName)
    {
        const string propertyName = "проп\"\\name";
        string actual = Write(new EscapedProperty { Value = value });
        Assert.Equal(JsonSerializer.Serialize(new Dictionary<string, string> { [propertyName] = expectedName }), actual);
        using var document = JsonDocument.Parse(actual);
        Assert.Equal(expectedName, document.RootElement.GetProperty(propertyName).GetString());
    }

    [Fact]
    public void LongEscapedFallback_RentsAndReturnsBufferOnSuccessAndError()
    {
        string lower = "\"\\u0041" + new string('A', 299) + "\"";
        CheckInput(lower, LongName.Value);
        CheckInvalid<LongName>("\"\\u0061" + new string('a', 300) + "\"");
    }

    [Fact]
    public void WarmedEnumPaths_DoNotAllocateForBoxingOrShortSegmentCopies()
    {
        CheckAllocations((S8)(-128), "-128");
        CheckAllocations((U8)255, "255");
        CheckAllocations((S16)(-32768), "-32768");
        CheckAllocations((U16)40000, "40000");
        CheckAllocations((S32)int.MinValue, "-2147483648");
        CheckAllocations((U32)uint.MaxValue, "4294967295");
        CheckAllocations((S64)long.MinValue, "-9223372036854775808");
        CheckAllocations((U64)ulong.MaxValue, "18446744073709551615");
        CheckAllocations(Named.Negative, "\"\\u006eegATIVE\"");
    }

    private static void CheckRange<T>(string min, string max, string below, string above, T minValue, T maxValue) where T : struct, Enum
    {
        CheckInput("\"One\"", Enum.Parse<T>("One"));
        foreach (var (text, value) in new[] { (min, minValue), (max, maxValue) })
        {
            CheckInput(text, value);
            CheckInput('"' + text + '"', value);
            string escapedFirst = text[0] == '-' ? "\\u002d" : "\\u003" + text[0];
            CheckInput('"' + escapedFirst + text[1..] + '"', value);
            Assert.Equal("{\"Value\":" + text + "}", Write(new Model<T> { Value = value }));
            Assert.Equal(JsonSerializer.Serialize(new Model<T> { Value = value }), Write(new Model<T> { Value = value }));
            CheckCollections(text, minValue, maxValue);
        }
        foreach (string text in new[] { below, above })
        {
            CheckInvalid<T>(text);
            CheckInvalid<T>('"' + text + '"');
        }
    }

    private static void CheckInput<T>(string input, T expected) where T : struct, Enum
    {
        byte[] bytes = Encoding.UTF8.GetBytes("{\"Value\":" + input + "}");
        var target = new Tracked<T>();
        JsonPopulator.Populate(bytes, target);
        Assert.Equal(expected, target.Value);
        Assert.Equal(1, target.SetterCalls);
        for (int split = 1; split < bytes.Length; split++)
        {
            int previous = target.SetterCalls;
            JsonPopulator.Populate(Segment.Split(bytes, split), target);
            Assert.Equal(expected, target.Value);
            Assert.Equal(previous + 1, target.SetterCalls);
        }
        byte[] collectionBytes = Encoding.UTF8.GetBytes("{\"List\":[" + input + "],\"Fast\":[" + input + "]}");
        var collections = new Collections<T>();
        for (int split = 1; split < collectionBytes.Length; split++)
        {
            JsonPopulator.Populate(Segment.Split(collectionBytes, split), collections);
            Assert.Equal(expected, Assert.Single(collections.List));
            Assert.Single(collections.Fast);
            Assert.Equal(expected, collections.Fast[0]);
        }
    }

    private static void CheckInvalid<T>(string input) where T : struct, Enum
    {
        byte[] bytes = Encoding.UTF8.GetBytes("{\"Value\":" + input + "}");
        var target = new Tracked<T>();
        Assert.Throws<JsonException>(() => JsonPopulator.Populate(bytes, target));
        Assert.Equal(0, target.SetterCalls);
        Assert.Equal(default, target.Value);
        for (int split = 1; split < bytes.Length; split++)
        {
            var sequence = Segment.Split(bytes, split);
            Assert.Throws<JsonException>(() => JsonPopulator.Populate(sequence, target));
            Assert.Equal(0, target.SetterCalls);
        }
        T root = default;
        byte[] rootBytes = Encoding.UTF8.GetBytes(input);
        Assert.Throws<JsonException>(() => JsonPopulator.Populate(rootBytes, ref root));
        byte[] arrayBytes = Encoding.UTF8.GetBytes("[1," + input + "]");
        for (int split = 1; split < arrayBytes.Length; split++)
        {
            var sequence = Segment.Split(arrayBytes, split);
            var list = new List<T>();
            var fast = new FastList<T>(4);
            Assert.Throws<JsonException>(() => JsonPopulator.Populate(sequence, list));
            Assert.Throws<JsonException>(() => JsonPopulator.Populate(sequence, fast));
            Assert.Single(list);
            Assert.Single(fast);
        }
    }

    private static void CheckCollections<T>(string input, T min, T max) where T : struct, Enum
    {
        var model = new Collections<T> { List = [min, max] };
        model.Fast.Add(min); model.Fast.Add(max);
        using var doc = JsonDocument.Parse(Write(model));
        foreach (string name in new[] { "List", "Fast" })
        {
            var array = doc.RootElement.GetProperty(name);
            Assert.Equal(2, array.GetArrayLength());
            Assert.All(array.EnumerateArray(), e => Assert.Equal(JsonValueKind.Number, e.ValueKind));
        }
        var restored = new Collections<T>();
        JsonPopulator.Populate(Encoding.UTF8.GetBytes(Write(model)), restored);
        Assert.Equal(model.List, restored.List);
        Assert.Equal(model.Fast.ToArray(), restored.Fast.ToArray());
        Assert.Equal("[" + doc.RootElement.GetProperty("List")[0].GetRawText() + "," + doc.RootElement.GetProperty("List")[1].GetRawText() + "]", Write(model.List));
        Assert.Equal(Write(model.List), Write(model.Fast));
        var rootList = new List<T>();
        JsonPopulator.Populate(Encoding.UTF8.GetBytes("[" + input + "]"), rootList);
        var rootFast = new FastList<T>(2);
        JsonPopulator.Populate(Encoding.UTF8.GetBytes("[" + input + "]"), rootFast);
        Assert.Equal(rootList[0], rootFast[0]);
        Assert.Equal("[" + input + "]", Write(new Positional<T> { Value = rootList[0] }));
        Assert.Equal("[[" + input + "]]", Write(new PositionalCollections<T> { List = rootList }));
        T root = default;
        JsonPopulator.Populate(Encoding.UTF8.GetBytes(input), ref root);
        Assert.Equal(rootList[0], root);
        Assert.Equal(input, Write(root));
    }

    private static void CheckAllocations<T>(T value, string input) where T : struct, Enum
    {
        var model = new Model<T> { Value = value };
        var collections = new Collections<T>();
        byte[] property = Encoding.UTF8.GetBytes("{\"Value\":" + input + "}");
        byte[] lists = Encoding.UTF8.GetBytes("{\"List\":[" + input + "],\"Fast\":[" + input + "]}");
        var propertySequence = Segment.Split(property, property.Length - 3);
        var listSequence = Segment.Split(lists, lists.Length - 4);
        var output = new ArrayBufferWriter<byte>(4096);
        using var writer = new Utf8JsonWriter(output);
        void Iteration()
        {
            JsonPopulator.Populate(property, model);
            JsonPopulator.Populate(propertySequence, model);
            JsonPopulator.Populate(lists, collections);
            JsonPopulator.Populate(listSequence, collections);
            output.Clear(); writer.Reset(output); JsonPushulator.Push(model, writer); writer.Flush();
            output.Clear(); writer.Reset(output); JsonPushulator.Push(collections, writer); writer.Flush();
            output.Clear(); writer.Reset(output); JsonPushulator.Push(collections.List, writer); writer.Flush();
            output.Clear(); writer.Reset(output); JsonPushulator.Push(collections.Fast, writer); writer.Flush();
        }
        for (int i = 0; i < 500; i++) Iteration();
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 200; i++) Iteration();
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.Equal(value, model.Value);
    }

    private static string Write<T>(T value)
    {
        var output = new ArrayBufferWriter<byte>();
        using var writer = new Utf8JsonWriter(output);
        JsonPushulator.Push(value, writer); writer.Flush();
        return Encoding.UTF8.GetString(output.WrittenSpan);
    }

    public enum S8 : sbyte { One = 1 }
    public enum U8 : byte { One = 1 }
    public enum S16 : short { One = 1 }
    public enum U16 : ushort { One = 1, High = 40000 }
    public enum S32 : int { One = 1 }
    public enum U32 : uint { One = 1 }
    public enum S64 : long { One = 1 }
    public enum U64 : ulong { One = 1 }
    public enum Named : sbyte
    {
        [JsonPropertyName("negative")] Negative = -1,
        [JsonPropertyName("quote\"\\name")] Escaped = 2,
        [JsonPropertyName("тест")] Unicode = 3,
    }
    public enum Aliases { [JsonPropertyName("zee")] Z = 1, A = 1 }
    public enum Sparse : long { Low = long.MinValue, High = long.MaxValue }
    public enum Empty : ulong { }
    [Flags] public enum Bits : ulong { Read = 1, Write = 2, All = ulong.MaxValue }
    public enum LongName { [JsonPropertyName("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa")] Value = 1 }
    public sealed class Model<T> { public T Value { get; set; } = default!; }
    public sealed class Tracked<T>
    {
        private T _value = default!;
        public int SetterCalls { get; private set; }
        public T Value { get => _value; set { _value = value; SetterCalls++; } }
    }
    public sealed class Collections<T>
    {
        public List<T> List { get; set; } = new(4);
        public FastList<T> Fast { get; } = new(4);
    }
    [JsonAsArray] public sealed class Positional<T> { public T Value { get; set; } = default!; }
    [JsonAsArray] public sealed class PositionalCollections<T> { public List<T> List { get; set; } = []; }
    public sealed class StringModel { [JsonToString] public Named Value { get; set; } }
    public sealed class EscapedProperty { [JsonPropertyName("проп\"\\name")] public Named Value { get; set; } }
    [JsonAsArray] public sealed class StringPositional { [JsonToString] public Named Value { get; set; } }
    public sealed class StringCollections
    {
        [JsonToString] public List<Named> List { get; set; } = [];
        [JsonToString] public FastList<Named> Fast { get; } = new(4);
    }
    [JsonAsArray] public sealed class StringPositionalCollections { [JsonToString] public List<Named> List { get; set; } = []; }

    private sealed class Segment : ReadOnlySequenceSegment<byte>
    {
        private Segment(ReadOnlyMemory<byte> memory) => Memory = memory;
        public static ReadOnlySequence<byte> Split(byte[] bytes, int split)
        {
            var first = new Segment(bytes.AsMemory(0, split));
            var last = new Segment(bytes.AsMemory(split)) { RunningIndex = split };
            first.Next = last;
            return new(first, 0, last, last.Memory.Length);
        }
    }
}
