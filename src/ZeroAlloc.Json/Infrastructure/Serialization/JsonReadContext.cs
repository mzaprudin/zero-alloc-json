using System.Text.Json;
using System.Runtime.CompilerServices;

namespace GapSonar.Core.Shared.Infrastructure.Serialization;

/// <summary>Single-value accounting shared by all nested handlers; owns no rented storage.</summary>
internal struct JsonReadContext
{
    internal const int StackFrameCount = JsonReadLimits.StackBufferBytes / sizeof(int);
    [InlineArray(StackFrameCount)]
    private struct StackFrames { private int _element0; }
    private StackFrames _stackFrames;
    private readonly int[]? _rentedFrames;
    private readonly long _origin;
    private readonly int _baseDepth;
    private readonly bool _externalReader;
    private readonly bool _checkTokenLength;
    private readonly bool _trackArrays;
    private bool _unicodePending;
    public JsonReadLimits Limits { get; }
    public bool IsComplete { get; private set; }

    /// <summary>Prepares/checks the first token before allocating any context or token buffers.</summary>
    internal static long PrepareStart(scoped ref Utf8JsonReader reader, JsonReadLimits limits, long? ownedInputLength)
    {
        long origin = reader.TokenType == JsonTokenType.None ? reader.BytesConsumed : reader.TokenStartIndex;
        if (reader.TokenType == JsonTokenType.None) reader.Read();
        if (reader.TokenType is JsonTokenType.PropertyName or JsonTokenType.EndObject or JsonTokenType.EndArray or JsonTokenType.Comment)
            throw new JsonException("An external JSON reader must be positioned before or at a value.");
        if (!ownedInputLength.HasValue) limits.CheckMessageLength(reader.BytesConsumed - origin);
        CheckToken(ref reader, limits, !ownedInputLength.HasValue || ownedInputLength.Value > limits.MaxTokenBytes);
        return origin;
    }

    internal JsonReadContext(JsonReadLimits limits, scoped ref Utf8JsonReader reader, int[]? rentedFrames, long origin, long? ownedInputLength)
    {
        Limits = limits;
        _origin = origin;
        _baseDepth = reader.CurrentDepth;
        _externalReader = !ownedInputLength.HasValue;
        _checkTokenLength = !ownedInputLength.HasValue || ownedInputLength.Value > limits.MaxTokenBytes;
        _trackArrays = NeedsArrayFrames(limits, ownedInputLength);
        _stackFrames = default;
        _rentedFrames = rentedFrames;
        IsComplete = false;
        _unicodePending = reader.TokenType is JsonTokenType.String or JsonTokenType.PropertyName;
        if (_trackArrays && limits.MaxDepth > StackFrameCount && (rentedFrames is null || rentedFrames.Length < limits.MaxDepth))
            throw new ArgumentException("Custom depth requires caller-owned frame storage.", nameof(rentedFrames));
        if (_trackArrays)
            for (int i = 0; i < limits.MaxDepth; i++) SetArrayCount(i, -1);
        ObserveToken(ref reader); // PrepareStart already checked the first token's byte budgets.
    }

    internal bool Read(scoped ref Utf8JsonReader reader)
    {
        // Never advance beyond an unvalidated string, even when it is the completed root value.
        ValidateCurrentString(ref reader);
        if (IsComplete) return false;
        bool read = reader.Read();
        if (_externalReader) Limits.CheckMessageLength(reader.BytesConsumed - _origin);
        if (!read) throw new JsonException("A complete JSON value is required within one resource-budget scope.");
        CheckToken(ref reader, Limits, _checkTokenLength);
        _unicodePending = reader.TokenType is JsonTokenType.String or JsonTokenType.PropertyName;
        ObserveToken(ref reader);
        return read;
    }

    /// <summary>Traverses skipped values through the same token/depth/array accounting.</summary>
    internal void Skip(scoped ref Utf8JsonReader reader)
    {
        if (reader.TokenType == JsonTokenType.PropertyName && !Read(ref reader)) return;
        if (reader.TokenType is not (JsonTokenType.StartObject or JsonTokenType.StartArray))
        {
            ValidateCurrentString(ref reader);
            return;
        }
        int depth = reader.CurrentDepth;
        while (Read(ref reader))
            if (reader.CurrentDepth == depth && (reader.TokenType is JsonTokenType.EndObject or JsonTokenType.EndArray)) return;
    }

