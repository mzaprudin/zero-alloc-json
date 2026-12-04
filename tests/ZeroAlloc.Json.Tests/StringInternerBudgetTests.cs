using System.Text;
using System.Text.Json;
using GapSonar.Core.Shared.Infrastructure.Serialization;

namespace GapSonar.TransportLab.Tests;

/// <summary>Retention budgets apply to direct callers and parser delegates, including concurrent misses.</summary>
public sealed class StringInternerBudgetTests
{
    /// <summary>Old construction remains available and the shared instance uses the same finite defaults.</summary>
    [Fact]
    public void ParameterlessAndGlobalInternerUseFiniteDefaults()
    {
        Assert.NotNull(typeof(SimpleStringInterner).GetConstructor(Type.EmptyTypes));
        foreach (SimpleStringInterner interner in new[] { new SimpleStringInterner(), Shared.GlobalInterner })
        {
            Assert.Equal(16_384, interner.MaxEntries);
            Assert.Equal(1_048_576L, interner.MaxRetainedChars);
            Assert.Equal(4096, interner.MaxStringLength);
        }
    }

    /// <summary>Invalid budgets fail before use; large representable budgets need no large allocation.</summary>
    [Fact]
    public void ConstructorRejectsNegativeBudgets()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new SimpleStringInterner(-1, 1, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new SimpleStringInterner(1, -1, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new SimpleStringInterner(1, 1, -1));
        var large = new SimpleStringInterner(int.MaxValue, long.MaxValue, int.MaxValue);
        large.Intern("ok");
        Assert.Equal(new StringInternerStatistics(1, 2), large.GetStatistics());
    }

    /// <summary>Filling the entry budget stops retention but preserves canonical hits.</summary>
    [Fact]
    public void EntryBudgetAllowsExactFillAndHitsAfterSaturation()
    {
        var interner = new SimpleStringInterner(2, 100, 100);
        string first = interner.Intern("first");
        string second = interner.Intern("second");
        string rejected = interner.Intern("third");
        Assert.Equal("third", rejected);
        Assert.NotSame(rejected, interner.Intern("third"));
        Assert.Same(first, interner.Intern("first"));
        Assert.Same(second, interner.Intern("second"));
        Assert.Equal(new StringInternerStatistics(2, 11), interner.GetStatistics());
    }

    /// <summary>Aggregate accounting uses UTF-16 code units and includes exact-boundary values.</summary>
    [Fact]
    public void AggregateBudgetCountsUtf16AndDoesNotRetainRejectedValues()
    {
        var interner = new SimpleStringInterner(10, 5, 10);
        string first = interner.Intern("Ж🙂"); // Three UTF-16 code units, six UTF-8 bytes.
        string second = interner.Intern("ab");
        string rejected = interner.Intern("x");
        Assert.Equal("x", rejected);
        Assert.NotSame(rejected, interner.Intern("x"));
        Assert.Same(first, interner.Intern("Ж🙂"));
        Assert.Same(second, interner.Intern("ab"));
        Assert.Equal(new StringInternerStatistics(2, 5), interner.GetStatistics());
    }

    /// <summary>A too-long string does not consume any budget needed by a later shorter value.</summary>
    [Fact]
    public void PerValueBudgetAllowsBoundaryAndLeavesRoomAfterRejection()
    {
        var interner = new SimpleStringInterner(3, 10, 3);
        string rejected = interner.Intern("long");
        Assert.NotSame(rejected, interner.Intern("long"));
        Assert.Equal(default, interner.GetStatistics());
        string retained = interner.Intern("🙂x");
        Assert.Same(retained, interner.Intern("🙂x"));
        Assert.Equal(new StringInternerStatistics(1, 3), interner.GetStatistics());
    }

    /// <summary>Explicit zero budgets have deterministic retention semantics, including empty input.</summary>
    [Fact]
    public void ZeroEntryBudgetDisablesRetentionAndZeroCharacterBudgetAllowsEmptyOnly()
    {
        var disabled = new SimpleStringInterner(0, 100, 100);
        string value = disabled.Intern("hello");
        Assert.NotSame(value, disabled.Intern("hello"));
        disabled.Intern(ReadOnlySpan<char>.Empty);
        Assert.Equal(default, disabled.GetStatistics());

        foreach (SimpleStringInterner emptyOnly in new[]
                 { new SimpleStringInterner(2, 0, 4), new SimpleStringInterner(2, 10, 0) })
        {
            Assert.Equal(string.Empty, emptyOnly.Intern(ReadOnlySpan<char>.Empty));
            string uncached = emptyOnly.Intern("a");
            Assert.NotSame(uncached, emptyOnly.Intern("a"));
            Assert.Equal(new StringInternerStatistics(1, 0), emptyOnly.GetStatistics());
        }
    }

