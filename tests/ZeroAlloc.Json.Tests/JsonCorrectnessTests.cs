using System.Buffers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using GapSonar.Core.Shared.Infrastructure.Serialization;

namespace GapSonar.TransportLab.Tests;

/// <summary>Strict scalar conversion, one-value traversal and decoded-string contracts.</summary>
public sealed class JsonCorrectnessTests
{
    [Theory]
    [InlineData("{\"Count\":\"42suffix\"}")]
    [InlineData("{\"Count\":\"\"}")]
    [InlineData("{\"Count\":2147483648}")]
    [InlineData("{\"Count\":\"2147483648\"}")]
    [InlineData("{\"Count\":true}")]
    [InlineData("{\"Count\":null}")]
    [InlineData("{\"Long\":\"9223372036854775808\"}")]
    [InlineData("{\"Price\":\"NaN\"}")]
    [InlineData("{\"Price\":1e999}")]
    [InlineData("{\"Price\":\"123oops\"}")]
    [InlineData("{\"Amount\":\"1.5oops\"}")]
    [InlineData("{\"Flag\":\"TRUE\"}")]
    [InlineData("{\"Flag\":\"invalid\"}")]
    [InlineData("{\"Flag\":0}")]
    [InlineData("{\"Id\":\"00112233-4455-6677-8899-aabbccddeeff-extra\"}")]
    [InlineData("{\"Stamp\":\"invalid\"}")]
    [InlineData("{\"Stamp\":\"1700000000.bad\"}")]
    [InlineData("{\"Stamp\":\"1700000000.\"}")]
    [InlineData("{\"Stamp\":9223372036854775807}")]
    [InlineData("{\"Text\":42}")]
    [InlineData("{\"Small\":null}")]
    public void InvalidScalar_IsRejectedAcrossEverySplit(string json)
        => AcrossLayouts(Encoding.UTF8.GetBytes(json), bytes => Assert.ThrowsAny<JsonException>(() => JsonPopulator.Populate(bytes, new Scalars())),
            sequence => Assert.ThrowsAny<JsonException>(() => JsonPopulator.Populate(sequence, new Scalars())));

    [Fact]
    public void Escapes_AreDecodedForNamesAndAllScalarStrings()
    {
        byte[] bytes = Encoding.UTF8.GetBytes("{\"\\u0043ount\":\"\\u0034\\u0032\",\"Long\":\"9223372036854775807\",\"Price\":\"12\\u002e5\",\"Amount\":\"1\\u002e25\",\"Flag\":\"tr\\u0075e\",\"Id\":\"00112233-4455-6677-8899-aabbccddee\\u0066f\",\"Stamp\":\"2023-01-01T12:00:00\\u005a\",\"Small\":\"a\\u00e9\\ud83d\\ude42\"}");
        void Check(Scalars model)
        {
            Assert.Equal(42, model.Count);
            Assert.Equal(long.MaxValue, model.Long);
            Assert.Equal(12.5, model.Price);
            Assert.Equal(1.25m, model.Amount);
            Assert.True(model.Flag);
            Assert.Equal(Guid.Parse("00112233-4455-6677-8899-aabbccddeeff"), model.Id);
            Assert.Equal(new DateTime(2023, 1, 1, 12, 0, 0, DateTimeKind.Utc), model.Stamp);
            Assert.Equal("aé🙂", model.Small.ToString());
        }
        AcrossLayouts(bytes, source => { var model = new Scalars(); JsonPopulator.Populate(source, model); Check(model); },
            sequence => { var model = new Scalars(); JsonPopulator.Populate(sequence, model); Check(model); });
    }

