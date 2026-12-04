# FixedString owner borrowing after A1

A1 removes the instance `Span`, `ReadOnlySpan` and `RawSpan` getters from `IFixedString` and the five built-in fixed-string structs. These getters could return a view into a value copy without preserving the owner's lifetime. `FixedStringHelpers.CreateSpan` and `CreateReadOnlySpan` are also removed. This is a breaking API change; retaining the old unchecked entry points would retain the memory-safety defect.

The solution, projects, namespaces and inline buffer sizes are unchanged. The storage still resides in the fixed-string value. Parsing formats, string truncation and logical `Clear` behavior are preserved by this package.

## Borrow from a concrete owner

Each concrete type exposes static methods with explicit owner references:

```cs
var symbol = new FixedString16("BTCUSDT");
ReadOnlySpan<byte> bytes = FixedString16.AsReadOnlySpan(in symbol);
Span<byte> editable = FixedString16.AsSpan(ref symbol);
Span<byte> buffer = FixedString16.AsRawSpan(ref symbol);
```

`AsSpan` covers the valid bytes; `AsRawSpan` covers the full byte capacity. Writable access requires a mutable variable passed by `ref`. Read-only access accepts an owner passed by `in`, including a readonly field. The C# compiler tracks the returned view against that reference: a view cannot escape a local copy, and a readonly field or `in` parameter cannot be passed to the writable methods.

`SetLength` now accepts only `0..Capacity`. Negative and excessive lengths throw `ArgumentOutOfRangeException` before changing the valid length. Raw writes are published by calling `SetLength` after writing the bytes. UTF-8 validation and secure erasure are separate work packages; A1 does not add either guarantee to raw writes.

## Copy values returned by properties

For an interface value or a value-returning property, copy into caller-owned storage instead of returning a borrowed span:

```cs
FixedString16 symbol = dto.Symbol;
Span<byte> destination = stackalloc byte[FixedString16.Capacity];
symbol.CopyTo(destination);
ReadOnlySpan<byte> bytes = destination[..symbol.Length];
```

`CopyTo` copies the valid bytes, leaves the destination tail unchanged, and rejects a destination that is too short. It does not allocate storage itself.

## Synchronous serialization and headers

`IFixedString` now requires `CopyTo`, `WriteJsonValue`, `WriteJsonProperty` and `WriteHeader`. Existing custom implementations must provide these operations when migrating. `JsonPushulator` uses the latter three to consume the bytes while the fixed-string owner is alive. The built-in implementations do not create an intermediate array or copy the inline buffer to a second buffer for these operations. The header collector consumes the supplied span synchronously, as required by its span-based contract.

The warmed property and header paths have allocation checks for all five sizes. Collection and positional-array output are checked separately; no zero-allocation claim is made for collection writing in this change.

## Preserved evidence and acceptance

The original import mapping and published benchmark bundles remain unchanged. [Source amendments](source-amendments.json) record the base and current SHA-256 for each intentionally changed imported library file, with this migration guide as rationale. The evidence validator still rejects unrecorded changes and does not apply amendments to tests, historical reports or licenses.

The published README tables describe their pinned pre-A1 revision. The dedicated A1 comparison uses identical benchmarks before and after this change: full-capacity ASCII values for all five sizes, contiguous/segmented JSON population, property serialization and Set plus hashing. Two existing interned-parser workloads serve as controls. Results, source and binary fingerprints, commands and full samples are retained in the A1 comparison bundle.

[Before/after comparison and raw bundles](../results/a1-fixed-string/20261204T055220Z/README.md)