    /// <summary>Distinct concurrent inputs cannot overshoot either an entry or a character limit.</summary>
    [Theory]
    [InlineData(7, 100, 7)]
    [InlineData(100, 21, 7)]
    public void ConcurrentUniqueValuesRespectBudgets(int entries, long chars, int expectedCount)
    {
        var interner = new SimpleStringInterner(entries, chars, 3);
        string[] values = Enumerable.Range(0, 256).Select(i => i.ToString("D3", System.Globalization.CultureInfo.InvariantCulture)).ToArray();
        var results = new string[values.Length];
        Parallel.For(0, values.Length, i =>
        {
            results[i] = interner.Intern(values[i]);
            StringInternerStatistics snapshot = interner.GetStatistics();
            Assert.InRange(snapshot.EntryCount, 0, entries);
            Assert.InRange(snapshot.RetainedChars, 0, chars);
            Assert.Equal(snapshot.EntryCount * 3L, snapshot.RetainedChars);
        });
        Assert.Equal(new StringInternerStatistics(expectedCount, expectedCount * 3L), interner.GetStatistics());
        int retained = 0;
        for (int i = 0; i < values.Length; i++)
        {
            Assert.Equal(values[i], results[i]);
            if (ReferenceEquals(results[i], interner.Intern(values[i]))) retained++;
        }
        Assert.Equal(expectedCount, retained);
    }

    /// <summary>Racing same-value misses retain one canonical instance and account it once.</summary>
    [Fact]
    public void ConcurrentSameValueKeepsOneEntryAndSubsequentHits()
    {
        var interner = new SimpleStringInterner(1, 4, 4);
        var results = new string[256];
        Parallel.For(0, results.Length, i => results[i] = interner.Intern("same"));
        foreach (string result in results) Assert.Same(results[0], result);
        interner.Intern("else");
        Assert.Same(results[0], interner.Intern("same"));
        Assert.Equal(new StringInternerStatistics(1, 4), interner.GetStatistics());
    }

    /// <summary>An insertion exception returns unused budget or accounts a published node, without inducing OOM.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void InsertionExceptionReconcilesBudgetWithActualPublication(bool publishBeforeThrow)
    {
        var interner = new SimpleStringInterner(1, 3, 3);
        var failure = new InvalidOperationException("simulated insertion failure");
        string? published = null;
        InvalidOperationException actual = Assert.Throws<InvalidOperationException>(() => interner.Intern("one", (pool, value) =>
        {
            if (publishBeforeThrow)
            {
                Assert.True(pool.TryAdd(value, value));
                published = value;
            }
            throw failure;
        }));
        Assert.Same(failure, actual);
        Assert.Equal(publishBeforeThrow ? new StringInternerStatistics(1, 3) : default, interner.GetStatistics());

        string next = interner.Intern("two");
        if (publishBeforeThrow)
        {
            Assert.Same(published, interner.Intern("one"));
            Assert.NotSame(next, interner.Intern("two"));
        }
        else Assert.Same(next, interner.Intern("two"));
        Assert.Equal(new StringInternerStatistics(1, 3), interner.GetStatistics());
    }

    /// <summary>JSON decode budgets and cache retention budgets remain independent.</summary>
    [Fact]
    public void JsonDecodeCanReturnAllowedValueWithoutRetainingIt()
    {
        var interner = new SimpleStringInterner(1, 3, 3);
        byte[] json = Encoding.UTF8.GetBytes("\"long\"");
        var reader = new Utf8JsonReader(json);
        Assert.True(reader.Read());
        Assert.Equal("long", interner.GetStringInterned(ref reader, new JsonReadLimits(maxTokenBytes: 4)));
        Assert.Equal(default, interner.GetStatistics());
        Assert.Equal("ok", interner.Intern("ok"));
        Assert.Equal(new StringInternerStatistics(1, 2), interner.GetStatistics());
    }
}
