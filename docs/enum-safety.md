# Enum conversion and naming after A2

A2 replaces the enum paths affected by F4 and F7. It supports all eight C# enum underlying types (`sbyte`, `byte`, `short`, `ushort`, `int`, `uint`, `long`, `ulong`) without reading memory through a different-sized reference or truncating values to `Int32`.

## Reading

An enum accepts an integer JSON number, an integer in a JSON string, or a declared name. Numeric input must fit the actual underlying type; undefined numeric values within that range are allowed. The integer parser must consume every decoded byte. Fractions, exponents, empty strings, unknown names, numeric suffixes, overflow, `null` and other token kinds raise `JsonException` before the property setter runs. Quoted integers accept the integer grammar of `Utf8Parser`, including a leading plus for signed types; whitespace is not trimmed. Unsigned types reject negative input.

`JsonPropertyName` on enum fields replaces their CLR spelling. Exact UTF-8 name matches, including Unicode, use `Utf8JsonReader.ValueTextEquals`. Fallback name matching preserves the existing ASCII case-insensitive behavior. It does not add Unicode case folding. JSON escape sequences are decoded before fallback name matching or integer parsing, including escape sequences and UTF-8 characters crossing sequence segments. Declared names take precedence over numeric parsing if a custom name itself contains digits.

The same prepared reader handles enum properties, fields, positional members, roots, and elements of `List<TEnum>` and `FastList<TEnum>`, including root collections. A failed collection parse can leave earlier valid elements; it does not append a default element for the invalid enum. An absent member preserves its previous value. Populate still mutates in place: callers must not publish a partially updated model after an exception. Full-document validation and the behavior of other primitive types remain separate remediation work.

## Writing

Declared values are written as JSON strings using their UTF-8 names. Aliases use a deterministic rule: sort CLR field names with `StringComparer.Ordinal` and select the first field for each numeric value, applying that field's `JsonPropertyName`. All aliases remain accepted on input. If effective input names collide, exact matching and then ASCII-insensitive fallback each choose the first matching field in that same order.

Values without a declared name are written as JSON **numbers**, preserving the full underlying range and signedness. `[Flags]` does not synthesize comma-separated names: an explicitly named combination uses its name; an unnamed combination uses its integer. Empty enums therefore always write numbers. Cache size depends on declared constants, including a dictionary entry per distinct numeric value, rather than the distance between the smallest and largest values.

`JsonToString` on an enum member requires a cached declared name. An unnamed value raises `JsonException` instead of silently switching to a number or calling `Enum.ToString`. On an enum `List`/`FastList` member it applies to each element, including positional collection members. The attribute controls writing only; reading continues to accept in-range numbers. `JsonToMs` and `JsonToStringMs` retain their DateTime-only meaning and do not transform enum values. Other converter attributes are outside this demo's converter model. Header formatting retains its separate existing contract.

The writer shares the enum codec for object properties, positional members, standalone enum values, and enum `List`/`FastList` elements and roots. Each supported element writes one JSON value. A write exception may leave incomplete output, which the caller must discard.

## Prepared operations and verification

[EnumCodec](../src/ZeroAlloc.Json/Infrastructure/Serialization/EnumCodec.cs) prepares checked numeric conversions and numeric writer delegates with BCL expression trees. The conversion checks the real underlying range before constructing the enum. It uses no `Unsafe` reinterpretation, `Enum.ToObject`, hot reflection, or per-operation boxing. Reflection and boxed enum field constants occur only during metadata initialization. A typed dictionary uses the BCL enum comparer.

Short segmented numeric and escaped fallback tokens use a fixed 256-byte stack buffer. Longer fallback tokens rent from `ArrayPool<byte>` and return the array in `finally`, including on a parse error. Cold initialization and cold pool rental can allocate. General message/token budgets belong to A3; this change adds no global resource-limit guarantee.

[EnumSafetyTests](../tests/ZeroAlloc.Json.Tests/EnumSafetyTests.cs) cover all underlying boundaries and overflow, named signed and unsigned values, sparse and empty enums, aliases, flags, string attributes, escape decoding and every two-segment split of representative property/collection inputs. They compare common numeric output with `System.Text.Json`, inspect collection output with `JsonDocument`, and check warmed allocations for all eight types on supported property and collection paths. These allocation checks are scoped to short tokens, prepared model metadata, reusable collection capacity and writer buffers; they do not imply an allocation guarantee for arbitrary JSON.

[Source amendments](source-amendments.json) preserve the original import hashes and record the changed reader and writer hashes. The A1 owner-borrowing changes and their [migration guide](fixed-string-safety.md) remain in effect. Historical import manifests and benchmark evidence are retained unchanged.