    [Fact]
    public void FixedString_DefaultTruncationAndStrictMemberUseDecodedUtf8Capacity()
    {
        byte[] bytes = Encoding.UTF8.GetBytes("{\"Small\":\"1234567\\u00e9\"}");
        AcrossLayouts(bytes, source => { var m = new Scalars(); JsonPopulator.Populate(source, m); Assert.Equal("1234567", m.Small.ToString()); },
            sequence => { var m = new Scalars(); JsonPopulator.Populate(sequence, m); Assert.Equal("1234567", m.Small.ToString()); });
        byte[] strict = Encoding.UTF8.GetBytes("{\"Symbol\":\"1234567\\u00e9\"}");
        AcrossLayouts(strict, source => Assert.Throws<JsonException>(() => JsonPopulator.Populate(source, new StrictFixed())),
            sequence => Assert.Throws<JsonException>(() => JsonPopulator.Populate(sequence, new StrictFixed())));
        var retained = new StrictFixed(); retained.Symbol.Set("before");
        Assert.Throws<JsonException>(() => JsonPopulator.Populate(strict, retained));
        Assert.Equal("before", retained.Symbol.ToString());
        JsonPopulator.Populate("{\"Symbol\":\"\\u0031\\u0032\\u0033\\u0034\\u0035\\u0036\\u0037\\u0038\"}"u8, retained);
        Assert.Equal("12345678", retained.Symbol.ToString());
    }

    [Fact]
    public void WrongNestedTokenCannotApplyItsMembersToRoot()
    {
        var model = new Scalars { Count = 7, Other = 8 };
        Assert.Throws<JsonException>(() => JsonPopulator.Populate("{\"Count\":{\"Count\":42},\"Other\":9}"u8, model));
        Assert.Equal(7, model.Count);
        Assert.Equal(8, model.Other);
    }

