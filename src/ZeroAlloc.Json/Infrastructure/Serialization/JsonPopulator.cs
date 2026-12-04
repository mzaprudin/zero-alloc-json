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
            _rootAction = (ref T target, scoped ref Utf8JsonReader reader, StringInternerDelegate? _, scoped ref JsonReadContext context) => target = EnumDispatch<T>.Read(ref reader);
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

        // 2. Map properties/fields
        var properties = typeof(T).GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => (p.CanWrite || IsCollectionType(p.PropertyType) || (p.PropertyType.IsClass && p.PropertyType != typeof(string))) && p.GetIndexParameters().Length == 0)
            .Select(p => new { Member = (MemberInfo)p, Type = p.PropertyType, Name = p.Name });

        var fields = typeof(T).GetFields(BindingFlags.Public | BindingFlags.Instance)
            .Select(f => new { Member = (MemberInfo)f, Type = f.FieldType, Name = f.Name });

        var members = properties.Concat(fields).ToList();
        var map = new Dictionary<int, List<PropertyLookupEntry>>();
        var positionalMap = new SortedDictionary<int, PropAction>();

        foreach (var member in members)
        {
            string name = member.Name;
            var jsonAttr = member.Member.GetCustomAttribute<JsonPropertyNameAttribute>();
            if (jsonAttr is not null) name = jsonAttr.Name;

            byte[] nameBytes = Encoding.UTF8.GetBytes(name);
            int len = nameBytes.Length;

            try
            {
                PropAction? action = CreateAction(member.Member);
                if (action is null) continue;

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
                    positionalMap[posAttr.Position] = action;
                }
            }
            catch
            {
                continue;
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
            _positionalActions = members
                .Select(m => CreateAction(m.Member))
                .Where(a => a is not null)
                .Cast<PropAction>()
                .ToArray();
        }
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
                    _positionalActions[index]?.Invoke(ref target, ref reader, interner, ref context);
                }
                else
                {
                    context.Skip(ref reader);
                }
                index++;
            }
            return;
        }

        if (reader.TokenType != JsonTokenType.StartObject) return;
        if (_lookup is null || _lookup.Length == 0) return;

        while (context.Read(ref reader))
        {
            if (reader.TokenType == JsonTokenType.EndObject) return;

            if (reader.TokenType == JsonTokenType.PropertyName)
            {
                int len = reader.HasValueSequence ? context.Limits.CheckTokenLength(reader.ValueSequence.Length) : reader.ValueSpan.Length;

                if (len >= _minLen && len <= _maxLen)
                {
                    var candidates = _lookup[len];
                    if (candidates is not null)
                    {
                        bool found = false;
                        for (int i = 0; i < candidates.Length; i++)
                        {
                            ref readonly var entry = ref candidates[i];
                            // ValueTextEquals is highly optimized and correctly handles multi-segment ReadOnlySequence.
                            if (reader.ValueTextEquals(entry.NameBytes))
                            {
                                context.Read(ref reader);
                                entry.Action(ref target, ref reader, interner, ref context);
                                found = true;
                                break;
                            }
                        }
                        if (!found) context.Skip(ref reader);
                    }
                    else context.Skip(ref reader);
                }
                else context.Skip(ref reader);
            }
        }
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
                if (list.Count == list.Capacity) JsonReadLimits.CheckedGrowthCapacity(list.Capacity);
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

        if (type == typeof(double) && setterDelegate is not null) return CreateParser<double>(setterDelegate, ParserHelpers.ParseDouble, useInterner);
        if (type == typeof(decimal) && setterDelegate is not null) return CreateParser<decimal>(setterDelegate, ParserHelpers.ParseDecimal, useInterner);
        if (type == typeof(long) && setterDelegate is not null) return CreateParser<long>(setterDelegate, ParserHelpers.ParseLong, useInterner);
        if (type == typeof(int) && setterDelegate is not null) return CreateParser<int>(setterDelegate, ParserHelpers.ParseInt, useInterner);
        if (type == typeof(bool) && setterDelegate is not null) return CreateParser<bool>(setterDelegate, ParserHelpers.ParseBool, useInterner);
        if (type == typeof(string) && setterDelegate is not null) return CreateParser<string>(setterDelegate, ParserHelpers.ParseString, useInterner);
        if (type == typeof(DateTime) && setterDelegate is not null) return CreateParser<DateTime>(setterDelegate, ParserHelpers.ParseDateTime, useInterner);
        if (type == typeof(Guid) && setterDelegate is not null) return CreateParser<Guid>(setterDelegate, ParserHelpers.ParseGuid, useInterner);

        // Fixed-size string types - zero allocation, no interning needed
        if (type == typeof(FixedString8) && setterDelegate is not null) return CreateParser<FixedString8>(setterDelegate, ParserHelpers.ParseFixedString8, useInterner: false);
        if (type == typeof(FixedString16) && setterDelegate is not null) return CreateParser<FixedString16>(setterDelegate, ParserHelpers.ParseFixedString16, useInterner: false);
        if (type == typeof(FixedString32) && setterDelegate is not null) return CreateParser<FixedString32>(setterDelegate, ParserHelpers.ParseFixedString32, useInterner: false);
        if (type == typeof(FixedString64) && setterDelegate is not null) return CreateParser<FixedString64>(setterDelegate, ParserHelpers.ParseFixedString64, useInterner: false);
        if (type == typeof(FixedString128) && setterDelegate is not null) return CreateParser<FixedString128>(setterDelegate, ParserHelpers.ParseFixedString128, useInterner: false);

        if (type.IsEnum && setterDelegate is not null)
        {
            MethodInfo createEnumParser = typeof(JsonPopulator<T>)
                .GetMethod(nameof(CreateEnumParser), BindingFlags.Static | BindingFlags.NonPublic)!
                .MakeGenericMethod(type);
            return (PropAction)createEnumParser.Invoke(null, [setterDelegate])!;
        }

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

            return (PropAction)createFastListParser.Invoke(null, [getterDelegate])!;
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
            if (reader.TokenType != JsonTokenType.StartArray) { context.Skip(ref reader); return; }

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

    private static PropAction CreateFastListParser<TItem>(object getterObj)
    {
        var getter = (GetterDelegate<FastList<TItem>>)getterObj;
        ParserDelegate<TItem>? itemParser = GetParserForItem<TItem>();

        return (ref T target, scoped ref Utf8JsonReader reader, StringInternerDelegate? interner, scoped ref JsonReadContext context) =>
        {
            if (reader.TokenType != JsonTokenType.StartArray) { context.Skip(ref reader); return; }

            FastList<TItem> list = getter(ref target) ?? throw new InvalidOperationException($"FastList property must be initialized.");
            list.Clear();

            while (context.Read(ref reader) && reader.TokenType != JsonTokenType.EndArray)
            {
                context.CheckCollectionAppend(list.Count);
                if (list.Count == list.Capacity) JsonReadLimits.CheckedGrowthCapacity(list.Capacity);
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
            return (scoped ref Utf8JsonReader reader, StringInternerDelegate? _, scoped ref JsonReadContext context) => read(ref reader);
        }
        return null;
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
    private const long MinUnixTimeSeconds = -62_135_596_800L;
    private const long MaxUnixTimeSeconds = 253_402_300_799L;
    private const long MinUnixTimeMilliseconds = -62_135_596_800_000L;
    private const long MaxUnixTimeMilliseconds = 253_402_300_799_999L;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double ParseDouble(scoped ref Utf8JsonReader reader, StringInternerDelegate? _, scoped ref JsonReadContext context)
    {
        if (reader.TokenType == JsonTokenType.Number)
        {
            if (!reader.HasValueSequence) return reader.GetDouble();
            int len = context.Limits.CheckTokenLength(reader.ValueSequence.Length);
            byte[]? rented = null;
            Span<byte> buffer = len <= JsonReadLimits.StackBufferBytes ? stackalloc byte[len] : (rented = ArrayPool<byte>.Shared.Rent(len)).AsSpan(0, len);
            try
            {
                reader.ValueSequence.CopyTo(buffer);
                Utf8Parser.TryParse(buffer, out double val, out int _);
                return val;
            }
            finally
            {
                if (rented is not null) ArrayPool<byte>.Shared.Return(rented);
            }
        }
        if (reader.TokenType == JsonTokenType.String)
        {
            if (!reader.HasValueSequence)
            {
                Utf8Parser.TryParse(reader.ValueSpan, out double val, out int _);
                return val;
            }

            int len = context.Limits.CheckTokenLength(reader.ValueSequence.Length);
            byte[]? rented = null;
            Span<byte> buffer = len <= JsonReadLimits.StackBufferBytes ? stackalloc byte[len] : (rented = ArrayPool<byte>.Shared.Rent(len)).AsSpan(0, len);
            try
            {
                reader.ValueSequence.CopyTo(buffer);
                Utf8Parser.TryParse(buffer, out double valSeq, out int _);
                return valSeq;
            }
            finally
            {
                if (rented is not null) ArrayPool<byte>.Shared.Return(rented);
            }
        }
        return 0;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static decimal ParseDecimal(scoped ref Utf8JsonReader reader, StringInternerDelegate? _, scoped ref JsonReadContext context)
    {
        if (reader.TokenType == JsonTokenType.Number)
        {
            if (!reader.HasValueSequence) return reader.GetDecimal();
            int len = context.Limits.CheckTokenLength(reader.ValueSequence.Length);
            byte[]? rented = null;
            Span<byte> buffer = len <= JsonReadLimits.StackBufferBytes ? stackalloc byte[len] : (rented = ArrayPool<byte>.Shared.Rent(len)).AsSpan(0, len);
            try
            {
                reader.ValueSequence.CopyTo(buffer);
                Utf8Parser.TryParse(buffer, out decimal val, out int _);
                return val;
            }
            finally
            {
                if (rented is not null) ArrayPool<byte>.Shared.Return(rented);
            }
        }
        if (reader.TokenType == JsonTokenType.String)
        {
            if (!reader.HasValueSequence)
            {
                Utf8Parser.TryParse(reader.ValueSpan, out decimal val, out int _);
                return val;
            }

            int len = context.Limits.CheckTokenLength(reader.ValueSequence.Length);
            byte[]? rented = null;
            Span<byte> buffer = len <= JsonReadLimits.StackBufferBytes ? stackalloc byte[len] : (rented = ArrayPool<byte>.Shared.Rent(len)).AsSpan(0, len);
            try
            {
                reader.ValueSequence.CopyTo(buffer);
                Utf8Parser.TryParse(buffer, out decimal valSeq, out int _);
                return valSeq;
            }
            finally
            {
                if (rented is not null) ArrayPool<byte>.Shared.Return(rented);
            }
        }
        return 0;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static long ParseLong(scoped ref Utf8JsonReader reader, StringInternerDelegate? _, scoped ref JsonReadContext context)
    {
        if (reader.TokenType == JsonTokenType.Number)
        {
            if (!reader.HasValueSequence) return reader.GetInt64();
            int len = context.Limits.CheckTokenLength(reader.ValueSequence.Length);
            byte[]? rented = null;
            Span<byte> buffer = len <= JsonReadLimits.StackBufferBytes ? stackalloc byte[len] : (rented = ArrayPool<byte>.Shared.Rent(len)).AsSpan(0, len);
            try
            {
                reader.ValueSequence.CopyTo(buffer);
                Utf8Parser.TryParse(buffer, out long val, out int _);
                return val;
            }
            finally
            {
                if (rented is not null) ArrayPool<byte>.Shared.Return(rented);
            }
        }
        if (reader.TokenType == JsonTokenType.String)
        {
            if (!reader.HasValueSequence)
            {
                Utf8Parser.TryParse(reader.ValueSpan, out long val, out int _);
                return val;
            }

            int len = context.Limits.CheckTokenLength(reader.ValueSequence.Length);
            byte[]? rented = null;
            Span<byte> buffer = len <= JsonReadLimits.StackBufferBytes ? stackalloc byte[len] : (rented = ArrayPool<byte>.Shared.Rent(len)).AsSpan(0, len);
            try
            {
                reader.ValueSequence.CopyTo(buffer);
                Utf8Parser.TryParse(buffer, out long valSeq, out int _);
                return valSeq;
            }
            finally
            {
                if (rented is not null) ArrayPool<byte>.Shared.Return(rented);
            }
        }
        return 0;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int ParseInt(scoped ref Utf8JsonReader reader, StringInternerDelegate? _, scoped ref JsonReadContext context)
    {
        if (reader.TokenType == JsonTokenType.Number)
        {
            if (!reader.HasValueSequence) return reader.GetInt32();
            int len = context.Limits.CheckTokenLength(reader.ValueSequence.Length);
            byte[]? rented = null;
            Span<byte> buffer = len <= JsonReadLimits.StackBufferBytes ? stackalloc byte[len] : (rented = ArrayPool<byte>.Shared.Rent(len)).AsSpan(0, len);
            try
            {
                reader.ValueSequence.CopyTo(buffer);
                Utf8Parser.TryParse(buffer, out int val, out int _);
                return val;
            }
            finally
            {
                if (rented is not null) ArrayPool<byte>.Shared.Return(rented);
            }
        }
        if (reader.TokenType == JsonTokenType.String)
        {
            if (!reader.HasValueSequence)
            {
                Utf8Parser.TryParse(reader.ValueSpan, out int val, out int _);
                return val;
            }

            int len = context.Limits.CheckTokenLength(reader.ValueSequence.Length);
            byte[]? rented = null;
            Span<byte> buffer = len <= JsonReadLimits.StackBufferBytes ? stackalloc byte[len] : (rented = ArrayPool<byte>.Shared.Rent(len)).AsSpan(0, len);
            try
            {
                reader.ValueSequence.CopyTo(buffer);
                Utf8Parser.TryParse(buffer, out int valSeq, out int _);
                return valSeq;
            }
            finally
            {
                if (rented is not null) ArrayPool<byte>.Shared.Return(rented);
            }
        }
        return 0;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool ParseBool(scoped ref Utf8JsonReader reader, StringInternerDelegate? _, scoped ref JsonReadContext context)
    {
        if (reader.TokenType == JsonTokenType.True) return true;
        if (reader.TokenType == JsonTokenType.False) return false;
        if (reader.TokenType == JsonTokenType.String)
        {
            return reader.ValueTextEquals("true"u8);
        }
        return false;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static string ParseString(scoped ref Utf8JsonReader reader, StringInternerDelegate? interner, scoped ref JsonReadContext context)
    {
        return AbstractParser.GetStringInterned(ref reader, interner, context.Limits) ?? string.Empty;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static FixedString8 ParseFixedString8(scoped ref Utf8JsonReader reader, StringInternerDelegate? _, scoped ref JsonReadContext context)
    {
        var result = new FixedString8();
        if (reader.TokenType == JsonTokenType.String)
        {
            if (!reader.HasValueSequence)
            {
                result.Set(reader.ValueSpan);
            }
            else
            {
                int len = context.Limits.CheckTokenLength(reader.ValueSequence.Length);
                if (len <= FixedString8.Capacity)
                {
                    Span<byte> buffer = stackalloc byte[len];
                    reader.ValueSequence.CopyTo(buffer);
                    result.Set(buffer);
                }
                else
                {
                    Span<byte> buffer = stackalloc byte[FixedString8.Capacity];
                    reader.ValueSequence.Slice(0, FixedString8.Capacity).CopyTo(buffer);
                    result.Set(buffer);
                }
            }
        }
        return result;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static FixedString16 ParseFixedString16(scoped ref Utf8JsonReader reader, StringInternerDelegate? _, scoped ref JsonReadContext context)
    {
        var result = new FixedString16();
        if (reader.TokenType == JsonTokenType.String)
        {
            if (!reader.HasValueSequence)
            {
                result.Set(reader.ValueSpan);
            }
            else
            {
                int len = context.Limits.CheckTokenLength(reader.ValueSequence.Length);
                if (len <= FixedString16.Capacity)
                {
                    Span<byte> buffer = stackalloc byte[len];
                    reader.ValueSequence.CopyTo(buffer);
                    result.Set(buffer);
                }
                else
                {
                    Span<byte> buffer = stackalloc byte[FixedString16.Capacity];
                    reader.ValueSequence.Slice(0, FixedString16.Capacity).CopyTo(buffer);
                    result.Set(buffer);
                }
            }
        }
        return result;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static FixedString32 ParseFixedString32(scoped ref Utf8JsonReader reader, StringInternerDelegate? _, scoped ref JsonReadContext context)
    {
        var result = new FixedString32();
        if (reader.TokenType == JsonTokenType.String)
        {
            if (!reader.HasValueSequence)
            {
                result.Set(reader.ValueSpan);
            }
            else
            {
                int len = context.Limits.CheckTokenLength(reader.ValueSequence.Length);
                if (len <= FixedString32.Capacity)
                {
                    Span<byte> buffer = stackalloc byte[len];
                    reader.ValueSequence.CopyTo(buffer);
                    result.Set(buffer);
                }
                else
                {
                    Span<byte> buffer = stackalloc byte[FixedString32.Capacity];
                    reader.ValueSequence.Slice(0, FixedString32.Capacity).CopyTo(buffer);
                    result.Set(buffer);
                }
            }
        }
        return result;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static FixedString64 ParseFixedString64(scoped ref Utf8JsonReader reader, StringInternerDelegate? _, scoped ref JsonReadContext context)
    {
        var result = new FixedString64();
        if (reader.TokenType == JsonTokenType.String)
        {
            if (!reader.HasValueSequence)
            {
                result.Set(reader.ValueSpan);
            }
            else
            {
                int len = context.Limits.CheckTokenLength(reader.ValueSequence.Length);
                if (len <= 128)
                {
                    Span<byte> buffer = stackalloc byte[len];
                    reader.ValueSequence.CopyTo(buffer);
                    result.Set(buffer);
                }
                else
                {
                    Span<byte> buffer = stackalloc byte[FixedString64.Capacity];
                    reader.ValueSequence.Slice(0, FixedString64.Capacity).CopyTo(buffer);
                    result.Set(buffer);
                }
            }
        }
        return result;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static FixedString128 ParseFixedString128(scoped ref Utf8JsonReader reader, StringInternerDelegate? _, scoped ref JsonReadContext context)
    {
        var result = new FixedString128();
        if (reader.TokenType == JsonTokenType.String)
        {
            if (!reader.HasValueSequence)
            {
                result.Set(reader.ValueSpan);
            }
            else
            {
                int len = context.Limits.CheckTokenLength(reader.ValueSequence.Length);
                if (len <= FixedString128.Capacity)
                {
                    Span<byte> buffer = stackalloc byte[len];
                    reader.ValueSequence.CopyTo(buffer);
                    result.Set(buffer);
                }
                else
                {
                    Span<byte> buffer = stackalloc byte[FixedString128.Capacity];
                    reader.ValueSequence.Slice(0, FixedString128.Capacity).CopyTo(buffer);
                    result.Set(buffer);
                }
            }
        }
        return result;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static DateTime ParseDateTime(scoped ref Utf8JsonReader reader, StringInternerDelegate? _, scoped ref JsonReadContext context)
    {
        if (reader.TokenType == JsonTokenType.Number)
        {
            if (reader.TryGetInt64(out long val))
            {
                return ParseUnixTimestamp(val);
            }
        }
        else if (reader.TokenType == JsonTokenType.String)
        {
            if (reader.TryGetDateTime(out DateTime dt))
                return dt;

            if (!reader.HasValueSequence)
            {
                return ParseHighPrecisionTimestamp(reader.ValueSpan, context.Limits);
            }

            int len = context.Limits.CheckTokenLength(reader.ValueSequence.Length);
            byte[]? rented = null;
            Span<byte> buffer = len <= JsonReadLimits.StackBufferBytes ? stackalloc byte[len] : (rented = ArrayPool<byte>.Shared.Rent(len)).AsSpan(0, len);
            try
            {
                reader.ValueSequence.CopyTo(buffer);
                return ParseHighPrecisionTimestamp(buffer, context.Limits);
            }
            finally
            {
                if (rented is not null) ArrayPool<byte>.Shared.Return(rented);
            }
        }
        return default;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static DateTime ParseUnixTimestamp(long value)
    {
        // Heuristic: If < 10 billion, it's likely seconds (valid until 2286).
        // Otherwise, it's milliseconds.
        if (value < 10_000_000_000L)
        {
            return value >= MinUnixTimeSeconds && value <= MaxUnixTimeSeconds
                ? DateTimeOffset.FromUnixTimeSeconds(value).UtcDateTime
                : default;
        }

        return value >= MinUnixTimeMilliseconds && value <= MaxUnixTimeMilliseconds
            ? DateTimeOffset.FromUnixTimeMilliseconds(value).UtcDateTime
            : default;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static DateTime ParseHighPrecisionTimestamp(ReadOnlySpan<byte> value, JsonReadLimits limits)
    {
        try
        {
            return global::GapSonar.Core.Shared.Shared.ParseHighPrecisionTimestamp(value, limits);
        }
        catch (ArgumentOutOfRangeException)
        {
            return default;
        }
        catch (OverflowException)
        {
            return default;
        }
        catch (FormatException)
        {
            return default;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static Guid ParseGuid(scoped ref Utf8JsonReader reader, StringInternerDelegate? _, scoped ref JsonReadContext context)
    {
        if (reader.TokenType == JsonTokenType.String)
        {
            if (reader.TryGetGuid(out Guid guid))
                return guid;

            if (!reader.HasValueSequence)
            {
                if (Utf8Parser.TryParse(reader.ValueSpan, out Guid val, out int _))
                    return val;
            }
            else
            {
                int len = context.Limits.CheckTokenLength(reader.ValueSequence.Length);
                byte[]? rented = null;
                Span<byte> buffer = len <= JsonReadLimits.StackBufferBytes ? stackalloc byte[len] : (rented = ArrayPool<byte>.Shared.Rent(len)).AsSpan(0, len);
                try
                {
                    reader.ValueSequence.CopyTo(buffer);
                    if (Utf8Parser.TryParse(buffer, out Guid valSeq, out int _))
                        return valSeq;
                }
                finally
                {
                    if (rented is not null) ArrayPool<byte>.Shared.Return(rented);
                }
            }
        }
        return Guid.Empty;
    }
}
