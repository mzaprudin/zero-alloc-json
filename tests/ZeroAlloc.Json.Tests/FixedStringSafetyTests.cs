using System.Buffers;
using System.Reflection;
using System.Text;
using System.Text.Json;
using GapSonar.Core.Shared.Infrastructure.Serialization;

namespace GapSonar.TransportLab.Tests;

/// <summary>Checks the A1 owner-borrowing contract and bounded fixed-string storage.</summary>
public sealed class FixedStringSafetyTests
{
    /// <summary>Invalid lengths leave both data and the previous valid length unchanged.</summary>
    [Theory]
    [InlineData(8)]
    [InlineData(16)]
    [InlineData(32)]
    [InlineData(64)]
    [InlineData(128)]
    public void SetLength_RejectsInvalidLengthsWithoutMutation(int capacity)
    {
        IFixedString value = Create(capacity);
        value.Set("123");
        foreach (int length in new[] { -1, int.MinValue, capacity + 1, int.MaxValue })
        {
            var error = Assert.Throws<ArgumentOutOfRangeException>(() => value.SetLength(length));
            Assert.Equal("length", error.ParamName);
            Assert.Equal(3, value.Length);
            Assert.Equal("123", value.ToString());
        }
        value.SetLength(0);
        Assert.True(value.IsEmpty);
        value.SetLength(capacity);
        Assert.Equal(capacity, value.Length);
    }

    /// <summary>Copying respects the destination length and does not expose a borrowed view.</summary>
    [Theory]
    [InlineData(8)]
    [InlineData(16)]
    [InlineData(32)]
    [InlineData(64)]
    [InlineData(128)]
    public void CopyTo_CopiesOnlyValidBytesAndRejectsShortDestination(int capacity)
    {
        IFixedString value = Create(capacity);
        value.Set("123");
        byte[] destination = Enumerable.Repeat((byte)0xA5, capacity + 1).ToArray();
        value.CopyTo(destination);
        Assert.Equal("123"u8.ToArray(), destination[..3]);
        Assert.All(destination[3..], b => Assert.Equal(0xA5, b));
        byte[] tooSmall = [0xA5, 0xA5];
        Assert.Throws<ArgumentException>(() => value.CopyTo(tooSmall));
        Assert.Equal(new byte[] { 0xA5, 0xA5 }, tooSmall);
    }

    /// <summary>Mutable/read-only views alias the live owner and retain their stated buffer sizes.</summary>
    [Fact]
    public void ExplicitViews_AliasTheirOwners()
    {
        CheckViews<FixedString8>(FixedString8.AsSpan, FixedString8.AsReadOnlySpan, FixedString8.AsRawSpan);
        CheckViews<FixedString16>(FixedString16.AsSpan, FixedString16.AsReadOnlySpan, FixedString16.AsRawSpan);
        CheckViews<FixedString32>(FixedString32.AsSpan, FixedString32.AsReadOnlySpan, FixedString32.AsRawSpan);
        CheckViews<FixedString64>(FixedString64.AsSpan, FixedString64.AsReadOnlySpan, FixedString64.AsRawSpan);
        CheckViews<FixedString128>(FixedString128.AsSpan, FixedString128.AsReadOnlySpan, FixedString128.AsRawSpan);
    }

    /// <summary>Concrete consumers preserve JSON/header output and avoid new allocations for prepared values.</summary>
    [Fact]
    public void Consumers_PreserveOutputAndZeroAllocationPath()
    {
        CheckConsumers<FixedString8>();
        CheckConsumers<FixedString16>();
        CheckConsumers<FixedString32>();
        CheckConsumers<FixedString64>();
        CheckConsumers<FixedString128>();
    }

    /// <summary>The interface cannot leak spans and unchecked generic reinterpretation helpers are absent.</summary>
    [Fact]
    public void PublicApi_DoesNotExposeInstanceSpanGettersOrUncheckedHelpers()
    {
        Assert.DoesNotContain(typeof(IFixedString).GetProperties(), p => p.PropertyType == typeof(Span<byte>) || p.PropertyType == typeof(ReadOnlySpan<byte>));
        Assert.Null(typeof(FixedStringHelpers).GetMethod("CreateSpan"));
        Assert.Null(typeof(FixedStringHelpers).GetMethod("CreateReadOnlySpan"));
        foreach (Type t in new[] { typeof(FixedString8), typeof(FixedString16), typeof(FixedString32), typeof(FixedString64), typeof(FixedString128) })
            Assert.DoesNotContain(t.GetProperties(BindingFlags.Instance | BindingFlags.Public), p => p.PropertyType == typeof(Span<byte>) || p.PropertyType == typeof(ReadOnlySpan<byte>));
    }

