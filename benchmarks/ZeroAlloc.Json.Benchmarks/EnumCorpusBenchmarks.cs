using System.Buffers;
using System.Buffers.Binary;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using BenchmarkDotNet.Attributes;
using GapSonar.Core.Shared.Infrastructure.Serialization;
using State13 = GapSonar.TransportLab.Benchmarks.EnumBenchmarks.DenseState;

namespace GapSonar.TransportLab.Benchmarks;

/// <summary>
/// Synthetic uniform corpus, not an estimate of a production traffic mix. Every name
/// receives equal weight in six combinations: exact name, ASCII lower-case name or
/// quoted integer, each contiguous and segmented. Fixed shuffled order and complete
/// small/large enum cross-product prevent a single early name from dominating.
/// </summary>
[MemoryDiagnoser]
public class EnumCorpusBenchmarks
{
    private const int SmallCount = 13;
    private const int LargeCount = 64;
    private const int VariantCount = 6;
    private const uint ShuffleSeed = 0x5EED2026;

    /// <summary>One operation is one complete JSON document; mixed documents contain two enums.</summary>
    public const int DocumentsPerBatch = SmallCount * LargeCount * VariantCount;

    private PreparedInput[] _smallInputs = null!;
    private PreparedInput[] _largeInputs = null!;
    private PreparedInput[] _mixedInputs = null!;
    private readonly SmallModel _smallTarget = new();
    private readonly LargeModel _largeTarget = new();
    private readonly MixedModel _mixedTarget = new();

    /// <summary>SHA-256 of scenario, ordered bytes, layout, and expected numeric values; available after Setup.</summary>
    public string CorpusSha256 { get; private set; } = string.Empty;

    /// <summary>SHA-256 of the per-name/per-variant coverage description; available after Setup.</summary>
    public string CoverageSha256 { get; private set; } = string.Empty;

    /// <summary>Reproducible seed and observed per-name counts, suitable for retaining with measurement evidence.</summary>
    public string CoverageSummary { get; private set; } = string.Empty;

