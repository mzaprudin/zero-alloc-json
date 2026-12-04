using System.Buffers;
using System.Text;
using System.Text.Json;
using GapSonar.Core.Shared.Infrastructure.Serialization;

namespace GapSonar.TransportLab.Tests;

/// <summary>Resource caps apply to one complete value, including skipped and unmapped content.</summary>
public sealed class JsonReadLimitsTests
{
    [Fact]
    public void ConfigurationAndLengthChecks_RejectInvalidBudgetsWithoutLargeBuffers()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new JsonReadLimits(maxMessageBytes: 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new JsonReadLimits(maxTokenBytes: -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new JsonReadLimits(maxDepth: 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new JsonReadLimits(maxDepth: 1025));
        Assert.Throws<ArgumentOutOfRangeException>(() => new JsonReadLimits(maxCollectionElements: 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new JsonReadLimits(maxSymbolPartChars: 0));
        Assert.Equal(0, JsonReadLimits.CheckedLength(0));
        Assert.Equal(int.MaxValue, JsonReadLimits.CheckedLength(int.MaxValue));
        foreach (long length in new[] { -1L, (long)int.MaxValue + 1, long.MaxValue })
            Assert.ThrowsAny<JsonException>(() => JsonReadLimits.CheckedLength(length));
        Assert.Equal(4096, JsonReadLimits.Default.CheckTokenLength(4096));
        Assert.ThrowsAny<JsonException>(() => JsonReadLimits.Default.CheckTokenLength(4097));
        Assert.ThrowsAny<JsonException>(() => JsonReadLimits.Default.CheckTokenLength((long)int.MaxValue + 1));
        Assert.Equal(4, JsonReadLimits.CheckedGrowthCapacity(0));
        Assert.Equal(int.MaxValue - 1, JsonReadLimits.CheckedGrowthCapacity(int.MaxValue / 2));
        Assert.ThrowsAny<JsonException>(() => JsonReadLimits.CheckedGrowthCapacity(int.MaxValue / 2 + 1));
    }

    [Fact]
    public void MessageBytes_AreCheckedAtTheBoundaryBeforePopulation()
    {
        byte[] bytes = " {\"Value\":12} "u8.ToArray();
        var exact = new JsonReadLimits(maxMessageBytes: bytes.Length);
        var below = new JsonReadLimits(maxMessageBytes: bytes.Length - 1);
        var target = new Model();
        JsonPopulator.Populate(bytes, target, null, exact);
        Assert.Equal(12, target.Value);
        target.Value = -7;
        Assert.ThrowsAny<JsonException>(() => JsonPopulator.Populate(bytes, target, null, below));
        Assert.Equal(-7, target.Value);
        for (int split = 1; split < bytes.Length; split++)
        {
            var sequence = Segment.Split(bytes, split);
            JsonPopulator.Populate(sequence, target, null, exact);
            target.Value = -7;
            Assert.ThrowsAny<JsonException>(() => JsonPopulator.Populate(sequence, target, null, below));
            Assert.Equal(-7, target.Value);
        }
        // Default overloads retain finite caps, including ref-target signatures.
        byte[] tooLarge = new byte[checked((int)JsonReadLimits.Default.MaxMessageBytes + 1)];
        Assert.ThrowsAny<JsonException>(() => JsonPopulator.Populate(tooLarge, target));
        Assert.ThrowsAny<JsonException>(() => JsonPopulator.Populate(tooLarge, ref target));
        var oversizedSequence = new ReadOnlySequence<byte>(tooLarge);
        Assert.ThrowsAny<JsonException>(() => JsonPopulator.Populate(oversizedSequence, target));
        Assert.ThrowsAny<JsonException>(() => JsonPopulator.Populate(oversizedSequence, ref target));
    }

    [Theory]
    [InlineData("{\"Text\":\"aaaaaa\"}", "aaaaaa")]
    [InlineData("{\"Text\":\"\\u0041\"}", "A")]
    [InlineData("{\"Text\":\"яяя\"}", "яяя")]
    public void RawTokenBytes_IncludeEscapesAndUtf8BeforeSetter(string json, string expected)
    {
        var exact = new JsonReadLimits(maxTokenBytes: 6);
        var below = new JsonReadLimits(maxTokenBytes: 5);
        byte[] bytes = Encoding.UTF8.GetBytes(json);
        CheckEverySplit(bytes, data =>
        {
            var target = new Model();
            JsonPopulator.Populate(data, target, null, exact);
            Assert.Equal(expected, target.Text);
            target.Text = "old";
            Assert.ThrowsAny<JsonException>(() => JsonPopulator.Populate(data, target, null, below));
            Assert.Equal("old", target.Text);
        });
    }

    [Fact]
    public void NamesAndNumericTokens_UseTheSameRawBudget()
    {
        CheckRejectedEverySplit("{\"LongUnknownName\":1}", new JsonReadLimits(maxTokenBytes: 5));
        CheckRejectedEverySplit("{\"Value\":123456}", new JsonReadLimits(maxTokenBytes: 5));
        var target = new Model();
        JsonPopulator.Populate("{\"Value\":12345}"u8, target, null, new JsonReadLimits(maxTokenBytes: 5));
        Assert.Equal(12345, target.Value);
    }

    [Theory]
    [InlineData(127)]
    [InlineData(128)]
    [InlineData(129)]
    [InlineData(255)]
    [InlineData(256)]
    [InlineData(257)]
    [InlineData(5000)]
    public void ShortAndPooledStringBuffers_RespectExplicitLimits(int length)
    {
        byte[] bytes = Encoding.UTF8.GetBytes("{\"Text\":\"" + new string('a', length) + "\"}");
        var limits = new JsonReadLimits(maxTokenBytes: length);
        var target = new InternedTextModel();
        StringInternerDelegate interner = static chars => chars.ToString();
        var sequence = Segment.Split(bytes, bytes.Length / 2);
        JsonPopulator.Populate(sequence, target, interner, limits);
        Assert.Equal(length, target.Text.Length);
        Assert.All(target.Text, c => Assert.Equal('a', c));
        Assert.ThrowsAny<JsonException>(() => JsonPopulator.Populate(sequence, target, interner, new JsonReadLimits(maxTokenBytes: length - 1)));
        target.Text = "old";
        StringInternerDelegate throwing = static _ => throw new InvalidOperationException("interner failure");
        Assert.Throws<InvalidOperationException>(() => JsonPopulator.Populate(sequence, target, throwing, limits));
        Assert.Equal("old", target.Text);
        // A later operation succeeds after an exception, including the pooled buffer path.
        JsonPopulator.Populate(sequence, target, interner, limits);
        Assert.Equal(length, target.Text.Length);
    }

    [Fact]
    public void TimestampFallback_PropagatesAnExplicitBudgetAboveTheDefault()
    {
        byte[] bytes = Encoding.UTF8.GetBytes("{\"Stamp\":\"" + new string('x', 5000) + "\"}");
        var target = new TimestampModel();
        var limits = new JsonReadLimits(maxTokenBytes: 5000);
        // Timestamp conversion behavior is unchanged; only the selected resource budget is checked here.
        JsonPopulator.Populate(bytes, target, null, limits);
        JsonPopulator.Populate(Segment.Split(bytes, bytes.Length / 2), target, null, limits);
        Assert.ThrowsAny<JsonException>(() => JsonPopulator.Populate(bytes, target));
    }

    [Fact]
    public void UnknownAndEmptyMetadataPaths_CannotBypassTokenDepthOrArrayCaps()
    {
        foreach (bool empty in new[] { false, true })
        {
            var token = new JsonReadLimits(maxTokenBytes: 5);
            var depth = new JsonReadLimits(maxDepth: 2);
            var count = new JsonReadLimits(maxCollectionElements: 2);
            CheckRejectedEverySplit("{\"Other\":\"abcdef\"}", token, empty);
            CheckRejectedEverySplit("{\"Other\":[[0]]}", depth, empty);
            CheckRejectedEverySplit("{\"Other\":[0,1,2]}", count, empty);
            CheckRejectedEverySplit("{\"Other\":{\"Inner\":[0,1,2]}}", count, empty);
        }
        // A parent array counts nested containers as one direct element, not all descendants.
        JsonPopulator.Populate("[[0,1],[2,3]]"u8, new EmptyModel(), null, new JsonReadLimits(maxCollectionElements: 2));
        CheckRejectedEverySplit("[[0],[1],[2]]", new JsonReadLimits(maxCollectionElements: 2), empty: true);
    }

    [Fact]
    public void NestedObjects_ShareTheParentBudget()
    {
        var target = new Node();
        var exact = new JsonReadLimits(maxDepth: 2);
        JsonPopulator.Populate("{\"Child\":{\"Value\":1}}"u8, target, null, exact);
        Assert.Equal(1, target.Child!.Value);
        target.Child = null;
        Assert.ThrowsAny<JsonException>(() => JsonPopulator.Populate("{\"Child\":{\"Value\":1}}"u8, target, null, new JsonReadLimits(maxDepth: 1)));
        Assert.Null(target.Child);
    }

    [Fact]
    public void ArrayElements_AreRejectedBeforeListOrFastListGrowthAndPositionalSetter()
    {
        var limits = new JsonReadLimits(maxCollectionElements: 2);
        var list = new List<int>(2);
        var fast = new FastList<int>(2);
        JsonPopulator.Populate("[1,2]"u8, list, null, limits);
        JsonPopulator.Populate("[1,2]"u8, fast, null, limits);
        Assert.ThrowsAny<JsonException>(() => JsonPopulator.Populate("[1,2,3]"u8, list, null, limits));
        Assert.ThrowsAny<JsonException>(() => JsonPopulator.Populate("[1,2,3]"u8, fast, null, limits));
        Assert.Equal(new[] { 1, 2 }, list);
        Assert.Equal(new[] { 1, 2 }, fast.ToArray());
        Assert.Equal(2, list.Capacity);
        Assert.Equal(2, fast.Capacity);
        var positional = new Positional();
        Assert.ThrowsAny<JsonException>(() => JsonPopulator.Populate("[1,2,3]"u8, positional, null, limits));
        Assert.Equal(1, positional.A);
        Assert.Equal(2, positional.B);
        Assert.Equal(-7, positional.C);
        var holder = new Holder();
        Assert.ThrowsAny<JsonException>(() => JsonPopulator.Populate("{\"Values\":[1,2,3]}"u8, holder, null, limits));
        Assert.Equal(new[] { 1, 2 }, holder.Values);
        Assert.Equal(2, holder.Values.Capacity);
        // Positional extras are checked even when no property action exists for them.
        CheckEverySplit("[1,2,3]"u8.ToArray(), sequence =>
            Assert.ThrowsAny<JsonException>(() => JsonPopulator.Populate(sequence, new SinglePosition(), null, limits)));
    }

    [Fact]
    public void DepthBeyondTheStackThreshold_RemainsBoundedOnSuccessAndError()
    {
        byte[] bytes = Encoding.UTF8.GetBytes(new string('[', 65) + "0" + new string(']', 65));
        var limits = new JsonReadLimits(maxDepth: 65, maxCollectionElements: 1);
        JsonPopulator.Populate(bytes, new EmptyModel(), null, limits);
        Assert.ThrowsAny<JsonException>(() => JsonPopulator.Populate(bytes, new EmptyModel(), null, new JsonReadLimits(maxDepth: 64, maxCollectionElements: 1)));
        JsonPopulator.Populate(bytes, new EmptyModel(), null, limits);
        // A token failure during a pooled-depth operation still releases its local context rental.
        byte[] invalid = Encoding.UTF8.GetBytes(new string('[', 65) + "123456" + new string(']', 65));
        Assert.ThrowsAny<JsonException>(() => JsonPopulator.Populate(invalid, new EmptyModel(), null, new JsonReadLimits(maxDepth: 65, maxTokenBytes: 5, maxCollectionElements: 1)));
        JsonPopulator.Populate(bytes, new EmptyModel(), null, limits);
    }

    [Fact]
    public void DestinationGuards_BoundHandlersThatLeaveNestedTokensUnconsumed()
    {
        var limits = new JsonReadLimits(maxCollectionElements: 1);
        byte[] array = "[{\"x\":0}]"u8.ToArray();
        CheckEverySplit(array, sequence =>
        {
            var list = new List<int>(1);
            var fast = new FastList<int>(1);
            Assert.ThrowsAny<JsonException>(() => JsonPopulator.Populate(sequence, list, null, limits));
            Assert.ThrowsAny<JsonException>(() => JsonPopulator.Populate(sequence, fast, null, limits));
            Assert.Single(list); Assert.Single(fast);
            Assert.Equal(1, list.Capacity); Assert.Equal(1, fast.Capacity);
            CountedEmpty.Created = 0;
            var objects = new List<CountedEmpty>(1);
            Assert.ThrowsAny<JsonException>(() => JsonPopulator.Populate(sequence, objects, null, limits));
            Assert.Equal(1, CountedEmpty.Created);
            Assert.Single(objects);
            Assert.Equal(1, objects.Capacity);
        });
        var holder = new OneElementHolder();
        Assert.ThrowsAny<JsonException>(() => JsonPopulator.Populate("{\"List\":[{\"x\":0}]}"u8, holder, null, limits));
        Assert.ThrowsAny<JsonException>(() => JsonPopulator.Populate("{\"Fast\":[{\"x\":0}]}"u8, holder, null, limits));
        Assert.Single(holder.List); Assert.Single(holder.Fast);
        Assert.Equal(1, holder.List.Capacity); Assert.Equal(1, holder.Fast.Capacity);
    }

    [Fact]
    public void CollectionInfrastructure_CannotBePopulatedAsObjectMetadata()
    {
        var limits = new JsonReadLimits(maxCollectionElements: 1);
        var list = new List<int>();
        Assert.ThrowsAny<JsonException>(() => JsonPopulator.Populate("{\"Capacity\":8}"u8, list, null, limits));
        Assert.Equal(0, list.Capacity);
        var nested = new List<List<int>>(1);
        Assert.ThrowsAny<JsonException>(() => JsonPopulator.Populate("[{\"Capacity\":8}]"u8, nested, null, limits));
        Assert.Empty(nested);
        var fast = new FastList<List<int>>(1, () => new List<int>());
        Assert.ThrowsAny<JsonException>(() => JsonPopulator.Populate("[{\"Capacity\":8}]"u8, fast, null, limits));
        Assert.Equal(0, fast[0].Capacity);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ExternalReader_UsesRelativeBytesAndDepthAndLeavesTheNextValue(bool isFinalBlock)
    {
        byte[] bytes = "[0, {\"Value\":12}, {\"Value\":17}]"u8.ToArray();
        var reader = new Utf8JsonReader(bytes, isFinalBlock, new JsonReaderState());
        reader.Read(); reader.Read(); reader.Read();
        long start = reader.TokenStartIndex;
        var target = new Model();
        JsonPopulator.Populate(ref reader, ref target, null, new JsonReadLimits(maxMessageBytes: 12, maxDepth: 1));
        Assert.Equal(12, target.Value);
        Assert.Equal(12, reader.BytesConsumed - start);
        Assert.Equal(JsonTokenType.EndObject, reader.TokenType);
        Assert.True(reader.Read());
        Assert.Equal(JsonTokenType.StartObject, reader.TokenType);
        JsonPopulator.Populate(ref reader, ref target, null, new JsonReadLimits(maxMessageBytes: 12, maxDepth: 1));
        Assert.Equal(17, target.Value);
        Assert.True(reader.Read());
        Assert.Equal(JsonTokenType.EndArray, reader.TokenType);
    }

    [Fact]
    public void ExternalReader_RejectsIncompleteValuesWithinOneBudgetScope()
    {
        foreach (string json in new[] { "", "{", "{\"Value\":1," })
        {
            var reader = new Utf8JsonReader(Encoding.UTF8.GetBytes(json), isFinalBlock: false, new JsonReaderState());
            var target = new Model();
            bool rejected = false;
            try { JsonPopulator.Populate(ref reader, ref target); }
            catch (JsonException) { rejected = true; }
            Assert.True(rejected);
        }
    }

    [Fact]
    public void ExternalReader_CountsCurrentTokenAndLeadingWhitespace_AndRejectsNonValuePositions()
    {
        CheckExternalFailure("\"123456\""u8.ToArray(), new JsonReadLimits(maxTokenBytes: 5), preRead: true);
        CheckExternalFailure(" \"12\""u8.ToArray(), new JsonReadLimits(maxMessageBytes: 4), preRead: false);
        foreach (string json in new[] { "{\"x\":1}", "{}", "[]" })
        {
            var reader = new Utf8JsonReader(Encoding.UTF8.GetBytes(json));
            reader.Read(); reader.Read();
            var target = new Model();
            bool rejected = false;
            try { JsonPopulator.Populate(ref reader, ref target); }
            catch (JsonException) { rejected = true; }
            Assert.True(rejected);
        }
        // The by-value reader overload also checks its already-read token.
        var copy = new Utf8JsonReader("\"123456\""u8);
        copy.Read();
        bool copyRejected = false;
        try { JsonPopulator.Populate(copy, new Model(), null, new JsonReadLimits(maxTokenBytes: 5)); }
        catch (JsonException) { copyRejected = true; }
        Assert.True(copyRejected);
    }

    [Fact]
    public void ResourceOnlyScan_DrainsUnknownContentAndStopsAtOneValue()
    {
        CheckEverySplit("{\"x\":[0,1]}"u8.ToArray(), sequence => JsonPopulator.ValidateValue(sequence, new JsonReadLimits(maxCollectionElements: 2)));
        Assert.ThrowsAny<JsonException>(() => JsonPopulator.ValidateValue("{\"x\":[0,1,2]}"u8, new JsonReadLimits(maxCollectionElements: 2)));
        // Full-tail validation belongs to A5/A7; resource scanning deliberately stops at the first root.
        JsonPopulator.ValidateValue("{} trailing"u8, JsonReadLimits.Default);
        JsonPopulator.Populate("{} trailing"u8, new EmptyModel());
    }

    [Fact]
    public void ExistingSignaturesRemainAvailableAsMethodGroups()
    {
        SpanAction classSpan = JsonPopulator.Populate<Model>;
        SequenceAction classSequence = JsonPopulator.Populate<Model>;
        SpanRefAction refSpan = JsonPopulator.Populate<Model>;
        SequenceRefAction refSequence = JsonPopulator.Populate<Model>;
        ReaderRefAction refReader = JsonPopulator.Populate<Model>;
        ReaderAction copyReader = JsonPopulator.Populate<Model>;
        var target = new Model();
        classSpan("{\"Value\":1}"u8, target, null);
        classSequence(new ReadOnlySequence<byte>("{\"Value\":2}"u8.ToArray()), target, null);
        refSpan("{\"Value\":3}"u8, ref target, null);
        refSequence(new ReadOnlySequence<byte>("{\"Value\":4}"u8.ToArray()), ref target, null);
        var reader = new Utf8JsonReader("{\"Value\":5}"u8);
        refReader(ref reader, ref target, null);
        copyReader(new Utf8JsonReader("{\"Value\":6}"u8), target, null);
        Assert.Equal(6, target.Value);
    }

    [Fact]
    public void NullRootList_CanBeInitializedThroughRefOverloads()
    {
        List<int>? spanTarget = null;
        JsonPopulator.Populate("[1,2]"u8, ref spanTarget);
        Assert.Equal(new[] { 1, 2 }, spanTarget);
        List<int>? sequenceTarget = null;
        JsonPopulator.Populate(new ReadOnlySequence<byte>("[3,4]"u8.ToArray()), ref sequenceTarget);
        Assert.Equal(new[] { 3, 4 }, sequenceTarget);
    }

    private static void CheckExternalFailure(byte[] bytes, JsonReadLimits limits, bool preRead)
    {
        var reader = new Utf8JsonReader(bytes);
        if (preRead) reader.Read();
        var target = new Model();
        bool rejected = false;
        try { JsonPopulator.Populate(ref reader, ref target, null, limits); }
        catch (JsonException) { rejected = true; }
        Assert.True(rejected);
    }

    private static void CheckRejectedEverySplit(string json, JsonReadLimits limits, bool empty = false)
    {
        CheckEverySplit(Encoding.UTF8.GetBytes(json), sequence =>
        {
            if (empty) Assert.ThrowsAny<JsonException>(() => JsonPopulator.Populate(sequence, new EmptyModel(), null, limits));
            else Assert.ThrowsAny<JsonException>(() => JsonPopulator.Populate(sequence, new Model(), null, limits));
        });
    }

    private static void CheckEverySplit(byte[] bytes, Action<ReadOnlySequence<byte>> check)
    {
        check(new ReadOnlySequence<byte>(bytes));
        for (int split = 1; split < bytes.Length; split++) check(Segment.Split(bytes, split));
    }

    private delegate void SpanAction(ReadOnlySpan<byte> json, Model target, StringInternerDelegate? interner);
    private delegate void SequenceAction(ReadOnlySequence<byte> json, Model target, StringInternerDelegate? interner);
    private delegate void SpanRefAction(ReadOnlySpan<byte> json, ref Model target, StringInternerDelegate? interner);
    private delegate void SequenceRefAction(ReadOnlySequence<byte> json, ref Model target, StringInternerDelegate? interner);
    private delegate void ReaderRefAction(ref Utf8JsonReader reader, ref Model target, StringInternerDelegate? interner);
    private delegate void ReaderAction(Utf8JsonReader reader, Model target, StringInternerDelegate? interner);

    public sealed class Model
    {
        public int Value { get; set; } = -7;
        public string Text { get; set; } = "old";
    }
    public sealed class EmptyModel { }
    public sealed class Node { public Node? Child { get; set; } public int Value { get; set; } }
    public sealed class Holder { public List<int> Values { get; set; } = new(2); }
    public sealed class SinglePosition { public int Value { get; set; } }
    public sealed class InternedTextModel { [JsonIntern] public string Text { get; set; } = "old"; }
    public sealed class TimestampModel { public DateTime Stamp { get; set; } }
    public sealed class CountedEmpty { public static int Created; public CountedEmpty() => Created++; }
    public sealed class OneElementHolder
    {
        public List<int> List { get; set; } = new(1);
        public FastList<int> Fast { get; } = new(1);
    }
    public sealed class Positional { public int A { get; set; } = -7; public int B { get; set; } = -7; public int C { get; set; } = -7; }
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
