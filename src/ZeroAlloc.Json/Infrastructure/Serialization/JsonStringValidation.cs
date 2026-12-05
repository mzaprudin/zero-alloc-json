using System.Buffers;
using System.Text.Json;

namespace GapSonar.Core.Shared.Infrastructure.Serialization;

/// <summary>Validates Unicode even in skipped JSON strings and property names, without retaining decoded text.</summary>
internal static class JsonStringValidation
{
    internal static void Validate(scoped ref Utf8JsonReader reader, JsonReadLimits limits)
    {
        int length = limits.CheckTokenLength(reader.HasValueSequence ? reader.ValueSequence.Length : reader.ValueSpan.Length);
        if (!reader.HasValueSequence && !reader.ValueIsEscaped)
        {
            if (!FixedStringHelpers.IsValidUtf8(reader.ValueSpan)) throw new JsonException("Invalid JSON UTF-8 string.");
            return;
        }
        const int CharacterCapacity = JsonReadLimits.StackBufferBytes / sizeof(char);
        char[]? rental = null;
        Span<char> chars = length <= CharacterCapacity
            ? stackalloc char[CharacterCapacity] : (rental = ArrayPool<char>.Shared.Rent(length));
        try { reader.CopyString(chars); }
        catch (InvalidOperationException error) { throw new JsonException("Invalid JSON string encoding.", error); }
        catch (ArgumentException error) { throw new JsonException("Invalid JSON string encoding.", error); }
        finally { if (rental is not null) ArrayPool<char>.Shared.Return(rental); }
    }
}
