# JSON reading correctness (A5)

A5 makes invalid values fail explicitly while preserving partial updates, caller-owned models and the [A3 resource budgets](json-read-limits.md) and [A4 retention policies](retention-limits.md).

## FixedString values

Capacity and Length are UTF-8 byte counts. All five FixedString types validate the entire source, including text beyond their capacity. `Set` truncates a valid value only before a complete Unicode scalar. Invalid UTF-8 or unpaired UTF-16 surrogates throw an argument exception before modifying the value. Direct `Set((string)null)` keeps its existing empty-string behavior.

`TrySet(ReadOnlySpan<byte>)` and `TrySet(string)` are available on every type and IFixedString. They return false for invalid text or insufficient capacity, preserving the previous value. A null string is treated as empty, as with Set. `SetLength` validates both the range and the resulting UTF-8 prefix; it cannot cut a multibyte scalar in half. Mutable owner-bound spans remain a caller responsibility: arbitrary writes can still invalidate stored bytes.

When reading JSON, escape sequences are decoded before applying FixedString capacity. Default reading preserves scalar-safe truncation. Apply `[JsonRejectTruncation]` to a FixedString property or field to require that the complete decoded value fit; overflow produces JsonException. The attribute on another member type is a metadata error. Use it for identifiers, routing keys and signed fields where merging different long inputs through truncation is unacceptable. There is no heuristic based on a member's name. Root and collection-element FixedString support is not expanded by this attribute.

```cs
public sealed class Update
{
    [JsonRejectTruncation]
    public FixedString16 Symbol { get; set; }
    public FixedString32 Description { get; set; }
}
```

## Values and document boundaries

Numeric handlers require a supported token type, successful conversion and full consumption of decoded content. Quoted numbers remain supported, including JSON-escaped digits. Empty or malformed values, overflow and non-finite doubles fail with JsonException instead of returning zero or a default. Guid and date values keep their supported valid formats and reject invalid values explicitly. Bool accepts JSON true/false and the exact strings "true"/"false". Enum range and name rules from [A2](enum-safety.md) remain in effect.

Known members consume exactly one value. A nested object cannot substitute its property for a scalar member of its parent. Unknown values are skipped as complete values under the same budgets. Escaped property names match their decoded text instead of being filtered out by their raw encoded length.

Span and sequence Populate overloads require exactly one complete document, with optional trailing JSON whitespace. A second root value or malformed trailing input fails. External-reader overloads consume one value and leave the following separator or value to the caller. Their A3 relative budgets remain in force. Resource-only routing scans keep their separate first-value contract pending A7.

## Null, metadata and ownership

An absent member preserves the previous value. Explicit null assigns null to a supported reference member with a setter; it is not interpreted as absence. A member that cannot accept null fails explicitly, including nonnullable value types and getter-only reference members. This does not add Nullable, array or dictionary support.

Model preparation no longer silently discards failed handlers. Unsupported mappings and invalid annotations report the model, member and cause. Code relying on invalid input producing zero, ignored metadata failures or unvalidated trailing content must adapt to explicit errors.

Population remains in place and may partially modify a target before an error. Do not publish a failed result. To preserve the last valid snapshot, populate a second prepared graph with no shared mutable children and switch ownership only after success. Full independent snapshots also require the owner's reset policy; see [FastList reset and snapshots](retention-limits.md#clear-deep-reset-and-snapshots).

## Legacy test migration

Three imported test files, JsonPopulatorGuidTests.cs, JsonPopulatorTests.cs and ParserContractTests.cs, used to expect default Guid/date values or zero for an invalid quoted number. Their negative cases now require JsonException and, for Guid/date, preservation of the previous member; positive cases remain unchanged. The original fingerprints remain in provenance and historical bundles. The amendment validator permits only these three exact test paths, requiring their original baseline hash, current successor hash and this rationale. Other imported tests and historical measurement files remain protected.

## Bounded follow-up: avoid duplicate Unicode work

The internal read context tracks whether the current string still needs Unicode validation. A successful strict conversion or exact match to a prepared valid UTF-8 property name can certify the token. Before advancing, skipping a scalar or completing the root, the context validates any pending string. Unknown names/values remain checked; escaped names, enum, bool and dates retain their early check. No public trust mode is exposed, and public Set/TrySet and resource budgets keep their independent checks.