    /// <summary>Builds all input/sequence storage and independently verifies every reset target and batch checksum.</summary>
    [GlobalSetup]
    public void Setup()
    {
        string[] smallNames = Enum.GetNames<State13>();
        string[] largeNames = Enum.GetNames<State64>();
        if (smallNames.Length != SmallCount || largeNames.Length != LargeCount)
            throw new InvalidDataException("Enum corpus cardinality changed.");

        var order = new int[DocumentsPerBatch];
        for (int i = 0; i < order.Length; i++) order[i] = i;
        Shuffle(order);
        _smallInputs = new PreparedInput[DocumentsPerBatch];
        _largeInputs = new PreparedInput[DocumentsPerBatch];
        _mixedInputs = new PreparedInput[DocumentsPerBatch];
        var smallCoverage = new int[SmallCount, VariantCount];
        var largeCoverage = new int[LargeCount, VariantCount];
        long expectedSmall = 0, expectedLarge = 0, expectedMixed = 0;

        for (int i = 0; i < order.Length; i++)
        {
            int variant = order[i] % VariantCount;
            int pair = order[i] / VariantCount;
            int small = pair / LargeCount;
            int large = pair % LargeCount;
            // Validate numeric/name mapping independently from the generated JSON.
            if ((int)Enum.Parse<State13>(smallNames[small]) != small || (int)Enum.Parse<State64>(largeNames[large]) != large)
                throw new InvalidDataException("Enum corpus must be dense and alias-free.");
            string smallToken = Token(smallNames[small], small, variant / 2);
            string largeToken = Token(largeNames[large], large, variant / 2);
            bool segmented = (variant & 1) != 0;
            _smallInputs[i] = Prepare("{\"Value\":" + smallToken + "}", segmented, small, large, variant, smallToken);
            _largeInputs[i] = Prepare("{\"Value\":" + largeToken + "}", segmented, small, large, variant, largeToken);
            int count = small * LargeCount + large;
            string mixed = string.Create(CultureInfo.InvariantCulture,
                $"{{\"Small\":{smallToken},\"Large\":{largeToken},\"Count\":{count},\"Price\":{count}.25,\"Enabled\":{((count & 1) == 0 ? "true" : "false")},\"Stamp\":{1_700_000_000_000L + count}}}");
            // Both enum tokens cross a boundary in segmented mixed documents.
            _mixedInputs[i] = Prepare(mixed, segmented, small, large, variant, smallToken, largeToken);
            smallCoverage[small, variant]++;
            largeCoverage[large, variant]++;

            ValidateSmall(_smallInputs[i]);
            ValidateLarge(_largeInputs[i]);
            ValidateMixed(_mixedInputs[i]);
            expectedSmall = unchecked(expectedSmall * 31 + small);
            expectedLarge = unchecked(expectedLarge * 31 + large);
            expectedMixed = unchecked(expectedMixed * 31 + small);
            expectedMixed = unchecked(expectedMixed * 31 + large);
            expectedMixed = unchecked(expectedMixed * 31 + count);
            expectedMixed = unchecked(expectedMixed * 31 + count * 4 + 1);
            expectedMixed = unchecked(expectedMixed * 31 + ((count & 1) == 0 ? 1 : 0));
            expectedMixed = unchecked(expectedMixed * 31 + 1_700_000_000_000L + count);
        }

        CoverageSummary = BuildCoverage(smallNames, largeNames, smallCoverage, largeCoverage);
        CoverageSha256 = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(CoverageSummary))).ToLowerInvariant();
        using var fingerprint = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        AppendFingerprint(fingerprint, "Uniform13", _smallInputs);
        AppendFingerprint(fingerprint, "Uniform64", _largeInputs);
        AppendFingerprint(fingerprint, "MixedDocument", _mixedInputs);
        CorpusSha256 = Convert.ToHexString(fingerprint.GetHashAndReset()).ToLowerInvariant();

        if (Uniform13() != expectedSmall || Uniform64() != expectedLarge || MixedDocument() != expectedMixed)
            throw new InvalidDataException("Enum corpus batch checksum differs.");
    }

    /// <summary>4992 one-enum documents; each of 13 names appears 384 times, 64 times per variant.</summary>
    [Benchmark(OperationsPerInvoke = DocumentsPerBatch)]
    public long Uniform13()
    {
        long checksum = 0;
        for (int i = 0; i < _smallInputs.Length; i++)
        {
            Populate(in _smallInputs[i], _smallTarget);
            checksum = unchecked(checksum * 31 + (int)_smallTarget.Value);
        }
        return checksum;
    }

    /// <summary>4992 one-enum documents; each of 64 names appears 78 times, 13 times per variant.</summary>
    [Benchmark(OperationsPerInvoke = DocumentsPerBatch)]
    public long Uniform64()
    {
        long checksum = 0;
        for (int i = 0; i < _largeInputs.Length; i++)
        {
            Populate(in _largeInputs[i], _largeTarget);
            checksum = unchecked(checksum * 31 + (int)_largeTarget.Value);
        }
        return checksum;
    }

    /// <summary>
    /// 4992 full six-property documents, with two enum reads and int/decimal/bool/long
    /// fields each. Each enum pair has all six equal-weight synthetic input variants.
    /// Time and allocations are normalized per document, not per enum token.
    /// </summary>
    [Benchmark(OperationsPerInvoke = DocumentsPerBatch)]
    public long MixedDocument()
    {
        long checksum = 0;
        for (int i = 0; i < _mixedInputs.Length; i++)
        {
            Populate(in _mixedInputs[i], _mixedTarget);
            checksum = unchecked(checksum * 31 + (int)_mixedTarget.Small);
            checksum = unchecked(checksum * 31 + (int)_mixedTarget.Large);
            checksum = unchecked(checksum * 31 + _mixedTarget.Count);
            checksum = unchecked(checksum * 31 + (long)(_mixedTarget.Price * 4));
            checksum = unchecked(checksum * 31 + (_mixedTarget.Enabled ? 1 : 0));
            checksum = unchecked(checksum * 31 + _mixedTarget.Stamp);
        }
        return checksum;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Populate<T>(in PreparedInput input, T target) where T : class
    {
        if (input.Segmented) JsonPopulator.Populate(input.Sequence, target);
        else JsonPopulator.Populate(input.Bytes, target);
    }

    private void ValidateSmall(in PreparedInput input)
    {
        ValidateLayout(in input, expectedEnumTokens: 1);
        using var doc = JsonDocument.Parse(input.Bytes);
        if (doc.RootElement.EnumerateObject().Count() != 1 || ReadEnum<State13>(doc.RootElement.GetProperty("Value")) != (State13)input.Small)
            throw new InvalidDataException("Independent 13-name corpus oracle differs.");
        _smallTarget.Value = (State13)(-1);
        Populate(in input, _smallTarget);
        if (_smallTarget.Value != (State13)input.Small) throw new InvalidDataException("13-name corpus result differs.");
    }

    private void ValidateLarge(in PreparedInput input)
    {
        ValidateLayout(in input, expectedEnumTokens: 1);
        using var doc = JsonDocument.Parse(input.Bytes);
        if (doc.RootElement.EnumerateObject().Count() != 1 || ReadEnum<State64>(doc.RootElement.GetProperty("Value")) != (State64)input.Large)
            throw new InvalidDataException("Independent 64-name corpus oracle differs.");
        _largeTarget.Value = (State64)(-1);
        Populate(in input, _largeTarget);
        if (_largeTarget.Value != (State64)input.Large) throw new InvalidDataException("64-name corpus result differs.");
    }

    private void ValidateMixed(in PreparedInput input)
    {
        ValidateLayout(in input, expectedEnumTokens: 2);
        int count = input.Small * LargeCount + input.Large;
        bool enabled = (count & 1) == 0;
        using var doc = JsonDocument.Parse(input.Bytes);
        var root = doc.RootElement;
        if (root.EnumerateObject().Count() != 6 || ReadEnum<State13>(root.GetProperty("Small")) != (State13)input.Small ||
            ReadEnum<State64>(root.GetProperty("Large")) != (State64)input.Large || root.GetProperty("Count").GetInt32() != count ||
            root.GetProperty("Price").GetDecimal() != count + 0.25m || root.GetProperty("Enabled").GetBoolean() != enabled ||
            root.GetProperty("Stamp").GetInt64() != 1_700_000_000_000L + count)
            throw new InvalidDataException("Independent mixed-document corpus oracle differs.");
        _mixedTarget.Small = (State13)(-1);
        _mixedTarget.Large = (State64)(-1);
        _mixedTarget.Count = int.MinValue;
        _mixedTarget.Price = decimal.MinValue;
        _mixedTarget.Enabled = !enabled;
        _mixedTarget.Stamp = long.MinValue;
        Populate(in input, _mixedTarget);
        if (_mixedTarget.Small != (State13)input.Small || _mixedTarget.Large != (State64)input.Large ||
            _mixedTarget.Count != count || _mixedTarget.Price != count + 0.25m || _mixedTarget.Enabled != enabled ||
            _mixedTarget.Stamp != 1_700_000_000_000L + count)
            throw new InvalidDataException("Mixed-document corpus result differs.");
    }

    private static void ValidateLayout(in PreparedInput input, int expectedEnumTokens)
    {
        var reader = new Utf8JsonReader(input.Sequence);
        int tokens = 0;
        while (reader.Read())
        {
            if (reader.TokenType != JsonTokenType.String) continue;
            if (reader.HasValueSequence != input.Segmented)
                throw new InvalidDataException("Corpus enum token does not have the promised layout.");
            tokens++;
        }
        if (tokens != expectedEnumTokens) throw new InvalidDataException("Corpus enum token count differs.");
    }

    private static T ReadEnum<T>(JsonElement token) where T : struct, Enum
    {
        if (token.ValueKind != JsonValueKind.String || !Enum.TryParse<T>(token.GetString(), ignoreCase: true, out var value))
            throw new InvalidDataException("Independent enum oracle rejected a corpus token.");
        return value;
    }

    private static string Token(string name, int value, int form) => form switch
    {
        0 => '"' + name + '"',
        1 => '"' + name.ToLowerInvariant() + '"', // Every declared name starts uppercase, forcing fallback.
        // Two digits ensure even 0..9 can be split inside the decoded integer token.
        2 => '"' + value.ToString("D2", CultureInfo.InvariantCulture) + '"',
        _ => throw new ArgumentOutOfRangeException(nameof(form)),
    };

    private static PreparedInput Prepare(string json, bool segmented, int small, int large, int variant, params string[] tokens)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(json);
        if (!segmented) return new(bytes, new ReadOnlySequence<byte>(bytes), false, small, large, variant);
        int offset = 0;
        Segment? first = null;
        Segment? current = null;
        int searchStart = 0;
        foreach (string token in tokens)
        {
            int start = json.IndexOf(token, searchStart, StringComparison.Ordinal);
            if (start < 0 || token.Length < 4) throw new InvalidDataException("Corpus segment must split token contents.");
            int split = start + 1 + (token.Length - 2) / 2;
            var memory = bytes.AsMemory(offset, split - offset);
            if (first is null) first = current = new Segment(memory);
            else current = current!.Append(memory);
            offset = split;
            searchStart = start + token.Length;
        }
        current = current!.Append(bytes.AsMemory(offset));
        return new(bytes, new ReadOnlySequence<byte>(first!, 0, current, current.Memory.Length), true, small, large, variant);
    }

    private static string BuildCoverage(string[] smallNames, string[] largeNames, int[,] small, int[,] large)
    {
        var result = new StringBuilder($"seed={ShuffleSeed:X8}; documents={DocumentsPerBatch}; variants=exact-contiguous,exact-segmented,ascii-ignore-case-contiguous,ascii-ignore-case-segmented,quoted-integer-D2-contiguous,quoted-integer-D2-segmented; quoted integers use at least two digits (00..09 for 0..9) so every segmented value crosses a boundary\n");
        Append(smallNames, small, LargeCount);
        Append(largeNames, large, SmallCount);
        return result.ToString();

        void Append(string[] names, int[,] counts, int expected)
        {
            for (int i = 0; i < names.Length; i++)
            {
                result.Append(names.Length).Append(':').Append(names[i]);
                for (int variant = 0; variant < VariantCount; variant++)
                {
                    if (counts[i, variant] != expected) throw new InvalidDataException("Enum corpus is not uniform.");
                    result.Append(':').Append(counts[i, variant]);
                }
                result.Append('\n');
            }
        }
    }

    private static void AppendFingerprint(IncrementalHash hash, string scenario, PreparedInput[] inputs)
    {
        hash.AppendData(Encoding.ASCII.GetBytes(scenario));
        Span<byte> metadata = stackalloc byte[16];
        foreach (ref readonly var input in inputs.AsSpan())
        {
            BinaryPrimitives.WriteInt32LittleEndian(metadata, input.Bytes.Length);
            BinaryPrimitives.WriteInt32LittleEndian(metadata[4..], input.Small);
            BinaryPrimitives.WriteInt32LittleEndian(metadata[8..], input.Large);
            BinaryPrimitives.WriteInt32LittleEndian(metadata[12..], input.Variant);
            hash.AppendData(metadata);
            hash.AppendData(input.Bytes);
            foreach (var segment in input.Sequence)
            {
                BinaryPrimitives.WriteInt32LittleEndian(metadata, segment.Length);
                hash.AppendData(metadata[..4]);
            }
            metadata[..4].Clear();
            hash.AppendData(metadata[..4]);
        }
    }

    private static void Shuffle(int[] values)
    {
        uint state = ShuffleSeed;
        for (int i = values.Length - 1; i > 0; i--)
        {
            state ^= state << 13;
            state ^= state >> 17;
            state ^= state << 5;
            int other = (int)(state % (uint)(i + 1));
            (values[i], values[other]) = (values[other], values[i]);
        }
    }

    private readonly record struct PreparedInput(byte[] Bytes, ReadOnlySequence<byte> Sequence, bool Segmented, int Small, int Large, int Variant);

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

    /// <summary>Dense Int32 enum with 64 distinct uppercase-prefixed names and no aliases.</summary>
    public enum State64
    {
        State00, State01, State02, State03, State04, State05, State06, State07,
        State08, State09, State10, State11, State12, State13, State14, State15,
        State16, State17, State18, State19, State20, State21, State22, State23,
        State24, State25, State26, State27, State28, State29, State30, State31,
        State32, State33, State34, State35, State36, State37, State38, State39,
        State40, State41, State42, State43, State44, State45, State46, State47,
        State48, State49, State50, State51, State52, State53, State54, State55,
        State56, State57, State58, State59, State60, State61, State62, State63,
    }

    /// <summary>Single enum13 property, sharing the enum in the unchanged legacy harness.</summary>
    public sealed class SmallModel { public State13 Value { get; set; } }

    /// <summary>Single enum64 property.</summary>
    public sealed class LargeModel { public State64 Value { get; set; } }

    /// <summary>Full small document with independently checked ordinary fields and both enum widths.</summary>
    public sealed class MixedModel
    {
        public State13 Small { get; set; }
        public State64 Large { get; set; }
        public int Count { get; set; }
        public decimal Price { get; set; }
        public bool Enabled { get; set; }
        public long Stamp { get; set; }
    }
}
