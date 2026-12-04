using System.Buffers;
using System.Text;
using System.Text.Json;
using GapSonar.Core.Shared;
using GapSonar.Core.Shared.Infrastructure.Serialization;
using RouterBenchmark;

namespace GapSonar.TransportLab.Tests;

/// <summary>Resource boundaries of standalone decoding, symbol formatting and historical routers.</summary>
public sealed class ResourceHelperLimitsTests
{
    /// <summary>Raw escape bytes and a missing interner cannot bypass the token budget.</summary>
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void StringRawBudgetPrecedesDecodeAndCallback(bool segmented, bool useInterner)
    {
        byte[] json = Encoding.UTF8.GetBytes("\"\\u0041\"");
        int calls = 0;
        StringInternerDelegate callback = chars => { calls++; return new string(chars); };
        Assert.Throws<JsonException>(() => Decode(json, segmented ? 4 : -1, useInterner ? callback : null, new JsonReadLimits(maxTokenBytes: 5)));
        Assert.Equal(0, calls);
        Assert.Equal("A", Decode(json, segmented ? 4 : -1, useInterner ? callback : null, new JsonReadLimits(maxTokenBytes: 6)));
        Assert.Equal(useInterner ? 1 : 0, calls);
    }

    /// <summary>Explicit larger limits reach long contiguous and segmented pooled decoders.</summary>
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void LongStringUsesExplicitLimitsAndSurvivesCallbackFailure(bool segmented, bool escaped)
    {
        string expected = "Ж" + new string('x', 5000) + "🙂";
        byte[] json = Encoding.UTF8.GetBytes(escaped ? JsonSerializer.Serialize(expected) : "\"" + expected + "\"");
        var limits = new JsonReadLimits(maxTokenBytes: json.Length);
        StringInternerDelegate callback = chars => new string(chars);
        Assert.Throws<JsonException>(() => Decode(json, segmented ? 2 : -1, callback, JsonReadLimits.Default));
        Assert.Equal(expected, Decode(json, segmented ? 2 : -1, callback, limits));
        Assert.Throws<InvalidOperationException>(() => Decode(json, segmented ? 2 : -1, _ => throw new InvalidOperationException("callback"), limits));
        Assert.Equal(expected, Decode(json, segmented ? 2 : -1, callback, limits));
        var interner = new SimpleStringInterner();
        var reader = new Utf8JsonReader(json);
        Assert.True(reader.Read());
        Assert.Equal(expected, interner.GetStringInterned(ref reader, limits));
    }

