using System.Buffers;
using System.Text;
using System.Text.Json;
using BenchmarkDotNet.Attributes;
using GapSonar.Core.Shared.Infrastructure.Serialization;

namespace GapSonar.TransportLab.Benchmarks;

/// <summary>Measures inputs with identical correct results before and after the A5 parsing changes.</summary>
[MemoryDiagnoser]
public class A5CorrectnessBenchmarks
{
    private const string AsciiValue = "BTC_USDT-ASCII-1234567890";
    private const int ExpectedCount = 123456;
    private byte[] _ascii = null!;
    private FixedString32 _fixed;
    private ReadOnlySequence<byte> _quotedNumber;
    private readonly CountModel _target = new();

    /// <summary>Prepares ASCII bytes, segmented JSON and the destination, then validates actual token segmentation.</summary>
    [GlobalSetup]
    public void Setup()
    {
        _ascii = Encoding.UTF8.GetBytes(AsciiValue);
        byte[] json = "{\"Count\":\"123456\"}"u8.ToArray();
        const int SplitInsideNumber = 13;
        var first = new Segment(json.AsMemory(0, SplitInsideNumber));
        var last = first.Append(json.AsMemory(SplitInsideNumber));
        _quotedNumber = new ReadOnlySequence<byte>(first, 0, last, last.Memory.Length);
        var reader = new Utf8JsonReader(_quotedNumber);
        if (!reader.Read() || !reader.Read() || !reader.Read() ||
            reader.TokenType != JsonTokenType.String || !reader.HasValueSequence ||
            !reader.ValueTextEquals("123456"u8))
            throw new InvalidDataException("Quoted integer must cross the prepared segment boundary.");
        int hash = FixedStringSetAscii();
        if (_fixed.ToString() != AsciiValue || _fixed.Length != _ascii.Length || hash != new FixedString32(AsciiValue).GetHashCode())
            throw new InvalidDataException("ASCII FixedString.Set returned a different value.");
        _target.Count = -1;
        if (QuotedIntSegmented() != ExpectedCount)
            throw new InvalidDataException("Segmented quoted integer returned a different value.");
        using var oracle = JsonDocument.Parse(json);
        if (oracle.RootElement.GetProperty("Count").GetString() != ExpectedCount.ToString(System.Globalization.CultureInfo.InvariantCulture))
            throw new InvalidDataException("Independent input oracle differs.");
    }

    /// <summary>Sets a valid in-capacity ASCII value and hashes the written bytes to observe the result.</summary>
    [Benchmark]
    public int FixedStringSetAscii()
    {
        _fixed.Set(_ascii);
        return _fixed.GetHashCode();
    }

    /// <summary>Populates one reused int member from a valid quoted number split across two segments.</summary>
    [Benchmark]
    public int QuotedIntSegmented()
    {
        JsonPopulator.Populate(_quotedNumber, _target);
        return _target.Count;
    }

    /// <summary>One writable supported scalar, matching the same field on both revisions.</summary>
    public sealed class CountModel
    {
        /// <summary>The positive integer expected after each successful parse.</summary>
        public int Count { get; set; }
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
