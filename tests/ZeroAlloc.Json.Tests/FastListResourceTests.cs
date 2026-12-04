using GapSonar.Core.Shared.Infrastructure.Serialization;

namespace GapSonar.TransportLab.Tests;

/// <summary>Owner limits, storage publication and reusable-element reset guarantees.</summary>
public sealed class FastListResourceTests
{
    [Fact]
    public void Constructors_ValidateBeforeAllocation_AndPreserveDefaultPolicy()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new FastList<int>(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new FastList<int>(0, -1, true));
        Assert.Throws<ArgumentOutOfRangeException>(() => new FastList<int>(2, 1, true));
        Assert.Throws<ArgumentOutOfRangeException>(() => new FastList<int>(0, int.MaxValue, true));
        var ordinary = new FastList<int>(0);
        Assert.Equal(4096, ordinary.MaxCapacity);
        Assert.True(ordinary.AllowGrowth);
        Assert.Equal(4097, new FastList<int>(4097).MaxCapacity);
    }

    [Fact]
    public void Growth_FromZero_ClampsFinalStep_AndRejectsBeforeCountChanges()
    {
        var list = new FastList<int>(0, 5, true);
        for (int i = 0; i < 4; i++) list.Add(i);
        Assert.Equal(4, list.Capacity);
        list.AddAndGetRef() = 4;
        Assert.Equal(5, list.Capacity);
        Assert.Equal(5, list.Count);
        Assert.Throws<InvalidOperationException>(() => list.Add(99));
        Assert.Throws<InvalidOperationException>(() => { list.AddAndGetRef(); });
        Assert.Equal(5, list.Count);
        Assert.Equal(4, list[4]);
    }

    [Fact]
    public void DefaultGrowth_StopsAt4096()
    {
        var list = new FastList<int>(0);
        for (int i = 0; i < 4096; i++) list.Add(i);
        Assert.Throws<InvalidOperationException>(() => list.Add(4096));
        Assert.Equal(4096, list.Capacity);
        Assert.Equal(4096, list.Count);
    }

    [Fact]
    public void FixedStorage_RejectsGrowth_EvenWhenMaxCapacityIsLarger()
    {
        var list = new FastList<int>(1, 5, false);
        list.Add(7);
        Assert.Throws<InvalidOperationException>(() => list.Add(8));
        Assert.Equal(1, list.Capacity);
        Assert.Single(list);
        Assert.Equal(7, list[0]);
        var empty = new FastList<int>(0, 0, true);
        Assert.Throws<InvalidOperationException>(() => { empty.AddAndGetRef(); });
        Assert.Empty(empty);
    }

    [Fact]
    public void FailedFactory_DoesNotPublishPartiallyPreparedGrowth()
    {
        int created = 0;
        bool fail = true;
        var list = new FastList<ResettableItem>(2, 4, true, () =>
        {
            if (++created == 4 && fail) throw new InvalidOperationException("factory failure");
            return new ResettableItem();
        });
        ResettableItem first = list.AddAndGetRef();
        ResettableItem second = list.AddAndGetRef();
        first.Value = 10;
        second.Value = 20;
        Assert.Throws<InvalidOperationException>(() => { list.AddAndGetRef(); });
        Assert.Equal(2, list.Count);
        Assert.Equal(2, list.Capacity);
        Assert.Same(first, list[0]);
        Assert.Same(second, list[1]);
        Assert.Equal(20, list[1].Value);
        list.VerifyIntegrity();
        fail = false;
        Assert.NotNull(list.AddAndGetRef());
        Assert.Equal(4, list.Capacity);
        list.VerifyIntegrity();
    }

    [Fact]
    public void DeepReset_Classes_CoversOldTailAfterClearAndShorterReuse()
    {
        var list = new FastList<ResettableItem>(3, 3, false);
        var original = new ResettableItem[3];
        for (int i = 0; i < 3; i++)
        {
            original[i] = list.AddAndGetRef();
            original[i].Value = i + 1;
        }
        list.Clear();
        list.AddAndGetRef().Value = 99;
        list.Reset(deepReset: true);
        Assert.Empty(list);
        foreach (ResettableItem item in original) Assert.Equal(0, item.Value);
        for (int i = 0; i < 3; i++) Assert.Same(original[i], list.AddAndGetRef());
        list.VerifyIntegrity();
    }

    [Fact]
    public void DeepReset_Structures_MutatesArraySlots_AndCoversOldTail()
    {
        var list = new FastList<ResettableValue>(3, 3, false);
        for (int i = 0; i < 3; i++) list.AddAndGetRef().Value = i + 1;
        list.Clear();
        list.AddAndGetRef().Value = 99;
        list.Reset(deepReset: true);
        for (int i = 0; i < 3; i++)
        {
            ref ResettableValue item = ref list.AddAndGetRef();
            Assert.Equal(0, item.Value);
            Assert.Equal(1, item.Resets);
        }
    }

    [Fact]
    public void ShallowReset_KeepsPendingRangeForLaterDeepReset()
    {
        var list = new FastList<ResettableItem>(2);
        ResettableItem item = list.AddAndGetRef();
        item.Value = 7;
        list.Reset();
        Assert.Equal(7, item.Value);
        list.Reset(true);
        Assert.Equal(0, item.Value);
        Assert.Equal(1, item.Resets);
        list.Reset(true);
        Assert.Equal(1, item.Resets);
    }

    [Fact]
    public void DeepReset_AllowsNullReferences()
    {
        var list = new FastList<ResettableItem>(1);
        list.Add(null!);
        list.Reset(true);
        Assert.Empty(list);
    }

    [Fact]
    public void FailedReset_PreservesRangeAndCountForRetry()
    {
        var list = new FastList<ResettableItem>(3);
        var original = new ResettableItem[3];
        for (int i = 0; i < 3; i++)
        {
            original[i] = list.AddAndGetRef();
            original[i].Value = 1;
        }
        original[1].FailReset = true;
        list.Clear();
        list.AddAndGetRef();
        Assert.Throws<InvalidOperationException>(() => list.Reset(true));
        Assert.Single(list);
        Assert.Equal(1, original[2].Value);
        original[1].FailReset = false;
        list.Reset(true);
        Assert.Empty(list);
        foreach (ResettableItem item in original) Assert.Equal(0, item.Value);
    }

    [Fact]
    public void Parser_RespectsOwnerLimit_ForRootAndMemberFastLists()
    {
        var root = new FastList<int>(1, 1, true);
        Assert.Throws<InvalidOperationException>(() => JsonPopulator.Populate("[1,2]"u8, root));
        Assert.Single(root);
        Assert.Equal(1, root[0]);
        var holder = new LimitedListHolder();
        Assert.Throws<InvalidOperationException>(() => JsonPopulator.Populate("{\"Items\":[1,2]}"u8, holder));
        Assert.Single(holder.Items);
        Assert.Equal(1, holder.Items[0]);
    }

    [Fact]
    public void Parser_ChecksGrowthPolicyBeforeDecodingEnumElement()
    {
        var root = new FastList<DayOfWeek>(0, 1, false);
        Assert.Throws<InvalidOperationException>(() => JsonPopulator.Populate("[\"not-an-enum\"]"u8, root));
        Assert.Empty(root);
    }

    [Fact]
    public void IndependentSnapshot_ExplicitResetClearsAbsentMembersAndNestedState()
    {
        var root = new SnapshotHolder();
        JsonPopulator.Populate("{\"Items\":[{\"Id\":1,\"Label\":\"first\",\"Nested\":{\"Value\":9}}]}"u8, root);
        SnapshotItem first = root.Items[0];
        root.Items.Reset(true);
        JsonPopulator.Populate("{\"Items\":[{\"Id\":2}]}"u8, root);
        Assert.Same(first, root.Items[0]);
        Assert.Equal(2, first.Id);
        Assert.Null(first.Label);
        Assert.Equal(0, first.Nested.Value);
    }

    [Fact]
    public void PartialUpdate_WithoutExplicitResetPreservesAbsentMembers()
    {
        var root = new SnapshotHolder();
        JsonPopulator.Populate("{\"Items\":[{\"Id\":1,\"Label\":\"first\"}]}"u8, root);
        JsonPopulator.Populate("{\"Items\":[{\"Id\":2}]}"u8, root);
        Assert.Equal(2, root.Items[0].Id);
        Assert.Equal("first", root.Items[0].Label);
    }

    public sealed class ResettableItem : IFastResettable
    {
        public int Value;
        public int Resets;
        public bool FailReset;
        public void Reset()
        {
            if (FailReset) throw new InvalidOperationException("reset failure");
            Value = 0;
            Resets++;
        }
    }

    public struct ResettableValue : IFastResettable
    {
        public int Value;
        public int Resets;
        public void Reset() { Value = 0; Resets++; }
    }

    public sealed class LimitedListHolder
    {
        public FastList<int> Items { get; } = new(1, 5, false);
    }

    public sealed class SnapshotHolder
    {
        public FastList<SnapshotItem> Items { get; } = new(1, 1, false);
    }

    public sealed class SnapshotItem : IFastResettable
    {
        public int Id { get; set; }
        public string? Label { get; set; }
        public NestedState Nested { get; } = new();
        public void Reset() { Id = 0; Label = null; Nested.Value = 0; }
    }

    public sealed class NestedState
    {
        public int Value { get; set; }
    }
}