    /// <summary>Checks an unconsumed root remainder after metadata or handlers return early.</summary>
    internal void Drain(scoped ref Utf8JsonReader reader)
    {
        while (!IsComplete && Read(ref reader)) { }
        ValidateCurrentString(ref reader);
    }

    /// <summary>Completes deferred Unicode validation for skipped or otherwise unconsumed strings.</summary>
    internal void ValidateCurrentString(scoped ref Utf8JsonReader reader)
    {
        if (!_unicodePending) return;
        JsonStringValidation.Validate(ref reader, Limits);
        _unicodePending = false;
    }

    /// <summary>Records a successful strict decode, complete ASCII conversion, or exact valid-name match.</summary>
    /// <remarks>Internal consumers may confirm only after validating the entire current string.</remarks>
    internal void ConfirmStringValidation() => _unicodePending = false;

    /// <summary>Also bounds legacy handlers that do not consume exactly one syntactic value.</summary>
    internal void CheckCollectionAppend(int count)
    {
        if (count < 0 || count >= Limits.MaxCollectionElements)
            throw new JsonException("Destination collection exceeds its element budget.");
    }

    private static void CheckToken(scoped ref Utf8JsonReader reader, JsonReadLimits limits, bool checkLength)
    {
        if (reader.TokenType == JsonTokenType.None) return;
        if (reader.TokenType == JsonTokenType.Comment) throw new JsonException("Comments are not supported within a JSON resource-budget scope.");
        if (!checkLength) return;
        long length = reader.TokenType is JsonTokenType.StartObject or JsonTokenType.EndObject or JsonTokenType.StartArray or JsonTokenType.EndArray
            ? 1 : reader.HasValueSequence ? reader.ValueSequence.Length : reader.ValueSpan.Length;
        limits.CheckTokenLength(length);
    }

    private void ObserveToken(scoped ref Utf8JsonReader reader)
    {
        if (reader.TokenType is JsonTokenType.None or JsonTokenType.Comment) return;
        int depth = reader.CurrentDepth - _baseDepth;
        if (_externalReader && (depth < 0 || depth > Limits.MaxDepth)) throw new JsonException("JSON exceeds its relative depth budget.");
        bool start = reader.TokenType is JsonTokenType.StartObject or JsonTokenType.StartArray;
        bool end = reader.TokenType is JsonTokenType.EndObject or JsonTokenType.EndArray;
        if (_externalReader && start && depth >= Limits.MaxDepth) throw new JsonException("JSON exceeds its relative depth budget.");

        if (!end && reader.TokenType != JsonTokenType.PropertyName)
        {
            if (_trackArrays && depth > 0 && GetArrayCount(depth - 1) >= 0)
            {
                if (GetArrayCount(depth - 1) >= Limits.MaxCollectionElements)
                    throw new JsonException("JSON array exceeds its element budget.");
                SetArrayCount(depth - 1, GetArrayCount(depth - 1) + 1);
            }
            if (depth == 0 && !start) IsComplete = true;
        }
        if (start && _trackArrays) SetArrayCount(depth, reader.TokenType == JsonTokenType.StartArray ? 0 : -1);
        else if (end)
        {
            if (_trackArrays) SetArrayCount(depth, -1);
            if (depth == 0) IsComplete = true;
        }
    }

    /// <summary>Array count cannot exceed the known whole-input byte length.</summary>
    internal static bool NeedsArrayFrames(JsonReadLimits limits, long? ownedInputLength)
        => !ownedInputLength.HasValue || ownedInputLength.Value > limits.MaxCollectionElements;

    private readonly int GetArrayCount(int depth)
        => _rentedFrames is null ? _stackFrames[depth] : _rentedFrames[depth];

    private void SetArrayCount(int depth, int count)
    {
        if (_rentedFrames is null) _stackFrames[depth] = count;
        else _rentedFrames[depth] = count;
    }

}
