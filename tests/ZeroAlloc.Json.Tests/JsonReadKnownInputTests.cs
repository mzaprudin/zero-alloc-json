using System.Buffers;
using System.Text;
using System.Text.Json;
using GapSonar.Core.Shared.Infrastructure.Serialization;

namespace GapSonar.TransportLab.Tests;

/// <summary>Owned-input deductions must agree with the external reader's full accounting.</summary>
public sealed class JsonReadKnownInputTests
{
    [Fact]
    public void ResourceValidation_AgreesWithFullAccountingAcrossCustomBoundaries()
    {
        foreach (string json in new[]
        {
            "0", "123", "null", "\"\"", "[[0]]", "[0,1]", "[[0,1],[2,3]]",
            "{\"x\":\"я\"}", "{\"x\":\"\\u0041\"}", "{\"x\":\"\\uQQQQ\"}",
            "{\"x\":[{\"y\":[0,1,2]}]}", "{} trailing"
        })
        {
            byte[] bytes = Encoding.UTF8.GetBytes(json);
            foreach (var limits in LimitsAround(bytes.Length))
            {
                bool expected = FullExternalValidation(new ReadOnlySequence<byte>(bytes), limits);
                Assert.Equal(expected, Accepted(() => JsonPopulator.ValidateValue(bytes, limits)));
                ForEveryLayout(bytes, sequence =>
                {
                    Assert.Equal(expected, FullExternalValidation(sequence, limits));
                    Assert.Equal(expected, Accepted(() => JsonPopulator.ValidateValue(sequence, limits)));
                });
            }
        }
    }

    [Fact]
    public void Population_AgreesWithFullAccountingForUtf8UnknownAndNestedContent()
    {
        foreach (string json in new[]
        {
            "{\"Value\":12,\"Text\":\"я\\u0041\"}",
            "{\"Other\":[[0,1],[2,3]],\"Value\":17}",
            "{\"Other\":{\"x\":[0,1,2]},\"Text\":\"ok\"}",
            "{\"Other\":\"\\uQQQQ\"}",
            "{\"Value\":1}"
        })
        {
            byte[] bytes = Encoding.UTF8.GetBytes(json);
            foreach (var limits in LimitsAround(bytes.Length))
            {
                var expected = PopulateExternal(new ReadOnlySequence<byte>(bytes), limits);
                var contiguous = new Model();
                bool accepted = Accepted(() => JsonPopulator.Populate(bytes, contiguous, null, limits));
                CheckPopulation(expected, accepted, contiguous);
                ForEveryLayout(bytes, sequence =>
                {
                    var target = new Model();
                    bool ok = Accepted(() => JsonPopulator.Populate(sequence, target, null, limits));
                    CheckPopulation(expected, ok, target);
                });
            }
        }
    }

    [Fact]
    public void OwnedPopulation_RejectsTail_WhileExternalReaderAndResourceScanStopAtFirstValue()
    {
        byte[] bytes = " {} trailing"u8.ToArray();
        ForEveryLayout(bytes, sequence =>
        {
            Assert.False(Accepted(() => JsonPopulator.Populate(sequence, new Model())));
            Assert.True(PopulateExternal(sequence, JsonReadLimits.Default).Accepted);
            Assert.True(Accepted(() => JsonPopulator.ValidateValue(sequence, JsonReadLimits.Default)));
        });
        Assert.False(Accepted(() => JsonPopulator.Populate(bytes, new Model())));
        Assert.True(Accepted(() => JsonPopulator.ValidateValue(bytes, JsonReadLimits.Default)));
    }

    [Fact]
    public void ImpliedBudgets_StillRequireACompleteFirstValue()
    {
        foreach (string json in new[] { "", " ", "{", "[", "{\"x\":[", "{\"Text\":\"unterminated" })
        {
            byte[] bytes = Encoding.UTF8.GetBytes(json);
            int cap = Math.Max(1, bytes.Length);
            var limits = new JsonReadLimits(maxTokenBytes: cap, maxCollectionElements: cap, maxDepth: 65);
            Assert.False(Accepted(() => JsonPopulator.ValidateValue(bytes, limits)));
            Assert.False(Accepted(() => JsonPopulator.Populate(bytes, new Model(), null, limits)));
            ForEveryLayout(bytes, sequence =>
            {
                Assert.False(Accepted(() => JsonPopulator.ValidateValue(sequence, limits)));
                Assert.False(Accepted(() => JsonPopulator.Populate(sequence, new Model(), null, limits)));
                Assert.False(FullExternalValidation(sequence, limits, isFinalBlock: false));
            });
        }
    }