    /// <summary>Standalone timestamp overloads validate before decoding or computing larger sizes.</summary>
    [Fact]
    public void TimestampBudgetsApplyToBytesAndCharacters()
    {
        const string input = "1700000000";
        var exact = new JsonReadLimits(maxTokenBytes: input.Length);
        var small = new JsonReadLimits(maxTokenBytes: input.Length - 1);
        Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(1700000000).UtcDateTime, Shared.ParseHighPrecisionTimestamp(input.AsSpan(), exact));
        Assert.Equal(Shared.ParseHighPrecisionTimestamp(input.AsSpan(), exact), Shared.ParseHighPrecisionTimestamp(Encoding.UTF8.GetBytes(input), exact));
        Assert.Throws<JsonException>(() => Shared.ParseHighPrecisionTimestamp(input.AsSpan(), small));
        Assert.Throws<JsonException>(() => Shared.ParseHighPrecisionTimestamp(Encoding.UTF8.GetBytes(input), small));
    }

    /// <summary>Symbol argument budgets are checked before invoking the caller's interner.</summary>
    [Fact]
    public void SymbolPartsHaveExactBoundariesAndFormattingOnlyScope()
    {
        var key = new SymbolKey("BTC", "USD");
        var symbol = new SymbolId(ExchangeId.GateSpot, key, SymbolType.Spot, new string('n', 5000));
        var exact = new JsonReadLimits(maxSymbolPartChars: 3);
        var small = new JsonReadLimits(maxSymbolPartChars: 2);
        int calls = 0;
        Func<ReadOnlySpan<char>, string> intern = chars => { calls++; return new string(chars); };
        Assert.Throws<ArgumentOutOfRangeException>(() => symbol.GetNormalized(intern, small));
        Assert.Throws<ArgumentOutOfRangeException>(() => symbol.GetFullSymbol(intern, small));
        Assert.Throws<ArgumentOutOfRangeException>(() => key.ToString(small));
        Assert.Equal(0, calls);
        Assert.Equal("BTC-USD", symbol.GetNormalized(intern, exact));
        Assert.Equal("BTC-USD", symbol.GetFullSymbol(intern, exact));
        Assert.Equal("BTC-USD", key.ToString(exact));
    }

    /// <summary>Long allowed parts use pooled formatting, and Spot forwards custom larger limits.</summary>
    [Theory]
    [InlineData(SymbolType.Spot)]
    [InlineData(SymbolType.LinearPerpetual)]
    public void LongSymbolFormattingAndCheckedSums(SymbolType type)
    {
        var key = new SymbolKey(new string('b', 300), new string('q', 300));
        var symbol = new SymbolId(ExchangeId.GateSpot, key, type, "caller-owned");
        var limits = new JsonReadLimits(maxSymbolPartChars: 300);
        Func<ReadOnlySpan<char>, string> intern = chars => new string(chars);
        string expected = key.Base + "-" + key.Quote;
        Assert.Throws<ArgumentOutOfRangeException>(() => symbol.GetNormalized(intern));
        Assert.Equal(expected, symbol.GetNormalized(intern, limits));
        Assert.Equal(expected, key.ToString(limits));
        Assert.Equal(type == SymbolType.Spot ? expected : expected + "-LinearPerpetual", symbol.GetFullSymbol(intern, limits));
        Assert.Throws<InvalidOperationException>(() => symbol.GetNormalized(_ => throw new InvalidOperationException("callback"), limits));
        Assert.Equal(expected, symbol.GetNormalized(intern, limits));
        Assert.Throws<ArgumentOutOfRangeException>(() => SymbolFormatting.GetLength(int.MaxValue, int.MaxValue, 0, new JsonReadLimits(maxSymbolPartChars: int.MaxValue)));
    }

    /// <summary>All original constructors remain present and enforce default message limits.</summary>
    [Fact]
    public void RouterOriginalConstructorsRemainAndDefaultsAreFinite()
    {
        SymbolLookup lookup = (ReadOnlySpan<byte> _, out SymbolId id) => { id = default; throw new InvalidOperationException("must not call"); };
        foreach (Type type in new[] { typeof(JsonMessageRouter), typeof(CustomMessageRouter), typeof(RegexMessageRouter) })
        {
            Assert.NotNull(type.GetConstructor([typeof(SymbolLookup)]));
            var router = (IMessageRouter<int>)Activator.CreateInstance(type, lookup)!;
            Assert.False(router.Route(new ReadOnlySequence<byte>(new byte[checked((int)JsonReadLimits.Default.MaxMessageBytes + 1)]), out _, out _));
        }
    }

    /// <summary>Caps include unknown fields after an early symbol before any callback is invoked.</summary>
    [Fact]
    public void RouterScansResourceBudgetForWholeFirstRoot()
    {
        foreach (var create in Factories())
        {
            int calls = 0;
            SymbolLookup lookup = (ReadOnlySpan<byte> _, out SymbolId id) => { calls++; id = default; return true; };
            foreach (bool segmented in new[] { false, true })
            {
                Reject("{\"symbol\":\"OK\",\"x\":[1,2]}", new JsonReadLimits(maxCollectionElements: 1));
                Reject("{\"symbol\":\"OK\",\"x\":{\"a\":1}}", new JsonReadLimits(maxDepth: 1));
                Reject("{\"symbol\":\"OK\",\"x\":\"1234567\"}", new JsonReadLimits(maxTokenBytes: 6));
                const string valid = "{\"symbol\":\"OK\"}";
                Reject(valid, new JsonReadLimits(maxMessageBytes: Encoding.UTF8.GetByteCount(valid) - 1));
                var bytes = Encoding.UTF8.GetBytes(valid);
                var router = create(lookup, new JsonReadLimits(maxMessageBytes: bytes.Length, maxTokenBytes: 6));
                Assert.True(router.Route(Sequence(bytes, segmented ? bytes.Length - 1 : -1), out _, out _));
                calls = 0;
                void Reject(string text, JsonReadLimits limits)
                {
                    var input = Encoding.UTF8.GetBytes(text);
                    Assert.False(create(lookup, limits).Route(Sequence(input, segmented ? input.Length / 2 : -1), out _, out _));
                    Assert.Equal(0, calls);
                }
            }
        }
    }

    /// <summary>Long permitted messages exercise pooled copies/regex decode and cleanup on callback failure.</summary>
    [Fact]
    public void LongRoutersRemainUsableAfterLookupFailure()
    {
        byte[] input = Encoding.UTF8.GetBytes("{\"symbol\":\"OK\",\"memo\":\"" + new string('m', 500) + "\"}");
        var sequence = Sequence(input, input.Length / 2);
        var limits = new JsonReadLimits(maxMessageBytes: input.Length, maxTokenBytes: 500);
        foreach (var create in Factories())
        {
            SymbolLookup fail = (ReadOnlySpan<byte> _, out SymbolId id) => { id = default; throw new InvalidOperationException("callback"); };
            Assert.Throws<InvalidOperationException>(() => create(fail, limits).Route(sequence, out _, out _));
            SymbolLookup success = (ReadOnlySpan<byte> bytes, out SymbolId id) => { id = default; return bytes.SequenceEqual("OK"u8); };
            Assert.True(create(success, limits).Route(sequence, out _, out _));
        }
    }

    private static Func<SymbolLookup, JsonReadLimits, IMessageRouter<int>>[] Factories() =>
    [
        (lookup, limits) => new JsonMessageRouter(lookup, limits),
        (lookup, limits) => new CustomMessageRouter(lookup, limits),
        (lookup, limits) => new RegexMessageRouter(lookup, limits)
    ];

    private static string? Decode(byte[] json, int split, StringInternerDelegate? interner, JsonReadLimits limits)
    {
        var reader = new Utf8JsonReader(Sequence(json, split));
        Assert.True(reader.Read());
        return AbstractParser.GetStringInterned(ref reader, interner, limits);
    }

    private static ReadOnlySequence<byte> Sequence(byte[] bytes, int split)
    {
        if (split < 0) return new ReadOnlySequence<byte>(bytes);
        var first = new Segment(bytes.AsMemory(0, split));
        var last = first.Append(bytes.AsMemory(split));
        return new ReadOnlySequence<byte>(first, 0, last, last.Memory.Length);
    }

    private sealed class Segment : ReadOnlySequenceSegment<byte>
    {
        public Segment(ReadOnlyMemory<byte> memory) => Memory = memory;
        public Segment Append(ReadOnlyMemory<byte> memory)
        {
            var next = new Segment(memory) { RunningIndex = RunningIndex + Memory.Length };
            Next = next;
            return next;
        }
    }
}