    private delegate Span<byte> MutableView<T>(ref T owner);
    private delegate ReadOnlySpan<byte> ImmutableView<T>(in T owner);

    private static void CheckViews<T>(MutableView<T> mutable, ImmutableView<T> immutable, MutableView<T> raw) where T : struct, IFixedString
    {
        T owner = default;
        owner.Set("123");
        Assert.Equal(3, mutable(ref owner).Length);
        mutable(ref owner)[0] = (byte)'9';
        Assert.True(immutable(in owner).SequenceEqual("923"u8));
        Assert.Equal(T.Capacity, raw(ref owner).Length);
        raw(ref owner).Fill((byte)'7');
        owner.SetLength(T.Capacity);
        Assert.Equal(new string('7', T.Capacity), owner.ToString());
    }

    private static void CheckConsumers<T>() where T : struct, IFixedString
    {
        T value = default;
        value.Set("123");
        var model = new Model<T> { Value = value, Header = value };
        var output = new ArrayBufferWriter<byte>(1024);
        using var writer = new Utf8JsonWriter(output);
        var collector = new Collector();
        for (int i = 0; i < 200; i++)
        {
            output.Clear(); writer.Reset(output);
            JsonPushulator.Push(model, writer); writer.Flush();
            JsonPushulator.CollectHeaders(model, collector);
        }
        Assert.Equal("{\"Value\":\"123\"}", Encoding.UTF8.GetString(output.WrittenSpan));
        Assert.Equal(3, collector.LastLength);
        Assert.Equal((byte)'1', collector.FirstByte);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 100; i++)
        {
            output.Clear(); writer.Reset(output);
            JsonPushulator.Push(model, writer); writer.Flush();
            JsonPushulator.CollectHeaders(model, collector);
        }
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(0, allocated);
        // Collection and positional-array consumers also use synchronous byte consumption.
        output.Clear(); writer.Reset(output);
        JsonPushulator.Push(new CollectionModel<T> { Values = [value] }, writer); writer.Flush();
        Assert.Equal("{\"Values\":[\"123\"]}", Encoding.UTF8.GetString(output.WrittenSpan));
        output.Clear(); writer.Reset(output);
        JsonPushulator.Push(new PositionalModel<T> { Value = value }, writer); writer.Flush();
        Assert.Equal("[\"123\"]", Encoding.UTF8.GetString(output.WrittenSpan));
    }

    private static IFixedString Create(int capacity) => capacity switch
    {
        8 => new FixedString8(), 16 => new FixedString16(), 32 => new FixedString32(),
        64 => new FixedString64(), 128 => new FixedString128(), _ => throw new ArgumentOutOfRangeException(nameof(capacity))
    };

    /// <summary>Exercises the compiled property and header consumers.</summary>
    public sealed class Model<T> where T : struct, IFixedString
    {
        /// <summary>JSON body value.</summary>
        public T Value { get; set; }
        /// <summary>Header value excluded from the JSON body.</summary>
        [RequestHeader("X-VALUE")]
        public T Header { get; set; }
    }

    /// <summary>Exercises fixed strings in the existing collection writer.</summary>
    public sealed class CollectionModel<T> where T : struct, IFixedString
    {
        /// <summary>Prepared fixed-string elements.</summary>
        public List<T> Values { get; set; } = [];
    }

    /// <summary>Exercises the positional-array writer's value path.</summary>
    [JsonAsArray]
    public sealed class PositionalModel<T> where T : struct, IFixedString
    {
        /// <summary>Only array element.</summary>
        public T Value { get; set; }
    }

    private sealed class Collector : IHeaderCollector
    {
        public int LastLength;
        public byte FirstByte;
        public void AddHeader(string name, ReadOnlySpan<byte> valueUtf8) { LastLength = valueUtf8.Length; FirstByte = valueUtf8[0]; }
        public void AddHeader(string name, string value) => throw new InvalidOperationException("Fixed strings must use UTF-8 header bytes.");
    }
}