    [Theory]
    [InlineData("{\"unknown\":{\"Count\":42},\"Count\":9}")]
    [InlineData("{\"unknown\":[{\"Count\":42}],\"Count\":9}")]
    [InlineData("{\"\\u0075nknown\":{\"Count\":42},\"\\u0043ount\":9}")]
    public void UnknownSubtree_IsConsumedBeforeNextKnownMember(string json)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(json);
        AcrossLayouts(bytes, source => { var m = new Scalars(); JsonPopulator.Populate(source, m); Assert.Equal(9, m.Count); },
            sequence => { var m = new Scalars(); JsonPopulator.Populate(sequence, m); Assert.Equal(9, m.Count); });
    }

    [Theory]
    [InlineData("{} {}")]
    [InlineData("{} true")]
    [InlineData("{} trailing")]
    [InlineData("{} {\"bad\":")]
    [InlineData("null")]
    [InlineData("42")]
    [InlineData("\"text\"")]
    [InlineData("")]
    public void FullInput_RejectsWrongRootAndTrailingContent(string json)
        => AcrossLayouts(Encoding.UTF8.GetBytes(json), bytes => Assert.ThrowsAny<JsonException>(() => JsonPopulator.Populate(bytes, new Scalars())),
            sequence => Assert.ThrowsAny<JsonException>(() => JsonPopulator.Populate(sequence, new Scalars())));

    [Fact]
    public void EmptyModel_StillConsumesUnknownValuesAndAcceptsTrailingWhitespace()
    {
        JsonPopulator.Populate("{\"\":{\"x\":[1,2]},\"escape\\u0064\":1} \r\n\t"u8, new Empty());
        Assert.ThrowsAny<JsonException>(() => JsonPopulator.Populate("{\"x\":[1,}"u8, new Empty()));
    }

    [Fact]
    public void ExternalReader_LeavesSiblingUnreadAndFinishesExactlyOneValue()
    {
        var reader = new Utf8JsonReader("[{\"Count\":42},17]"u8);
        Assert.True(reader.Read()); Assert.True(reader.Read());
        var value = new Scalars();
        JsonPopulator.Populate(ref reader, ref value);
        Assert.Equal(42, value.Count);
        Assert.Equal(JsonTokenType.EndObject, reader.TokenType);
        Assert.True(reader.Read()); Assert.Equal(17, reader.GetInt32());
    }

    [Fact]
    public void ExplicitNull_ClearsWritableReferencesButAbsentMembersStay()
    {
        var model = new References { Text = "before", Child = new Child { Value = 9 }, Values = [1], Fast = new FastList<int>(1) };
        JsonPopulator.Populate("{}"u8, model);
        Assert.Equal("before", model.Text); Assert.NotNull(model.Child); Assert.Single(model.Values!);
        JsonPopulator.Populate("{\"Text\":null,\"Child\":null,\"Values\":null,\"Fast\":null}"u8, model);
        Assert.Null(model.Text); Assert.Null(model.Child); Assert.Null(model.Values); Assert.Null(model.Fast);
        Assert.Throws<JsonException>(() => JsonPopulator.Populate("{\"Text\":null}"u8, new ReadonlyReferences()));
        Assert.Throws<JsonException>(() => JsonPopulator.Populate("{\"Child\":null}"u8, new ReadonlyReferences()));
        Assert.Throws<JsonException>(() => JsonPopulator.Populate("{\"Values\":null}"u8, new ReadonlyReferences()));
    }

    [Theory]
    [InlineData("{\"Values\":{\"Capacity\":9}}")]
    [InlineData("{\"Fast\":42}")]
    [InlineData("{\"Child\":\"text\"}")]
    public void WrongReferenceToken_IsRejectedBeforeMutation(string json)
    {
        var model = new References { Child = new Child { Value = 9 }, Values = [7], Fast = new FastList<int>(1) };
        List<int>? list = model.Values;
        Assert.Throws<JsonException>(() => JsonPopulator.Populate(Encoding.UTF8.GetBytes(json), model));
        Assert.Same(list, model.Values); Assert.Equal(7, model.Values![0]); Assert.Equal(9, model.Child!.Value);
    }

    [Fact]
    public void UnsupportedMetadata_HasModelMemberAndCause()
    {
        Exception attribute = Assert.ThrowsAny<Exception>(() => JsonPopulator.Populate("{}"u8, new InvalidAttribute()));
        Assert.Contains(nameof(InvalidAttribute), attribute.ToString()); Assert.Contains("Count", attribute.ToString());
        Assert.Contains("JsonRejectTruncation", attribute.ToString());
        Exception mapping = Assert.ThrowsAny<Exception>(() => JsonPopulator.Populate("{}"u8, new UnsupportedMapping()));
        Assert.Contains(nameof(UnsupportedMapping), mapping.ToString()); Assert.Contains("Values", mapping.ToString());
        Exception readonlyAttribute = Assert.ThrowsAny<Exception>(() => JsonPopulator.Populate("{}"u8, new ReadonlyAttribute()));
        Assert.Contains("Symbol", readonlyAttribute.ToString());
    }

    [Theory]
    [InlineData("\"1700000000.1234567\"", 1234567)]
    [InlineData("\"1700000000.123456789\"", 1234567)]
    [InlineData("\"1700000000000.1234\"", 1234)]
    public void UnixFraction_PreservesSupportedTickPrecision(string literal, long ticks)
    {
        var model = new Scalars();
        JsonPopulator.Populate(Encoding.UTF8.GetBytes("{\"Stamp\":" + literal + "}"), model);
        DateTime expected = DateTimeOffset.FromUnixTimeSeconds(1700000000).UtcDateTime.AddTicks(ticks);
        Assert.Equal(expected, model.Stamp);
    }

    [Theory]
    [InlineData("-0.5", -5000000)]
    [InlineData("-1.5", -15000000)]
    public void NegativeUnixFraction_PreservesSign(string value, long ticks)
    {
        var model = new Scalars();
        JsonPopulator.Populate(Encoding.UTF8.GetBytes("{\"Stamp\":\"" + value + "\"}"), model);
        Assert.Equal(DateTime.UnixEpoch.AddTicks(ticks), model.Stamp);
    }

    [Theory]
    [InlineData("Text")]
    [InlineData("unknown")]
    [InlineData("Small")]
    public void InvalidUtf8_IsRejectedForKnownAndUnknownValues(string member)
    {
        byte[] prefix = Encoding.UTF8.GetBytes("{\"" + member + "\":\"");
        byte[] bytes = [.. prefix, 0xC0, 0xAF, (byte)'"', (byte)'}'];
        AcrossLayouts(bytes, source => Assert.ThrowsAny<JsonException>(() => JsonPopulator.Populate(source, new Scalars())),
            sequence => Assert.ThrowsAny<JsonException>(() => JsonPopulator.Populate(sequence, new Scalars())));
    }

    [Theory]
    [InlineData("{\"Text\":\"\\uD800\"}")]
    [InlineData("{\"unknown\":\"\\uD800\"}")]
    [InlineData("{\"\\uD800\":1}")]
    public void UnpairedEscapedSurrogate_IsRejectedEvenWhenUnknown(string json)
        => AcrossLayouts(Encoding.UTF8.GetBytes(json), bytes => Assert.ThrowsAny<JsonException>(() => JsonPopulator.Populate(bytes, new Scalars())),
            sequence => Assert.ThrowsAny<JsonException>(() => JsonPopulator.Populate(sequence, new Scalars())));

    [Fact]
    public void InvalidUtf8PropertyName_IsRejectedAcrossAllSplits()
    {
        byte[] bytes = [(byte)'{', (byte)'"', 0xED, 0xA0, 0x80, (byte)'"', (byte)':', (byte)'1', (byte)'}'];
        AcrossLayouts(bytes, source => Assert.ThrowsAny<JsonException>(() => JsonPopulator.Populate(source, new Scalars())),
            sequence => Assert.ThrowsAny<JsonException>(() => JsonPopulator.Populate(sequence, new Scalars())));
    }

    [Fact]
    public void CallerInternerException_PreservesIdentity()
    {
        var reader = new Utf8JsonReader("\"text\""u8);
        Assert.True(reader.Read());
        var expected = new InvalidOperationException("owner failure");
        try
        {
            AbstractParser.GetStringInterned(ref reader, _ => throw expected);
            Assert.Fail("Expected the caller exception.");
        }
        catch (InvalidOperationException actual) { Assert.Same(expected, actual); }
    }

    [Theory]
    [InlineData("2023-01-01T12:00:00.123456789Z")]
    [InlineData("2023-01-01T12:00:00.123456789\\u005a")]
    [InlineData("2023-01-01T12:00:00.1234567891234567\\u005a")]
    public void IsoFractionBeyondTickPrecision_AgreesAcrossEscapesAndSegments(string timestamp)
    {
        byte[] bytes = Encoding.UTF8.GetBytes("{\"Stamp\":\"" + timestamp + "\"}");
        DateTime expected = new DateTime(2023, 1, 1, 12, 0, 0, DateTimeKind.Utc).AddTicks(1234567);
        AcrossLayouts(bytes, source => { var model = new Scalars(); JsonPopulator.Populate(source, model); Assert.Equal(expected, model.Stamp); },
            sequence => { var model = new Scalars(); JsonPopulator.Populate(sequence, model); Assert.Equal(expected, model.Stamp); });
    }

    private static void AcrossLayouts(byte[] bytes, Action<byte[]> contiguous, Action<ReadOnlySequence<byte>> segmented)
    {
        contiguous(bytes);
        for (int split = 1; split < bytes.Length; split++)
        {
            var head = new Segment(bytes.AsMemory(0, split)); var tail = head.Append(bytes.AsMemory(split));
            segmented(new ReadOnlySequence<byte>(head, 0, tail, tail.Memory.Length));
        }
    }
    private sealed class Segment : ReadOnlySequenceSegment<byte>
    {
        public Segment(ReadOnlyMemory<byte> memory) { Memory = memory; }
        public Segment Append(ReadOnlyMemory<byte> memory)
        {
            var next = new Segment(memory); next.RunningIndex = RunningIndex + Memory.Length; Next = next; return next;
        }
    }
    public sealed class Scalars
    {
        public int Count { get; set; } public int Other { get; set; } public long Long { get; set; }
        public double Price { get; set; } public decimal Amount { get; set; } public bool Flag { get; set; }
        public Guid Id { get; set; } public DateTime Stamp { get; set; } public string? Text { get; set; }
        public FixedString8 Small { get; set; }
    }
    public sealed class StrictFixed { [JsonRejectTruncation] public FixedString8 Symbol; }
    public sealed class Empty { }
    public sealed class Child { public int Value { get; set; } }
    public sealed class References
    {
        public string? Text { get; set; } public Child? Child { get; set; }
        public List<int>? Values { get; set; } public FastList<int>? Fast { get; set; }
    }
    public sealed class ReadonlyReferences { public string Text { get; } = "before"; public Child Child { get; } = new(); public List<int> Values { get; } = []; }
    public sealed class InvalidAttribute { [JsonRejectTruncation] public int Count { get; set; } }
    public sealed class ReadonlyAttribute { [JsonRejectTruncation] public FixedString8 Symbol { get; } }
    public sealed class UnsupportedMapping { public Dictionary<string, int> Values { get; set; } = []; }
}