    [Fact]
    public void OwnedAndExternalReaders_KeepIndependentMessageAccounting()
    {
        byte[] bytes = "{\"Value\":1}                         "u8.ToArray();
        // The entire supplied buffer counts for owned entrypoints; an external reader consumes one value.
        var limits = new JsonReadLimits(maxMessageBytes: 11, maxTokenBytes: 100, maxCollectionElements: 100);
        Assert.False(Accepted(() => JsonPopulator.Populate(bytes, new Model(), null, limits)));
        Assert.False(Accepted(() => JsonPopulator.ValidateValue(bytes, limits)));
        var full = PopulateExternal(new ReadOnlySequence<byte>(bytes), limits);
        Assert.True(full.Accepted);
        Assert.Equal(1, full.Value);
        ForEveryLayout(bytes, sequence =>
        {
            Assert.False(Accepted(() => JsonPopulator.Populate(sequence, new Model(), null, limits)));
            Assert.False(Accepted(() => JsonPopulator.ValidateValue(sequence, limits)));
            Assert.True(FullExternalValidation(sequence, limits));
        });
    }

    private static JsonReadLimits[] LimitsAround(int length)
    {
        int exact = Math.Max(1, length);
        int below = Math.Max(1, length - 1);
        return
        [
            new(maxTokenBytes: exact, maxCollectionElements: exact),
            new(maxTokenBytes: below, maxCollectionElements: exact),
            new(maxTokenBytes: exact, maxCollectionElements: below),
            new(maxTokenBytes: exact + 1, maxCollectionElements: exact + 1),
            new(maxTokenBytes: 2, maxCollectionElements: 1),
            new(maxTokenBytes: 6, maxCollectionElements: 2),
            new(maxTokenBytes: exact, maxCollectionElements: exact, maxDepth: 1),
            new(maxTokenBytes: exact, maxCollectionElements: exact, maxDepth: 65),
            new(maxTokenBytes: 2, maxCollectionElements: 1, maxDepth: 65),
        ];
    }

    private static bool FullExternalValidation(ReadOnlySequence<byte> sequence, JsonReadLimits limits, bool isFinalBlock = true)
    {
        // Compare resource accounting alone, independently of A5's typed model/root contract.
        var reader = new Utf8JsonReader(sequence, isFinalBlock,
            new JsonReaderState(new JsonReaderOptions { MaxDepth = 1024 }));
        int[]? frames = limits.MaxDepth > JsonReadContext.StackFrameCount
            ? ArrayPool<int>.Shared.Rent(limits.MaxDepth) : null;
        try
        {
            long origin = JsonReadContext.PrepareStart(ref reader, limits, ownedInputLength: null);
            var context = new JsonReadContext(limits, ref reader, frames, origin, ownedInputLength: null);
            context.Drain(ref reader);
            return true;
        }
        catch (JsonException) { return false; }
        finally { if (frames is not null) ArrayPool<int>.Shared.Return(frames); }
    }

    private static (bool Accepted, int Value, string Text) PopulateExternal(ReadOnlySequence<byte> sequence, JsonReadLimits limits)
    {
        var reader = new Utf8JsonReader(sequence, new JsonReaderOptions { MaxDepth = 1024 });
        var target = new Model();
        try
        {
            JsonPopulator.Populate(ref reader, ref target, null, limits);
            return (true, target.Value, target.Text);
        }
        catch (JsonException) { return (false, target.Value, target.Text); }
    }

    private static void CheckPopulation((bool Accepted, int Value, string Text) expected, bool accepted, Model actual)
    {
        Assert.Equal(expected.Accepted, accepted);
        if (!accepted) return; // Budget failures are intentionally allowed to leave partial changes.
        Assert.Equal(expected.Value, actual.Value);
        Assert.Equal(expected.Text, actual.Text);
    }

    private static bool Accepted(Action action)
    {
        try { action(); return true; }
        catch (JsonException) { return false; }
    }

    private static void ForEveryLayout(byte[] bytes, Action<ReadOnlySequence<byte>> check)
    {
        check(new ReadOnlySequence<byte>(bytes));
        for (int split = 1; split < bytes.Length; split++)
        {
            var first = new Segment(bytes.AsMemory(0, split));
            var last = new Segment(bytes.AsMemory(split));
            first.Append(last);
            check(new ReadOnlySequence<byte>(first, 0, last, last.Memory.Length));
        }
    }

    public sealed class EmptyModel { }
    public sealed class Model
    {
        public int Value { get; set; } = -7;
        public string Text { get; set; } = "old";
    }
    private sealed class Segment : ReadOnlySequenceSegment<byte>
    {
        public Segment(ReadOnlyMemory<byte> memory) => Memory = memory;
        public void Append(Segment next)
        {
            next.RunningIndex = RunningIndex + Memory.Length;
            Next = next;
        }
    }
}
