using System.Text;
using System.Text.Json;
using GapSonar.Core.Shared.Infrastructure.Serialization;

namespace GapSonar.TransportLab.Tests;

/// <summary>Deferred validation must be discharged before advancing or completing a value scope.</summary>
public sealed class JsonPendingValidationTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CompleteRootString_StillValidatesBeforeDrainOrReadReturns(bool useRead)
    {
        byte[][] inputs = [Encoding.UTF8.GetBytes("\"\\uD800\""), [(byte)'"', 0xC0, 0xAF, (byte)'"']];
        foreach (byte[] bytes in inputs)
        {
            var reader = new Utf8JsonReader(bytes);
            JsonReadLimits limits = JsonReadLimits.Default;
            long origin = JsonReadContext.PrepareStart(ref reader, limits, bytes.Length);
            var context = new JsonReadContext(limits, ref reader, null, origin, bytes.Length);
            Assert.True(context.IsComplete);
            try
            {
                if (useRead) context.Read(ref reader);
                else context.Drain(ref reader);
                Assert.Fail("A complete root string must not bypass Unicode validation.");
            }
            catch (JsonException) { }
        }
    }

    [Theory]
    [InlineData("{\"Count\":\"42\",\"Text\":\"known\",\"unknown\":\"\\uD800\"}")]
    [InlineData("{\"Text\":\"known\",\"\\uD800\":1}")]
    [InlineData("{\"Count\":\"42\",\"unknown\":{\"tail\":[\"\\uD800\"]}}")]
    public void ConfirmedKnownTokens_DoNotCertifyLaterUnknownTokens(string json)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(json);
        Assert.ThrowsAny<JsonException>(() => JsonPopulator.Populate(bytes, new Values()));
        for (int split = 1; split < bytes.Length; split++)
        {
            var head = new Segment(bytes.AsMemory(0, split)); var tail = head.Append(bytes.AsMemory(split));
            var sequence = new System.Buffers.ReadOnlySequence<byte>(head, 0, tail, tail.Memory.Length);
            Assert.ThrowsAny<JsonException>(() => JsonPopulator.Populate(sequence, new Values()));
        }
    }

    [Theory]
    [InlineData("Flag")]
    [InlineData("Stamp")]
    [InlineData("Day")]
    public void EagerScalarReaders_NormalizeMalformedEncodingToJsonException(string member)
    {
        foreach (byte[] bytes in new[]
        {
            Encoding.UTF8.GetBytes("{\"" + member + "\":\"\\uD800\"}"),
            Encoding.UTF8.GetBytes("{\"" + member + "\":\"").Concat(new byte[] { 0xC0, 0xAF, (byte)'"', (byte)'}' }).ToArray()
        })
        {
            Assert.ThrowsAny<JsonException>(() => JsonPopulator.Populate(bytes, new Values()));
            for (int split = 1; split < bytes.Length; split++)
            {
                var head = new Segment(bytes.AsMemory(0, split)); var tail = head.Append(bytes.AsMemory(split));
                var sequence = new System.Buffers.ReadOnlySequence<byte>(head, 0, tail, tail.Memory.Length);
                Assert.ThrowsAny<JsonException>(() => JsonPopulator.Populate(sequence, new Values()));
            }
        }
    }

    [Fact]
    public void ExternalReader_FinalEnumStringIsValidatedWithoutConsumingSibling()
    {
        var reader = new Utf8JsonReader("[\"Friday\",17]"u8);
        Assert.True(reader.Read()); Assert.True(reader.Read());
        DayOfWeek day = default;
        JsonPopulator.Populate(ref reader, ref day);
        Assert.Equal(DayOfWeek.Friday, day);
        Assert.Equal(JsonTokenType.String, reader.TokenType);
        Assert.True(reader.Read()); Assert.Equal(17, reader.GetInt32());
    }

    private sealed class Segment : System.Buffers.ReadOnlySequenceSegment<byte>
    {
        internal Segment(ReadOnlyMemory<byte> memory) { Memory = memory; }
        internal Segment Append(ReadOnlyMemory<byte> memory)
        {
            var next = new Segment(memory); next.RunningIndex = RunningIndex + Memory.Length; Next = next; return next;
        }
    }
    public sealed class Values
    {
        public int Count { get; set; }
        public string? Text { get; set; }
        public bool Flag { get; set; }
        public DateTime Stamp { get; set; }
        public DayOfWeek Day { get; set; }
    }
}
