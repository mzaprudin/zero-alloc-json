using System.Text;
using GapSonar.Core.Shared.Infrastructure.Serialization;

namespace GapSonar.TransportLab.Tests;

/// <summary>Scalar-aligned UTF-8 capacity, strict input validation and non-mutating TrySet failures.</summary>
public sealed class FixedStringUnicodeTests
{
    [Theory]
    [InlineData(8)]
    [InlineData(16)]
    [InlineData(32)]
    [InlineData(64)]
    [InlineData(128)]
    public void Set_TruncatesAtScalarBoundaries_AndTrySetRequiresCompleteFit(int capacity)
    {
        IFixedString value = Create(capacity);
        foreach (string scalar in new[] { "x", "¢", "€", "🙂" })
        {
            int width = Encoding.UTF8.GetByteCount(scalar);
            string exact = new string('a', capacity - width) + scalar;
            Assert.True(value.TrySet(exact));
            Assert.Equal(capacity, value.Length);
            Assert.Equal(exact, value.ToString());
            value.Set(Encoding.UTF8.GetBytes(exact));
            Assert.Equal(exact, value.ToString());
            Assert.True(value.TrySet(Encoding.UTF8.GetBytes(exact)));

            string tooLong = exact + "b";
            Assert.False(value.TrySet(tooLong));
            Assert.Equal(exact, value.ToString());
            Assert.False(value.TrySet(Encoding.UTF8.GetBytes(tooLong)));
            Assert.Equal(exact, value.ToString());
            value.Set(tooLong);
            Assert.Equal(exact, value.ToString());

            if (width > 1)
            {
                string prefix = new('a', capacity - 1);
                string splitScalar = prefix + scalar + "z";
                value.Set(splitScalar);
                Assert.Equal(prefix, value.ToString());
                value.Set(Encoding.UTF8.GetBytes(splitScalar));
                Assert.Equal(prefix, value.ToString());
                Assert.Equal(capacity - 1, value.Length);
            }
        }
    }

    [Theory]
    [InlineData(8)]
    [InlineData(16)]
    [InlineData(32)]
    [InlineData(64)]
    [InlineData(128)]
    public void InvalidUtf8_IncludingBeyondTruncation_LeavesPreviousValue(int capacity)
    {
        IFixedString value = Create(capacity);
        byte[][] malformed = [[0x80], [0xC0, 0xAF], [0xE2, 0x82], [0xED, 0xA0, 0x80], [0xF4, 0x90, 0x80, 0x80]];
        foreach (byte[] invalid in malformed)
        {
            foreach (byte[] input in new[] { invalid, Enumerable.Repeat((byte)'a', capacity).Concat(invalid).ToArray() })
            {
                value.Set("before");
                Assert.False(value.TrySet(input));
                Assert.Equal("before", value.ToString());
                Assert.Throws<ArgumentException>(() => value.Set(input));
                Assert.Equal("before", value.ToString());
                Assert.Equal(6, value.Length);
            }
        }
    }

    [Theory]
    [InlineData(8)]
    [InlineData(16)]
    [InlineData(32)]
    [InlineData(64)]
    [InlineData(128)]
    public void InvalidUtf16_IncludingBeyondTruncation_LeavesPreviousValue(int capacity)
    {
        IFixedString value = Create(capacity);
        foreach (string invalid in new[] { "\ud800", "\udc00", "\ud800x", "\udc00\ud800" })
        {
            foreach (string input in new[] { invalid, new string('a', capacity) + invalid })
            {
                value.Set("before");
                Assert.False(value.TrySet(input));
                Assert.Equal("before", value.ToString());
                Assert.Throws<ArgumentException>(() => value.Set(input));
                Assert.Equal("before", value.ToString());
            }
        }
    }

    [Theory]
    [InlineData(8)]
    [InlineData(16)]
    [InlineData(32)]
    [InlineData(64)]
    [InlineData(128)]
    public void SetLength_RejectsPartialScalarWithoutChangingPublishedLength(int capacity)
    {
        IFixedString value = Create(capacity);
        value.Set("🙂");
        foreach (int length in new[] { 1, 2, 3 })
        {
            Assert.Throws<ArgumentException>(() => value.SetLength(length));
            Assert.Equal(4, value.Length);
            Assert.Equal("🙂", value.ToString());
        }
        value.SetLength(0);
        value.SetLength(4);
        Assert.Equal("🙂", value.ToString());
    }

    [Fact]
    public void CopyHelper_ValidatesEvenUncopiedTail_AndPreservesDestinationOnFailure()
    {
        byte[] destination = Enumerable.Repeat((byte)'z', 8).ToArray();
        byte[] malformed = [.. "abcdefgh"u8.ToArray(), 0xFF];
        Assert.Throws<ArgumentException>(() => FixedStringHelpers.CopyWithTruncation(malformed, destination));
        Assert.Equal("zzzzzzzz"u8.ToArray(), destination);
        Assert.Equal(0, FixedStringHelpers.CopyWithTruncation("🙂"u8, Span<byte>.Empty));
    }

    [Fact]
    public void AliasedUtf8SetAndTrySet_CopyOverlappingOwnerBytesCorrectly()
    {
        var value = new FixedString8("12345678");
        value.Set(FixedString8.AsReadOnlySpan(in value)[1..]);
        Assert.Equal("2345678", value.ToString());
        Assert.True(value.TrySet(FixedString8.AsReadOnlySpan(in value)[1..]));
        Assert.Equal("345678", value.ToString());
    }

    [Theory]
    [InlineData(8)]
    [InlineData(16)]
    [InlineData(32)]
    [InlineData(64)]
    [InlineData(128)]
    public void NullAndEmptyStrings_PreserveLegacyEmptyMeaning(int capacity)
    {
        IFixedString value = Create(capacity);
        value.Set("before");
        value.Set((string)null!);
        Assert.True(value.IsEmpty);
        value.Set("before");
        Assert.True(value.TrySet((string)null!));
        Assert.True(value.IsEmpty);
        Assert.True(value.TrySet(ReadOnlySpan<byte>.Empty));
        Assert.Equal(string.Empty, value.ToString());
    }

    [Fact]
    public void NumericTryParse_RequiresCompleteFiniteValue()
    {
        foreach (IFixedString value in new IFixedString[] { new FixedString8(), new FixedString16(), new FixedString32(), new FixedString64(), new FixedString128() })
        {
            foreach (string invalid in new[] { "", "12x", "1.5", "-" })
            {
                value.Set(invalid);
                Assert.False(value.TryParseLong(out long number));
                Assert.Equal(0, number);
            }
            foreach (string invalid in new[] { "", "12x", "NaN", "Infinity", "1e9999" })
            {
                value.Set(invalid);
                Assert.False(value.TryParseDouble(out double number));
                Assert.Equal(0, number);
            }
            value.Set("-123");
            Assert.True(value.TryParseLong(out long parsed));
            Assert.Equal(-123, parsed);
            value.Set("1.25");
            Assert.True(value.TryParseDouble(out double real));
            Assert.Equal(1.25, real);
        }
        var wide = new FixedString32("9223372036854775808");
        Assert.False(wide.TryParseLong(out _));
    }

    private static IFixedString Create(int capacity) => capacity switch
    {
        8 => new FixedString8(), 16 => new FixedString16(), 32 => new FixedString32(),
        64 => new FixedString64(), 128 => new FixedString128(), _ => throw new ArgumentOutOfRangeException(nameof(capacity))
    };
}
