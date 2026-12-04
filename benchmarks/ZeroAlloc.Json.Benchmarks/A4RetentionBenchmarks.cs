using System.Globalization;
using BenchmarkDotNet.Attributes;
using GapSonar.Core.Shared;
using GapSonar.Core.Shared.Infrastructure.Collections;

namespace GapSonar.TransportLab.Benchmarks;

/// <summary>Isolates cache retention and preallocated collection costs with the same source on both revisions.</summary>
[MemoryDiagnoser]
public class A4RetentionBenchmarks
{
    /// <summary>Batch size used to normalize construction-plus-insertion and list costs per item.</summary>
    private const int BatchSize = 128;
    /// <summary>A4's default entry budget; the baseline has no retention limit.</summary>
    private const int RetainedEntryCount = 16_384;
    private const string WarmedValue = "warmed-symbol";
    private const string RepeatedAfterSaturation = "candidate-after-entry-budget";

    private SimpleStringInterner _hitInterner = null!;
    private SimpleStringInterner _saturatedInterner = null!;
    private FastList<int> _list = null!;
    private string[] _newValues = null!;

    /// <summary>Prepares all inputs and verifies returned content and list state outside measurements.</summary>
    [GlobalSetup]
    public void Setup()
    {
        _hitInterner = new SimpleStringInterner();
        string canonical = _hitInterner.Intern(WarmedValue);
        if (!ReferenceEquals(canonical, _hitInterner.Intern(WarmedValue)))
            throw new InvalidDataException("Warmed cache does not return the retained instance.");

        _newValues = new string[BatchSize];
        for (int i = 0; i < _newValues.Length; i++)
            _newValues[i] = "batch-" + i.ToString("D3", CultureInfo.InvariantCulture);
        if (NewStringsBatch128() != BatchSize * _newValues[0].Length)
            throw new InvalidDataException("New-string batch content differs.");

        _saturatedInterner = new SimpleStringInterner();
        for (int i = 0; i < RetainedEntryCount; i++)
        {
            string value = "retained-" + i.ToString("D5", CultureInfo.InvariantCulture);
            if (!string.Equals(value, _saturatedInterner.Intern(value), StringComparison.Ordinal))
                throw new InvalidDataException("Saturation preparation changed a value.");
        }
        // The baseline retains this candidate; A4 returns it without retaining it. Both are intentional.
        if (!string.Equals(RepeatedAfterSaturation, _saturatedInterner.Intern(RepeatedAfterSaturation), StringComparison.Ordinal) ||
            !string.Equals(RepeatedAfterSaturation, SaturatedRepeatedValues(), StringComparison.Ordinal))
            throw new InvalidDataException("Saturated cache changed returned content.");

        _list = new FastList<int>(BatchSize);
        if (PreallocatedFastList() != BatchSize * (BatchSize - 1) / 2 || _list.Count != BatchSize || _list.Capacity != BatchSize)
            throw new InvalidDataException("Preallocated list batch differs.");
        for (int i = 0; i < BatchSize; i++)
            if (_list[i] != i) throw new InvalidDataException("Preallocated list item differs.");
    }

    /// <summary>Returns an already retained value; setup pays all allocations.</summary>
    [Benchmark]
    public string Hit() => _hitInterner.Intern(WarmedValue);

    /// <summary>Creates one cache and inserts 128 distinct precreated inputs; includes cache construction.</summary>
    [Benchmark(OperationsPerInvoke = BatchSize)]
    public int NewStringsBatch128()
    {
        var interner = new SimpleStringInterner();
        int length = 0;
        for (int i = 0; i < _newValues.Length; i++)
            length += interner.Intern(_newValues[i]).Length;
        return length;
    }

    /// <summary>Repeats one candidate after filling A4's entry budget: old hit versus new uncached allocation.</summary>
    [Benchmark]
    public string SaturatedRepeatedValues() => _saturatedInterner.Intern(RepeatedAfterSaturation);

    /// <summary>Resets Count and writes 128 integer slots, without growth or deep-reset work.</summary>
    [Benchmark(OperationsPerInvoke = BatchSize)]
    public int PreallocatedFastList()
    {
        _list.Clear();
        int sum = 0;
        for (int i = 0; i < BatchSize; i++)
        {
            ref int item = ref _list.AddAndGetRef();
            item = i;
            sum += item;
        }
        return sum;
    }
}
