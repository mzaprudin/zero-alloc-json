using System.Buffers;
using System.Buffers.Text;
using System.Collections;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using GapSonar.Core.Shared;

namespace GapSonar.Core.Shared.Infrastructure.Serialization;

public static class JsonPopulator
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void Populate<T>(ReadOnlySpan<byte> json, T target, StringInternerDelegate? interner = null) where T : class
        => Populate(json, target, interner, JsonReadLimits.Default);

    public static void Populate<T>(ReadOnlySpan<byte> json, T target, StringInternerDelegate? interner, JsonReadLimits? limits) where T : class
    {
        limits ??= JsonReadLimits.Default;
        limits.CheckMessageLength(json.Length);
        var reader = new Utf8JsonReader(json, new JsonReaderOptions { MaxDepth = limits.MaxDepth });
        PopulateCore(ref reader, ref target, interner, limits, json.Length);
        if (reader.Read()) throw new JsonException("A single complete JSON document is required.");
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void Populate<T>(ReadOnlySequence<byte> json, T target, StringInternerDelegate? interner = null) where T : class
        => Populate(json, target, interner, JsonReadLimits.Default);

    public static void Populate<T>(ReadOnlySequence<byte> json, T target, StringInternerDelegate? interner, JsonReadLimits? limits) where T : class
    {
        limits ??= JsonReadLimits.Default;
        limits.CheckMessageLength(json.Length);
        var reader = new Utf8JsonReader(json, new JsonReaderOptions { MaxDepth = limits.MaxDepth });
        PopulateCore(ref reader, ref target, interner, limits, json.Length);
        if (reader.Read()) throw new JsonException("A single complete JSON document is required.");
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void Populate<T>(ReadOnlySpan<byte> json, ref T target, StringInternerDelegate? interner = null)
        => Populate(json, ref target, interner, JsonReadLimits.Default);

    public static void Populate<T>(ReadOnlySpan<byte> json, ref T target, StringInternerDelegate? interner, JsonReadLimits? limits)
    {
        limits ??= JsonReadLimits.Default;
        limits.CheckMessageLength(json.Length);
        var reader = new Utf8JsonReader(json, new JsonReaderOptions { MaxDepth = limits.MaxDepth });
        PopulateCore(ref reader, ref target, interner, limits, json.Length);
        if (reader.Read()) throw new JsonException("A single complete JSON document is required.");
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void Populate<T>(ReadOnlySequence<byte> json, ref T target, StringInternerDelegate? interner = null)
        => Populate(json, ref target, interner, JsonReadLimits.Default);

    public static void Populate<T>(ReadOnlySequence<byte> json, ref T target, StringInternerDelegate? interner, JsonReadLimits? limits)
    {
        limits ??= JsonReadLimits.Default;
        limits.CheckMessageLength(json.Length);
        var reader = new Utf8JsonReader(json, new JsonReaderOptions { MaxDepth = limits.MaxDepth });
        PopulateCore(ref reader, ref target, interner, limits, json.Length);
        if (reader.Read()) throw new JsonException("A single complete JSON document is required.");
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void Populate<T>(ref Utf8JsonReader reader, ref T target, StringInternerDelegate? interner = null)
        => Populate(ref reader, ref target, interner, JsonReadLimits.Default);

    public static void Populate<T>(ref Utf8JsonReader reader, ref T target, StringInternerDelegate? interner, JsonReadLimits? limits)
    {
        limits ??= JsonReadLimits.Default;
        PopulateCore(ref reader, ref target, interner, limits, ownedInputLength: null);
    }

    private static void PopulateCore<T>(ref Utf8JsonReader reader, ref T target, StringInternerDelegate? interner,
        JsonReadLimits limits, long? ownedInputLength)
    {
#if DEBUG
        object? originalRef = null;
        bool isClass = !typeof(T).IsValueType;
        if (isClass) originalRef = target;
#endif
        long origin = JsonReadContext.PrepareStart(ref reader, limits, ownedInputLength);
        int[]? rented = JsonReadContext.NeedsArrayFrames(limits, ownedInputLength) && limits.MaxDepth > JsonReadContext.StackFrameCount
            ? ArrayPool<int>.Shared.Rent(limits.MaxDepth) : null;
        try
        {
            var context = new JsonReadContext(limits, ref reader, rented, origin, ownedInputLength);
            JsonPopulator<T>.Populate(ref reader, ref target, interner, ref context);
            context.Drain(ref reader);
        }
        finally
        {
            if (rented is not null) ArrayPool<int>.Shared.Return(rented);
        }
#if DEBUG
        if (isClass && originalRef is not null && !ReferenceEquals(originalRef, target))
            throw new InvalidOperationException($"JsonPopulator: Object reference replaced during Populate for {typeof(T).Name}!");
#endif
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void Populate<T>(Utf8JsonReader reader, T target, StringInternerDelegate? interner = null) where T : class
        => Populate(reader, target, interner, JsonReadLimits.Default);

    public static void Populate<T>(Utf8JsonReader reader, T target, StringInternerDelegate? interner, JsonReadLimits? limits) where T : class
        => Populate(ref reader, ref target, interner, limits);

    /// <summary>Resource-only scan for routers; validates one root value without selecting its fields.</summary>
    internal static void ValidateValue(ReadOnlySpan<byte> json, JsonReadLimits limits)
    {
        limits.CheckMessageLength(json.Length);
        var reader = new Utf8JsonReader(json, new JsonReaderOptions { MaxDepth = limits.MaxDepth });
        ValidateValue(ref reader, limits, json.Length);
    }

    internal static void ValidateValue(ReadOnlySequence<byte> json, JsonReadLimits limits)
    {
        limits.CheckMessageLength(json.Length);
        var reader = new Utf8JsonReader(json, new JsonReaderOptions { MaxDepth = limits.MaxDepth });
        ValidateValue(ref reader, limits, json.Length);
    }

    private static void ValidateValue(ref Utf8JsonReader reader, JsonReadLimits limits, long ownedInputLength)
    {
        if (ownedInputLength <= limits.MaxTokenBytes && ownedInputLength <= limits.MaxCollectionElements)
        {
            if (!reader.Read()) throw new JsonException("A complete JSON value is required within one resource-budget scope.");
            reader.Skip();
            return;
        }
        ValidateWithContext(ref reader, limits, ownedInputLength);
    }

    private static void ValidateWithContext(ref Utf8JsonReader reader, JsonReadLimits limits, long ownedInputLength)
    {
        long origin = JsonReadContext.PrepareStart(ref reader, limits, ownedInputLength);
        int[]? rented = JsonReadContext.NeedsArrayFrames(limits, ownedInputLength) && limits.MaxDepth > JsonReadContext.StackFrameCount
            ? ArrayPool<int>.Shared.Rent(limits.MaxDepth) : null;
        try
        {
            var context = new JsonReadContext(limits, ref reader, rented, origin, ownedInputLength);
            context.Drain(ref reader);
        }
        finally
        {
            if (rented is not null) ArrayPool<int>.Shared.Return(rented);
        }
    }
}

internal static class JsonPopulator<T>
{
    internal delegate void PropAction(ref T target, scoped ref Utf8JsonReader reader, StringInternerDelegate? interner, scoped ref JsonReadContext context);
    internal delegate void SetterDelegate<TProp>(ref T target, TProp value);
    private delegate TProp GetterDelegate<TProp>(ref T target);

    private static readonly PropertyLookupEntry[][]? _lookup;
    private static readonly PropAction[]? _positionalActions;
    private static readonly int _minLen;
    private static readonly int _maxLen;
    private static readonly PropAction? _rootAction;

    private readonly struct PropertyLookupEntry(byte[] nameBytes, PropAction action)
    {
        public readonly byte[] NameBytes = nameBytes;
        public readonly PropAction Action = action;
    }

    static JsonPopulator()
    {
        if (typeof(T).IsEnum)
        {
            _rootAction = (ref T target, scoped ref Utf8JsonReader reader, StringInternerDelegate? _, scoped ref JsonReadContext context) =>
            {
                context.ValidateCurrentString(ref reader);
                target = EnumDispatch<T>.Read(ref reader);
            };
            return;
        }

        // 1. Check if T itself is a collection (for Root Array support)
        if (typeof(T).IsGenericType)
        {
            var genDef = typeof(T).GetGenericTypeDefinition();
            if (genDef == typeof(List<>))
            {
                var itemType = typeof(T).GetGenericArguments()[0];
                var method = typeof(JsonPopulator<T>).GetMethod(nameof(CreateRootListAction), BindingFlags.Static | BindingFlags.NonPublic)!
                    .MakeGenericMethod(itemType);
                _rootAction = (PropAction)method.Invoke(null, null)!;
            }
            else if (genDef == typeof(FastList<>))
            {
                var itemType = typeof(T).GetGenericArguments()[0];
                var method = typeof(JsonPopulator<T>).GetMethod(nameof(CreateRootFastListAction), BindingFlags.Static | BindingFlags.NonPublic)!
                    .MakeGenericMethod(itemType);
                _rootAction = (PropAction)method.Invoke(null, null)!;
            }
        }

        // Collection infrastructure (notably List.Capacity) is not JSON model metadata.
        if (_rootAction is not null) return;

        ValidateObjectType(typeof(T));

        // 2. Map properties/fields
        var properties = typeof(T).GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => (p.CanWrite || Attribute.IsDefined(p, typeof(JsonRejectTruncationAttribute)) || IsCollectionType(p.PropertyType) || p.PropertyType.IsClass) && p.GetIndexParameters().Length == 0)
            .Select(p => new { Member = (MemberInfo)p, Type = p.PropertyType, Name = p.Name });

        var fields = typeof(T).GetFields(BindingFlags.Public | BindingFlags.Instance)
            .Select(f => new { Member = (MemberInfo)f, Type = f.FieldType, Name = f.Name });

        var members = properties.Concat(fields).ToList();
        var map = new Dictionary<int, List<PropertyLookupEntry>>();
        var positionalMap = new SortedDictionary<int, PropAction>();

        var defaultActions = new List<PropAction>();
        foreach (var member in members)
        {
            if (member.Member.GetCustomAttribute<JsonIgnoreAttribute>()?.Condition == JsonIgnoreCondition.Always) continue;
            string name = member.Name;
            var jsonAttr = member.Member.GetCustomAttribute<JsonPropertyNameAttribute>();
            if (jsonAttr is not null) name = jsonAttr.Name;

            byte[] nameBytes = Encoding.UTF8.GetBytes(name);
            int len = nameBytes.Length;

            try
            {
                PropAction? action = CreateAction(member.Member);
                if (action is null) throw new NotSupportedException("The member cannot be populated.");
                defaultActions.Add(action);

                // For name-based lookup
                if (!map.TryGetValue(len, out var list))
                {
                    list = [];
                    map[len] = list;
                }
                list.Add(new PropertyLookupEntry(nameBytes, action));

                // For positional lookup
                var posAttr = member.Member.GetCustomAttribute<JsonPositionAttribute>();
                if (posAttr is not null)
                {
                    if (posAttr.Position < 0 || !positionalMap.TryAdd(posAttr.Position, action))
                        throw new NotSupportedException("JSON positions must be nonnegative and unique.");
                }
            }
            catch (Exception error)
            {
                throw new InvalidOperationException($"Cannot prepare JSON model {typeof(T).FullName}, member {member.Name}: {error.GetBaseException().Message}", error);
            }
        }

        // Finalize name lookup
        if (map.Count > 0)
        {
            _minLen = map.Keys.Min();
            _maxLen = map.Keys.Max();
            _lookup = new PropertyLookupEntry[_maxLen + 1][];
            foreach (var kvp in map)
            {
                _lookup[kvp.Key] = [.. kvp.Value];
            }
        }
        else
        {
            _lookup = [];
            _minLen = 0;
            _maxLen = 0;
        }

        // Finalize positional actions
        if (positionalMap.Count > 0)
        {
            int maxPos = positionalMap.Keys.Max();
            _positionalActions = new PropAction[maxPos + 1];
            foreach (var kvp in positionalMap)
            {
                _positionalActions[kvp.Key] = kvp.Value;
            }
        }
        else if (members.Count > 0)
        {
            // Default: by declaration order if no attributes (useful for simple structs)
            _positionalActions = defaultActions.ToArray();
        }
    }

    private static void ValidateObjectType(Type type)
    {
        if (type.IsPrimitive || type == typeof(string) || type == typeof(decimal) || type == typeof(DateTime) ||
            type == typeof(Guid) || typeof(IFixedString).IsAssignableFrom(type) || Nullable.GetUnderlyingType(type) is not null ||
            (type.IsValueType && type.Namespace == "System") || type.IsArray || type.IsInterface || type.IsAbstract || typeof(IEnumerable).IsAssignableFrom(type))
            throw new NotSupportedException($"Unsupported JSON object mapping for {type.FullName}.");
    }

    private static bool IsCollectionType(Type t)
    {
        return t.IsGenericType && (
            t.GetGenericTypeDefinition() == typeof(List<>) ||
            t.GetGenericTypeDefinition() == typeof(FastList<>)
        );
    }

    public static void Populate(scoped ref Utf8JsonReader reader, ref T target, StringInternerDelegate? interner, scoped ref JsonReadContext context)
    {
        if (reader.TokenType == JsonTokenType.None) context.Read(ref reader);

        if (typeof(T).IsEnum)
        {
            _rootAction!(ref target, ref reader, interner, ref context);
            return;
        }

        // Support for Root Arrays (List/FastList as target)
        if (_rootAction is not null)
        {
            if (reader.TokenType != JsonTokenType.StartArray)
                throw new JsonException("A collection target requires a JSON array.");
            _rootAction(ref target, ref reader, interner, ref context);
            return;
        }

        // Support for Positional Arrays (Object/Struct as target, but JSON is array)
        if (reader.TokenType == JsonTokenType.StartArray && _positionalActions is not null)
        {
            int index = 0;
            while (context.Read(ref reader) && reader.TokenType != JsonTokenType.EndArray)
            {
                context.CheckCollectionAppend(index);
                if (index < _positionalActions.Length)
                {
                    var action = _positionalActions[index];
                    if (action is null) context.Skip(ref reader);
                    else action(ref target, ref reader, interner, ref context);
                }
                else
                {
                    context.Skip(ref reader);
                }
                index++;
            }
            return;
        }

        if (reader.TokenType != JsonTokenType.StartObject)
            throw new JsonException($"JSON model {typeof(T).Name} requires an object or positional array.");
        if (target is null) throw new JsonException($"JSON target {typeof(T).Name} must be initialized.");
        int objectDepth = reader.CurrentDepth;
        while (context.Read(ref reader))
        {
            if (reader.TokenType == JsonTokenType.EndObject && reader.CurrentDepth == objectDepth) return;
            if (reader.TokenType != JsonTokenType.PropertyName || reader.CurrentDepth != objectDepth + 1)
                throw new JsonException("Expected a property of the current object.");

            PropAction? action = null;
            if (reader.ValueIsEscaped)
            {
                context.ValidateCurrentString(ref reader);
                // Raw escape length says nothing about the decoded property's lookup bucket.
                foreach (var candidates in _lookup!)
                {
                    if (candidates is null) continue;
                    foreach (var entry in candidates)
                        if (reader.ValueTextEquals(entry.NameBytes)) { action = entry.Action; break; }
                    if (action is not null) break;
                }
            }
            else
            {
                long length = reader.HasValueSequence ? reader.ValueSequence.Length : reader.ValueSpan.Length;
                if (length >= _minLen && length <= _maxLen && length < _lookup!.Length)
                {
                    var candidates = _lookup![(int)length];
                    if (candidates is not null)
                        foreach (var entry in candidates)
                            if (reader.ValueTextEquals(entry.NameBytes)) { action = entry.Action; break; }
                }
            }
            // Exact comparison with the prepared valid UTF-8 name certifies an unescaped known name.
            if (action is not null) context.ConfirmStringValidation();
            if (!context.Read(ref reader)) throw new JsonException("Expected a property value.");
            if (action is null) context.Skip(ref reader);
            else action(ref target, ref reader, interner, ref context);
        }
        throw new JsonException("Incomplete JSON object.");
    }

    private static PropAction CreateRootListAction<TItem>()
    {
        ParserDelegate<TItem>? itemParser = GetParserForItem<TItem>();
        return (ref T target, scoped ref Utf8JsonReader reader, StringInternerDelegate? interner, scoped ref JsonReadContext context) =>
        {
            target ??= (T)(object)new List<TItem>();
            var list = (List<TItem>)(object)target!;
            list.Clear();
            while (context.Read(ref reader) && reader.TokenType != JsonTokenType.EndArray)
            {
                context.CheckCollectionAppend(list.Count);
                if (itemParser is not null) list.Add(itemParser(ref reader, interner, ref context));
                else
                {
                    TItem item = typeof(TItem).IsValueType ? default! : Activator.CreateInstance<TItem>();
                    JsonPopulator<TItem>.Populate(ref reader, ref item, interner, ref context);
                    list.Add(item);
                }
            }
        };
    }

    private static PropAction CreateRootFastListAction<TItem>()
    {
        ParserDelegate<TItem>? itemParser = GetParserForItem<TItem>();
        return (ref T target, scoped ref Utf8JsonReader reader, StringInternerDelegate? interner, scoped ref JsonReadContext context) =>
        {
            if (target is null) throw new InvalidOperationException("FastList must be pre-allocated.");
            var list = (FastList<TItem>)(object)target;
            list.Clear();
            while (context.Read(ref reader) && reader.TokenType != JsonTokenType.EndArray)
            {
                context.CheckCollectionAppend(list.Count);
                list.CheckCanAppend();
                if (typeof(TItem).IsEnum) list.Add(itemParser!(ref reader, interner, ref context));
                else
                {
                    ref TItem item = ref list.AddAndGetRef();
                    if (itemParser is not null) item = itemParser(ref reader, interner, ref context);
                    else JsonPopulator<TItem>.Populate(ref reader, ref item, interner, ref context);
                }
            }
        };
    }

    private static PropAction? CreateAction(MemberInfo member)
    {
        Type type;
        bool canWrite;

        if (member is PropertyInfo p)
        {
            type = p.PropertyType;
            canWrite = p.CanWrite;
        }
        else if (member is FieldInfo f)
        {
            type = f.FieldType;
            canWrite = !f.IsInitOnly;
        }
        else throw new NotSupportedException();

        bool useInterner = Attribute.IsDefined(member, typeof(JsonInternAttribute));
        bool rejectTruncation = Attribute.IsDefined(member, typeof(JsonRejectTruncationAttribute));
        bool fixedString = typeof(IFixedString).IsAssignableFrom(type);
        if (rejectTruncation && (!fixedString || !canWrite))
            throw new NotSupportedException("JsonRejectTruncation requires a writable FixedString member.");

        var paramTarget = Expression.Parameter(typeof(T).MakeByRefType(), "target");
        var paramVal = Expression.Parameter(type, "val");

        Expression memberExpr = member is PropertyInfo pi
            ? Expression.Property(paramTarget, pi)
            : Expression.Field(paramTarget, (FieldInfo)member);

        object? setterDelegate = null;
        if (canWrite)
        {
            var assign = Expression.Assign(memberExpr, paramVal);
            MethodInfo createSetterMethod = typeof(JsonPopulator<T>)
                .GetMethod(nameof(CreateSetterDelegate), BindingFlags.Static | BindingFlags.NonPublic)!
                .MakeGenericMethod(type);
            setterDelegate = createSetterMethod.Invoke(null, [paramTarget, paramVal, assign]);
        }

        if (type == typeof(string) && setterDelegate is null)
            return (ref T target, scoped ref Utf8JsonReader reader, StringInternerDelegate? _, scoped ref JsonReadContext context) =>
                throw new JsonException($"Cannot assign JSON member {typeof(T).Name}.{member.Name} without a setter.");

        if (type == typeof(double) && setterDelegate is not null) return CreateParser<double>(setterDelegate, ParserHelpers.ParseDouble, useInterner);
        if (type == typeof(decimal) && setterDelegate is not null) return CreateParser<decimal>(setterDelegate, ParserHelpers.ParseDecimal, useInterner);
        if (type == typeof(long) && setterDelegate is not null) return CreateParser<long>(setterDelegate, ParserHelpers.ParseLong, useInterner);
        if (type == typeof(int) && setterDelegate is not null) return CreateParser<int>(setterDelegate, ParserHelpers.ParseInt, useInterner);
        if (type == typeof(bool) && setterDelegate is not null) return CreateParser<bool>(setterDelegate, ParserHelpers.ParseBool, useInterner);
        if (type == typeof(string) && setterDelegate is not null) return CreateParser<string>(setterDelegate, ParserHelpers.ParseString, useInterner);
        if (type == typeof(DateTime) && setterDelegate is not null) return CreateParser<DateTime>(setterDelegate, ParserHelpers.ParseDateTime, useInterner);
        if (type == typeof(Guid) && setterDelegate is not null) return CreateParser<Guid>(setterDelegate, ParserHelpers.ParseGuid, useInterner);

        // Fixed-size string types - zero allocation, no interning needed
        if (type == typeof(FixedString8) && setterDelegate is not null) return CreateFixedStringParser<FixedString8>(setterDelegate, rejectTruncation);
        if (type == typeof(FixedString16) && setterDelegate is not null) return CreateFixedStringParser<FixedString16>(setterDelegate, rejectTruncation);
        if (type == typeof(FixedString32) && setterDelegate is not null) return CreateFixedStringParser<FixedString32>(setterDelegate, rejectTruncation);
        if (type == typeof(FixedString64) && setterDelegate is not null) return CreateFixedStringParser<FixedString64>(setterDelegate, rejectTruncation);
        if (type == typeof(FixedString128) && setterDelegate is not null) return CreateFixedStringParser<FixedString128>(setterDelegate, rejectTruncation);

        if (type.IsEnum && setterDelegate is not null)
        {
            MethodInfo createEnumParser = typeof(JsonPopulator<T>)
                .GetMethod(nameof(CreateEnumParser), BindingFlags.Static | BindingFlags.NonPublic)!
                .MakeGenericMethod(type);
            return (PropAction)createEnumParser.Invoke(null, [setterDelegate])!;
        }

        if (!IsCollectionType(type)) ValidateObjectType(type);
        MethodInfo createGetterMethod = typeof(JsonPopulator<T>)
            .GetMethod(nameof(CreateGetterDelegate), BindingFlags.Static | BindingFlags.NonPublic)!
            .MakeGenericMethod(type);
        object getterDelegate = createGetterMethod.Invoke(null, [paramTarget, memberExpr])!;

        if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(List<>))
        {
            Type itemType = type.GetGenericArguments()[0];
            MethodInfo createListParser = typeof(JsonPopulator<T>)
                .GetMethod(nameof(CreateListParser), BindingFlags.Static | BindingFlags.NonPublic)!
                .MakeGenericMethod(itemType);

            return (PropAction)createListParser.Invoke(null, [setterDelegate, getterDelegate])!;
        }

        if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(FastList<>))
        {
            Type itemType = type.GetGenericArguments()[0];
            MethodInfo createFastListParser = typeof(JsonPopulator<T>)
                .GetMethod(nameof(CreateFastListParser), BindingFlags.Static | BindingFlags.NonPublic)!
                .MakeGenericMethod(itemType);

            return (PropAction)createFastListParser.Invoke(null, [setterDelegate, getterDelegate])!;
        }

        {
            MethodInfo createComplexParser = typeof(JsonPopulator<T>)
                 .GetMethod(nameof(CreateComplexParser), BindingFlags.Static | BindingFlags.NonPublic)!
                 .MakeGenericMethod(type);

            return (PropAction)createComplexParser.Invoke(null, [setterDelegate, getterDelegate])!;
        }
    }

    private static PropAction CreateEnumParser<TEnum>(object setterObj) where TEnum : struct, Enum
    {
        var setter = (SetterDelegate<TEnum>)setterObj;
        return (ref T target, scoped ref Utf8JsonReader reader, StringInternerDelegate? _, scoped ref JsonReadContext context) =>
        {
            context.ValidateCurrentString(ref reader);
            TEnum value = EnumCodec<TEnum>.Read(ref reader);
            setter(ref target, value);
        };
    }

    private static PropAction CreateListParser<TItem>(object? setterObj, object getterObj)
    {
        var setter = (SetterDelegate<List<TItem>>?)setterObj;
        var getter = (GetterDelegate<List<TItem>>)getterObj;
        ParserDelegate<TItem>? itemParser = GetParserForItem<TItem>();

        return (ref T target, scoped ref Utf8JsonReader reader, StringInternerDelegate? interner, scoped ref JsonReadContext context) =>
        {
            if (reader.TokenType == JsonTokenType.Null)
            {
                if (setter is null) throw new JsonException("Cannot assign null to a collection without a setter.");
                setter(ref target, null!);
                return;
            }
            if (reader.TokenType != JsonTokenType.StartArray) throw new JsonException("A collection member requires an array.");

            List<TItem>? list = getter(ref target);
            if (list is null)
            {
                if (setter is null) throw new InvalidOperationException($"Cannot populate null List property without setter.");
                list = [];
                setter(ref target, list);
            }
            else
            {
                list.Clear();
            }

            while (context.Read(ref reader) && reader.TokenType != JsonTokenType.EndArray)
            {
                context.CheckCollectionAppend(list.Count);
                if (itemParser is not null)
                {
                    list.Add(itemParser(ref reader, interner, ref context));
                }
                else
                {
                    TItem item;
                    if (typeof(TItem).IsValueType)
                    {
                        item = default!;
                        JsonPopulator<TItem>.Populate(ref reader, ref item, interner, ref context);
                    }
                    else
                    {
                        item = Activator.CreateInstance<TItem>();
                        JsonPopulator<TItem>.Populate(ref reader, ref item, interner, ref context);
                    }
                    list.Add(item);
                }
            }
        };
    }

    private static PropAction CreateFastListParser<TItem>(object? setterObj, object getterObj)
    {
        var setter = (SetterDelegate<FastList<TItem>>?)setterObj;
        var getter = (GetterDelegate<FastList<TItem>>)getterObj;
        ParserDelegate<TItem>? itemParser = GetParserForItem<TItem>();

        return (ref T target, scoped ref Utf8JsonReader reader, StringInternerDelegate? interner, scoped ref JsonReadContext context) =>
        {
            if (reader.TokenType == JsonTokenType.Null)
            {
                if (setter is null) throw new JsonException("Cannot assign null to a collection without a setter.");
                setter(ref target, null!);
                return;
            }
            if (reader.TokenType != JsonTokenType.StartArray) throw new JsonException("A collection member requires an array.");

            FastList<TItem> list = getter(ref target) ?? throw new InvalidOperationException($"FastList property must be initialized.");
            list.Clear();

            while (context.Read(ref reader) && reader.TokenType != JsonTokenType.EndArray)
            {
                context.CheckCollectionAppend(list.Count);
                list.CheckCanAppend();
                if (typeof(TItem).IsEnum) list.Add(itemParser!(ref reader, interner, ref context));
                else
                {
                    ref TItem item = ref list.AddAndGetRef();
                    if (itemParser is not null) item = itemParser(ref reader, interner, ref context);
                    else JsonPopulator<TItem>.Populate(ref reader, ref item, interner, ref context);
                }
            }
        };
    }

    private static PropAction CreateComplexParser<TProp>(object? setterObj, object getterObj)
    {
        var setter = (SetterDelegate<TProp>?)setterObj;
        var getter = (GetterDelegate<TProp>)getterObj;
        bool isValueType = typeof(TProp).IsValueType;

        return (ref T target, scoped ref Utf8JsonReader reader, StringInternerDelegate? interner, scoped ref JsonReadContext context) =>
        {
            if (reader.TokenType == JsonTokenType.Null)
            {
                if (isValueType || setter is null) throw new JsonException("Cannot assign null to this object member.");
                setter(ref target, default!);
                return;
            }
            if (reader.TokenType is not (JsonTokenType.StartObject or JsonTokenType.StartArray))
                throw new JsonException("An object member requires an object or supported positional array.");
            TProp val = getter(ref target);

            if (!isValueType && val is null)
            {
                val = Activator.CreateInstance<TProp>();
                if (setter is not null) setter(ref target, val);
                else throw new InvalidOperationException($"Cannot create instance for null property without setter. Type: {typeof(TProp).Name}");
            }

            JsonPopulator<TProp>.Populate(ref reader, ref val, interner, ref context);

            if (isValueType && setter is not null)
            {
                setter(ref target, val);
            }
        };
    }

    private static ParserDelegate<TItem>? GetParserForItem<TItem>()
    {
        Type t = typeof(TItem);
        if (t == typeof(double)) return (ParserDelegate<TItem>)(object)new ParserDelegate<double>(ParserHelpers.ParseDouble);
        if (t == typeof(decimal)) return (ParserDelegate<TItem>)(object)new ParserDelegate<decimal>(ParserHelpers.ParseDecimal);
        if (t == typeof(long)) return (ParserDelegate<TItem>)(object)new ParserDelegate<long>(ParserHelpers.ParseLong);
        if (t == typeof(int)) return (ParserDelegate<TItem>)(object)new ParserDelegate<int>(ParserHelpers.ParseInt);
        if (t == typeof(bool)) return (ParserDelegate<TItem>)(object)new ParserDelegate<bool>(ParserHelpers.ParseBool);
        if (t == typeof(string)) return (ParserDelegate<TItem>)(object)new ParserDelegate<string>(ParserHelpers.ParseString);
        if (t == typeof(DateTime)) return (ParserDelegate<TItem>)(object)new ParserDelegate<DateTime>(ParserHelpers.ParseDateTime);
        if (t == typeof(Guid)) return (ParserDelegate<TItem>)(object)new ParserDelegate<Guid>(ParserHelpers.ParseGuid);
        if (t.IsEnum)
        {
            var read = EnumDispatch<TItem>.Read;
            return (scoped ref Utf8JsonReader reader, StringInternerDelegate? _, scoped ref JsonReadContext context) =>
            {
                context.ValidateCurrentString(ref reader);
                return read(ref reader);
            };
        }
        if (typeof(IFixedString).IsAssignableFrom(t))
            throw new NotSupportedException($"FixedString collection elements are not supported: {t.FullName}.");
        if (!IsCollectionType(t)) ValidateObjectType(t);
        return null;
    }

    private static PropAction CreateFixedStringParser<TFixed>(object setterObj, bool rejectTruncation) where TFixed : struct, IFixedString
    {
        var setter = (SetterDelegate<TFixed>)setterObj;
        return (ref T target, scoped ref Utf8JsonReader reader, StringInternerDelegate? _, scoped ref JsonReadContext context) =>
        {
            TFixed value = ParserHelpers.ParseFixed<TFixed>(ref reader, ref context, rejectTruncation);
            setter(ref target, value);
        };
    }

    private static SetterDelegate<TProp> CreateSetterDelegate<TProp>(ParameterExpression pTarget, ParameterExpression pVal, Expression body)
    {
        return Expression.Lambda<SetterDelegate<TProp>>(body, pTarget, pVal).Compile();
    }

    private static GetterDelegate<TProp> CreateGetterDelegate<TProp>(ParameterExpression pTarget, Expression body)
    {
        return Expression.Lambda<GetterDelegate<TProp>>(body, pTarget).Compile();
    }

    private static PropAction CreateParser<TProp>(object setterObj, ParserDelegate<TProp> parser, bool useInterner)
    {
        var setter = (SetterDelegate<TProp>)setterObj;
        return (ref T target, scoped ref Utf8JsonReader reader, StringInternerDelegate? interner, scoped ref JsonReadContext context) =>
        {
            TProp val = parser(ref reader, useInterner ? interner : null, ref context);
            setter(ref target, val);
        };
    }

    private delegate TProp ParserDelegate<TProp>(scoped ref Utf8JsonReader reader, StringInternerDelegate? interner, scoped ref JsonReadContext context);
}

internal static class ParserHelpers
{
    private delegate TValue DecodedParser<TValue>(ReadOnlySpan<byte> bytes);
    private static readonly string[] IsoFormats = ["yyyy-MM-dd'T'HH:mm:ss.FFFFFFFK", "yyyy-MM-dd'T'HH:mmK", "yyyy-MM-dd'T'HH", "yyyy-MM-dd"];

    private static TValue ReadDecoded<TValue>(scoped ref Utf8JsonReader reader, scoped ref JsonReadContext context,
        DecodedParser<TValue> parser, bool allowNumber = false)
    {
        if (reader.TokenType != JsonTokenType.String && !(allowNumber && reader.TokenType == JsonTokenType.Number))
            throw new JsonException("Unexpected JSON token for a scalar value.");
        if (!reader.HasValueSequence && !reader.ValueIsEscaped)
        {
            TValue value = parser(reader.ValueSpan);
            context.ConfirmStringValidation();
            return value;
        }
        int length = context.Limits.CheckTokenLength(reader.HasValueSequence ? reader.ValueSequence.Length : reader.ValueSpan.Length);
        byte[]? rental = null;
        Span<byte> bytes = length <= JsonReadLimits.StackBufferBytes
            ? stackalloc byte[JsonReadLimits.StackBufferBytes] : (rental = ArrayPool<byte>.Shared.Rent(length));
        try
        {
            int decodedLength;
            if (reader.TokenType == JsonTokenType.String) decodedLength = reader.CopyString(bytes);
            else { reader.ValueSequence.CopyTo(bytes); decodedLength = length; }
            TValue value = parser(bytes[..decodedLength]);
            context.ConfirmStringValidation();
            return value;
        }
        catch (ArgumentException error) { throw new JsonException("Invalid JSON string encoding.", error); }
        catch (InvalidOperationException error) { throw new JsonException("Invalid JSON string encoding.", error); }
        finally { if (rental is not null) ArrayPool<byte>.Shared.Return(rental); }
    }

    public static double ParseDouble(scoped ref Utf8JsonReader reader, StringInternerDelegate? _, scoped ref JsonReadContext context)
    {
        if (reader.TokenType == JsonTokenType.Number && !reader.HasValueSequence)
        {
            if (reader.TryGetDouble(out double value) && double.IsFinite(value)) return value;
            throw new JsonException("Invalid finite Double value.");
        }
        return ReadDecoded(ref reader, ref context, ParseDoubleBytes, allowNumber: true);
    }
    private static double ParseDoubleBytes(ReadOnlySpan<byte> bytes)
    {
        if (Utf8Parser.TryParse(bytes, out double value, out int consumed) && consumed == bytes.Length && double.IsFinite(value)) return value;
        throw new JsonException("Invalid finite Double value.");
    }

    public static decimal ParseDecimal(scoped ref Utf8JsonReader reader, StringInternerDelegate? _, scoped ref JsonReadContext context)
    {
        if (reader.TokenType == JsonTokenType.Number && !reader.HasValueSequence)
        {
            if (reader.TryGetDecimal(out decimal value)) return value;
            throw new JsonException("Invalid Decimal value.");
        }
        return ReadDecoded(ref reader, ref context, ParseDecimalBytes, allowNumber: true);
    }
    private static decimal ParseDecimalBytes(ReadOnlySpan<byte> bytes)
    {
        if (Utf8Parser.TryParse(bytes, out decimal value, out int consumed) && consumed == bytes.Length) return value;
        throw new JsonException("Invalid Decimal value.");
    }

    public static long ParseLong(scoped ref Utf8JsonReader reader, StringInternerDelegate? _, scoped ref JsonReadContext context)
    {
        if (reader.TokenType == JsonTokenType.Number && !reader.HasValueSequence)
        {
            if (reader.TryGetInt64(out long value)) return value;
            throw new JsonException("Invalid Int64 value.");
        }
        return ReadDecoded(ref reader, ref context, ParseLongBytes, allowNumber: true);
    }
    private static long ParseLongBytes(ReadOnlySpan<byte> bytes)
    {
        if (Utf8Parser.TryParse(bytes, out long value, out int consumed) && consumed == bytes.Length) return value;
        throw new JsonException("Invalid Int64 value.");
    }

    public static int ParseInt(scoped ref Utf8JsonReader reader, StringInternerDelegate? _, scoped ref JsonReadContext context)
    {
        if (reader.TokenType == JsonTokenType.Number && !reader.HasValueSequence)
        {
            if (reader.TryGetInt32(out int value)) return value;
            throw new JsonException("Invalid Int32 value.");
        }
        return ReadDecoded(ref reader, ref context, ParseIntBytes, allowNumber: true);
    }
    private static int ParseIntBytes(ReadOnlySpan<byte> bytes)
    {
        if (Utf8Parser.TryParse(bytes, out int value, out int consumed) && consumed == bytes.Length) return value;
        throw new JsonException("Invalid Int32 value.");
    }

    public static bool ParseBool(scoped ref Utf8JsonReader reader, StringInternerDelegate? _, scoped ref JsonReadContext context)
    {
        if (reader.TokenType == JsonTokenType.True) return true;
        if (reader.TokenType == JsonTokenType.False) return false;
        if (reader.TokenType == JsonTokenType.String)
        {
            context.ValidateCurrentString(ref reader);
            if (reader.ValueTextEquals("true"u8)) return true;
            if (reader.ValueTextEquals("false"u8)) return false;
        }
        throw new JsonException("Expected true, false, or their exact string representations.");
    }

    public static string ParseString(scoped ref Utf8JsonReader reader, StringInternerDelegate? interner, scoped ref JsonReadContext context)
    {
        if (reader.TokenType is not (JsonTokenType.String or JsonTokenType.Null)) throw new JsonException("Expected a string or null.");
        string value = AbstractParser.GetStringInterned(ref reader, interner, context.Limits)!;
        context.ConfirmStringValidation();
        return value;
    }

    internal static TFixed ParseFixed<TFixed>(scoped ref Utf8JsonReader reader, scoped ref JsonReadContext context, bool rejectTruncation)
        where TFixed : struct, IFixedString
    {
        // Two cached generic method groups keep the policy out of mutable global state.
        return ReadDecoded<TFixed>(ref reader, ref context, rejectTruncation ? StrictFixed<TFixed> : TruncatedFixed<TFixed>);
    }
    private static TFixed StrictFixed<TFixed>(ReadOnlySpan<byte> bytes) where TFixed : struct, IFixedString
    {
        TFixed value = default;
        if (!value.TrySet(bytes)) throw new JsonException("FixedString value is invalid UTF-8 or exceeds capacity.");
        return value;
    }
    private static TFixed TruncatedFixed<TFixed>(ReadOnlySpan<byte> bytes) where TFixed : struct, IFixedString
    {
        TFixed value = default;
        try { value.Set(bytes); }
        catch (ArgumentException error) { throw new JsonException("Invalid FixedString UTF-8 value.", error); }
        return value;
    }

    public static DateTime ParseDateTime(scoped ref Utf8JsonReader reader, StringInternerDelegate? _, scoped ref JsonReadContext context)
    {
        if (reader.TokenType == JsonTokenType.Number) return ParseUnixTimestamp(ParseLong(ref reader, null, ref context));
        if (reader.TokenType != JsonTokenType.String) throw new JsonException("Expected a timestamp string or number.");
        context.ValidateCurrentString(ref reader);
        if (reader.TryGetDateTime(out DateTime value)) return value;
        return ReadDecoded(ref reader, ref context, ParseTimestampBytes);
    }
    private static DateTime ParseTimestampBytes(ReadOnlySpan<byte> bytes)
    {
        if (bytes.IsEmpty) throw new JsonException("An empty timestamp is invalid.");
        // ISO 8601 strings containing escaped characters have already been decoded here.
        if (bytes.Length >= 10 && bytes[4] == (byte)'-' && bytes[7] == (byte)'-')
        {
            char[]? rental = null;
            Span<char> chars = bytes.Length <= JsonReadLimits.StackBufferBytes / sizeof(char)
                ? stackalloc char[JsonReadLimits.StackBufferBytes / sizeof(char)] : (rental = ArrayPool<char>.Shared.Rent(bytes.Length));
            try
            {
                if (!FixedStringHelpers.IsValidUtf8(bytes)) throw new JsonException("Invalid timestamp UTF-8.");
                int count = Encoding.UTF8.GetChars(bytes, chars);
                // Match Utf8JsonReader: accept up to sixteen fractional digits and retain seven ticks digits.
                int fractionDot = chars[..count].IndexOf('.');
                if (fractionDot >= 0)
                {
                    int fractionEnd = fractionDot + 1;
                    while (fractionEnd < count && chars[fractionEnd] is >= '0' and <= '9') fractionEnd++;
                    int fractionDigits = fractionEnd - fractionDot - 1;
                    if (fractionDigits == 0 || fractionDigits > 16) throw new JsonException("Invalid ISO timestamp fraction.");
                    if (fractionDigits > 7)
                    {
                        chars[fractionEnd..count].CopyTo(chars[(fractionDot + 8)..]);
                        count -= fractionDigits - 7;
                    }
                }
                if (DateTime.TryParseExact(chars[..count],
                    IsoFormats,
                    System.Globalization.CultureInfo.InvariantCulture,
                    System.Globalization.DateTimeStyles.RoundtripKind, out DateTime date)) return date;
            }
            finally { if (rental is not null) ArrayPool<char>.Shared.Return(rental); }
            throw new JsonException("Invalid timestamp string.");
        }
        int dot = bytes.IndexOf((byte)'.');
        ReadOnlySpan<byte> integer = dot < 0 ? bytes : bytes[..dot];
        long whole = ParseLongBytes(integer);
        DateTime result = ParseUnixTimestamp(whole);
        if (dot < 0) return result;
        ReadOnlySpan<byte> fraction = bytes[(dot + 1)..];
        if (fraction.IsEmpty) throw new JsonException("Timestamp fraction is empty.");
        int tickDigits = whole < 10_000_000_000L ? 7 : 4;
        long ticks = 0;
        for (int i = 0; i < fraction.Length; i++)
        {
            if (fraction[i] < (byte)'0' || fraction[i] > (byte)'9') throw new JsonException("Invalid timestamp fraction.");
            if (i < tickDigits) ticks = ticks * 10 + fraction[i] - (byte)'0';
        }
        for (int i = fraction.Length; i < tickDigits; i++) ticks *= 10;
        try { return result.AddTicks(bytes[0] == (byte)'-' ? -ticks : ticks); }
        catch (ArgumentOutOfRangeException error) { throw new JsonException("Timestamp exceeds DateTime range.", error); }
    }
    private static DateTime ParseUnixTimestamp(long value)
    {
        try
        {
            return value < 10_000_000_000L ? DateTimeOffset.FromUnixTimeSeconds(value).UtcDateTime
                : DateTimeOffset.FromUnixTimeMilliseconds(value).UtcDateTime;
        }
        catch (ArgumentOutOfRangeException error) { throw new JsonException("Timestamp exceeds DateTime range.", error); }
    }

    public static Guid ParseGuid(scoped ref Utf8JsonReader reader, StringInternerDelegate? _, scoped ref JsonReadContext context)
        => ReadDecoded(ref reader, ref context, ParseGuidBytes);
    private static Guid ParseGuidBytes(ReadOnlySpan<byte> bytes)
    {
        if (Utf8Parser.TryParse(bytes, out Guid value, out int consumed) && consumed == bytes.Length) return value;
        throw new JsonException("Invalid Guid value.");
    }
}
