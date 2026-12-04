using System.Buffers;
using System.Text;
using System.Text.Json;
using BenchmarkDotNet.Attributes;
using GapSonar.Core.Shared.Infrastructure.Serialization;

namespace GapSonar.TransportLab.Benchmarks;

/// <summary>Compares supported dense Int32 enum operations across the A2 change.</summary>
[MemoryDiagnoser]
public class EnumBenchmarks
{
    private byte[] _numeric = null!;
    private byte[] _quotedNumeric = null!;
    private byte[] _name = null!;
    private ReadOnlySequence<byte> _numericSegments;
    private ReadOnlySequence<byte> _quotedNumericSegments;
    private ReadOnlySequence<byte> _nameSegments;
    private readonly Model _target = new();
    private readonly Model _writeValue = new() { Value = DenseState.Active };
    private readonly ArrayBufferWriter<byte> _output = new(256);
    private Utf8JsonWriter _writer = null!;

    /// <summary>Prepares inputs and validates every measured operation before timing.</summary>
    [GlobalSetup]
    public void Setup()
    {
        _numeric = Encoding.UTF8.GetBytes("{\"Value\":12}");
        _quotedNumeric = Encoding.UTF8.GetBytes("{\"Value\":\"12\"}");
        _name = Encoding.UTF8.GetBytes("{\"Value\":\"Active\"}");
        _numericSegments = Split(_numeric, 10);
        _quotedNumericSegments = Split(_quotedNumeric, 11);
        _nameSegments = Split(_name, 13);
        _writer = new Utf8JsonWriter(_output);

        Check(PopulateNumericContiguous);
        Check(PopulateNumericSegmented);
        Check(PopulateQuotedNumericContiguous);
        Check(PopulateQuotedNumericSegmented);
        Check(PopulateNameContiguous);
        Check(PopulateNameSegmented);
        WriteKnownName();
        var expected = Encoding.UTF8.GetBytes("{\"Value\":\"Active\"}");
        CheckOutput(expected);
    }

    private void Check(Func<DenseState> operation)
    {
        _target.Value = DenseState.Unknown;
        if (operation() != DenseState.Active)
            throw new InvalidDataException("Enum population result differs.");
    }

    private void CheckOutput(ReadOnlySpan<byte> expected)
    {
        if (!expected.SequenceEqual(_output.WrittenSpan))
            throw new InvalidDataException("Enum writer bytes differ.");
        using var document = JsonDocument.Parse(_output.WrittenMemory);
        if (document.RootElement.GetProperty("Value").GetString() != "Active")
            throw new InvalidDataException("Enum writer value differs.");
    }

    /// <summary>Reads an in-range known number into a reused model.</summary>
    [Benchmark]
    public DenseState PopulateNumericContiguous()
    {
        JsonPopulator.Populate(_numeric, _target);
        return _target.Value;
    }

    /// <summary>Reads the same numeric token split between its two digits.</summary>
    [Benchmark]
    public DenseState PopulateNumericSegmented()
    {
        JsonPopulator.Populate(_numericSegments, _target);
        return _target.Value;
    }

    /// <summary>Reads a fully valid quoted number into a reused model.</summary>
    [Benchmark]
    public DenseState PopulateQuotedNumericContiguous()
    {
        JsonPopulator.Populate(_quotedNumeric, _target);
        return _target.Value;
    }

    /// <summary>Reads the same quoted numeric token split between its digits.</summary>
    [Benchmark]
    public DenseState PopulateQuotedNumericSegmented()
    {
        JsonPopulator.Populate(_quotedNumericSegments, _target);
        return _target.Value;
    }

    /// <summary>Reads an exact declared name into a reused model.</summary>
    [Benchmark]
    public DenseState PopulateNameContiguous()
    {
        JsonPopulator.Populate(_name, _target);
        return _target.Value;
    }

    /// <summary>Reads the same declared name split inside its UTF-8 token.</summary>
    [Benchmark]
    public DenseState PopulateNameSegmented()
    {
        JsonPopulator.Populate(_nameSegments, _target);
        return _target.Value;
    }

    /// <summary>Writes a declared name using the warmed cache and reused writer/buffer.</summary>
    [Benchmark]
    public int WriteKnownName()
    {
        ResetWriter();
        JsonPushulator.Push(_writeValue, _writer);
        _writer.Flush();
        return _output.WrittenCount;
    }

    private void ResetWriter()
    {
        _output.Clear();
        _writer.Reset(_output);
    }

    /// <summary>Disposes the reusable writer after the benchmark.</summary>
    [GlobalCleanup]
    public void Cleanup() => _writer.Dispose();

    /// <summary>Dense, small Int32 range deliberately supported by both revisions.</summary>
    public enum DenseState : int
    {
        Unknown, One, Two, Three, Four, Five, Six, Seven, Eight, Nine, Ten, Eleven, Active
    }

    /// <summary>Same property shape for both readers and writers.</summary>
    public sealed class Model
    {
        /// <summary>Enum value populated or serialized by a benchmark.</summary>
        public DenseState Value { get; set; }
    }

    private static ReadOnlySequence<byte> Split(byte[] bytes, int position)
    {
        var first = new Segment(bytes.AsMemory(0, position));
        var last = first.Append(bytes.AsMemory(position));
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
