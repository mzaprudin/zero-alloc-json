using System.Buffers;
using System.Text;
using System.Text.Json;
using BenchmarkDotNet.Attributes;
using GapSonar.Core.Shared.Infrastructure.Serialization;

namespace GapSonar.TransportLab.Benchmarks;

/// <summary>Measures the same supported fixed-string operations before and after the A1 memory-safety change.</summary>
[MemoryDiagnoser]
[GenericTypeArguments(typeof(FixedString8))]
[GenericTypeArguments(typeof(FixedString16))]
[GenericTypeArguments(typeof(FixedString32))]
[GenericTypeArguments(typeof(FixedString64))]
[GenericTypeArguments(typeof(FixedString128))]
public class FixedStringBenchmarks<T> where T : struct, IFixedString
{
    private byte[] _valueBytes = null!;
    private byte[] _json = null!;
    private ReadOnlySequence<byte> _segmented;
    private readonly Model _target = new();
    private T _value = default;
    private readonly ArrayBufferWriter<byte> _output = new(256);
    private Utf8JsonWriter _writer = null!;

    /// <summary>Creates full-capacity ASCII values, input segments and a reusable writer outside measurements.</summary>
    [GlobalSetup]
    public void Setup()
    {
        string expected = new('x', T.Capacity);
        _valueBytes = Encoding.UTF8.GetBytes(expected);
        _json = Encoding.UTF8.GetBytes("{\"Value\":\"" + expected + "\"}");
        int split = "{\"Value\":\"".Length + T.Capacity / 2;
        var first = new Segment(_json.AsMemory(0, split));
        var last = first.Append(_json.AsMemory(split));
        _segmented = new ReadOnlySequence<byte>(first, 0, last, last.Memory.Length);
        _writer = new Utf8JsonWriter(_output);
        PopulateContiguous();
        if (_target.Value.ToString() != expected) throw new InvalidDataException("Contiguous fixed-string result differs.");
        PopulateSegmented();
        if (_target.Value.ToString() != expected) throw new InvalidDataException("Segmented fixed-string result differs.");
        Serialize();
        using var document = JsonDocument.Parse(_output.WrittenMemory);
        if (document.RootElement.GetProperty("Value").GetString() != expected) throw new InvalidDataException("Fixed-string writer result differs.");
        SetAndHash();
        if (_value.ToString() != expected) throw new InvalidDataException("Fixed-string Set result differs.");
    }

    /// <summary>Populates a prepared object from one contiguous JSON buffer.</summary>
    [Benchmark]
    public int PopulateContiguous()
    {
        JsonPopulator.Populate(_json, _target);
        return _target.Value.Length;
    }

    /// <summary>Populates the same object with the string split in the middle of its UTF-8 token.</summary>
    [Benchmark]
    public int PopulateSegmented()
    {
        JsonPopulator.Populate(_segmented, _target);
        return _target.Value.Length;
    }

    /// <summary>Writes the fixed-string property with the same reused buffer and validating writer.</summary>
    [Benchmark]
    public int Serialize()
    {
        _output.Clear();
        _writer.Reset(_output);
        JsonPushulator.Push(_target, _writer);
        _writer.Flush();
        return _output.WrittenCount;
    }

    /// <summary>Copies an existing byte span into the inline buffer, then reads all valid bytes for hashing.</summary>
    [Benchmark]
    public int SetAndHash()
    {
        _value.Set(_valueBytes);
        return _value.GetHashCode();
    }

    /// <summary>Disposes the reusable writer after the benchmark.</summary>
    [GlobalCleanup]
    public void Cleanup() => _writer.Dispose();

    /// <summary>Identical JSON shape for each closed fixed-string type.</summary>
    public sealed class Model
    {
        /// <summary>Fixed-string value being populated and written.</summary>
        public T Value { get; set; }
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
