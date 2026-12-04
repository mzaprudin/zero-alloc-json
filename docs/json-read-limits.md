# Resource budgets after A3

`JsonReadLimits` defines immutable budgets shared by JSON population, string decoding, symbol normalization and message routers. Existing overloads remain available and use `JsonReadLimits.Default`. Population also has six explicit four-argument overloads, with `limits` last:

```cs
var limits = new JsonReadLimits(maxMessageBytes: 64 * 1024, maxTokenBytes: 1024,
    maxDepth: 8, maxCollectionElements: 128, maxSymbolPartChars: 64);
JsonPopulator.Populate(json, target, interner: null, limits: limits);
```

Passing `null` for limits selects the defaults. Invalid configuration raises `ArgumentOutOfRangeException`; input exceeding a budget raises `JsonException`. Limits do not introduce a reset or transactional update: a failed population can leave earlier valid changes in the destination, which must not be published as a successful result.

## Defaults and fixture headroom

The retained JSON fixtures have these measured lexical limits. String and property-name token sizes exclude the surrounding quotes and include raw JSON escape bytes. Depth counts containers, with a root object or array at depth one.

| Fixture | Message bytes | Largest raw token | Container depth | Largest array |
| --- | ---: | ---: | ---: | ---: |
| `trade.json` | 156 | 20 | 1 | 0 |
| `gate.contract.json` | 1312 | 23 | 1 | 0 |
| `gate.futures.contracts.json` | 5168 | 23 | 2 | 3 |
| `gate.futures.contracts.all.json` | 1000081 | 23 | 2 | 592 |

| Budget | Default | Scope |
| --- | ---: | --- |
| `MaxMessageBytes` | 4194304 (4 MiB) | Supplied UTF-8 message, including whitespace |
| `MaxTokenBytes` | 4096 | Each raw token, including property names |
| `MaxDepth` | 32 | Relative container nesting, including unknown members |
| `MaxCollectionElements` | 4096 | Direct syntactic elements of each JSON array |
| `MaxSymbolPartChars` | 256 | UTF-16 characters in each Base/Quote normalization part |

The message budget is about 4.2 times the largest fixture, the token budget about 178 times its largest token, the depth budget 16 times the maximum depth, and the array budget about 6.9 times the largest array. Depth 32 is an intentional resource budget replacing the previous reader default of 64. Custom depth is supported from 1 through 1024; other budgets must be positive.

## One scope per value

Span and sequence overloads check the complete supplied length before creating a reader or copying input. They use reader options with the configured depth limit. Resource accounting also checks every consumed token, array element and container, including content skipped because it is unknown or has no writable model metadata. If a handler returns early, a resource-only drain checks the rest of the first root value. Array elements are counted before item construction or collection growth, including nested-container elements and positional extras.

An external reader must be positioned before a value (`None`) or at its first token. Property names, closing containers and comment tokens are rejected as starting positions. For an already-read value, the byte origin is its `TokenStartIndex`, including the opening quote of a root string. For `None`, the origin is the reader's initial `BytesConsumed`; leading whitespace consumed during this call therefore counts. Previous stream content does not count. Depth is relative to that value, so a value inside an outer array can use a depth-one budget for its own root object.

The external reader consumes one complete value and remains at its last token, leaving the following value and its separators unread. A complete first value in a non-final input block is supported. If the reader returns `false` before that value is complete, the call raises `JsonException`: budgets cannot be restarted by repeatedly passing incomplete pieces to a new context. Comment tokens are rejected even if a caller-created reader permits them. General incremental buffering remains the caller's responsibility.

Recognized `List`/`FastList` targets accept array roots and do not expose collection infrastructure such as `List.Capacity` as writable JSON metadata. Destination counts and positional indices are also guarded before append, construction or setter execution. This bounds handlers that still leave parts of a nested value unconsumed; correcting their type/conversion semantics remains A5 work.

The core parser uses a single explicit `ref JsonReadContext` through nested handlers; it does not scan valid input twice or use ambient thread state. Routers perform one additional resource scan of the first root value before their existing selection algorithm, including before sequence copies. Their boolean API returns failure for invalid or over-budget input. This scan does not fix field selection, escape handling, or validation of a second/trailing value. Those semantics remain A5/A7 work.

## Bounds already established by owned input

Span and sequence entrypoints know the actual supplied byte length and construct their own reader with the selected `MaxDepth`. Private accounting derives only the guarantees implied by those facts and the actual limits for this call:

- The prechecked whole-input length already bounds consumed message bytes; the owned reader already enforces container depth.
- If that length is at most `MaxTokenBytes`, every raw token fits, so repeated token-length accounting is unnecessary.
- If that length is at most `MaxCollectionElements`, every array's syntactic direct element count fits: each element requires at least one input byte. Per-array frame initialization and rental are then unnecessary.

These implications include equality at the boundary. They do not depend on a model type, property name, fixture, layout, or a fixed size threshold. External readers receive none of these facts and keep full relative-byte, token, depth and array accounting. Destination-count guards, checked collection growth, collection-root restrictions, standalone decoder limits, checks before temporary-buffer rental, complete-value checks and root draining remain in force.

For resource-only router validation, when both token and array budgets follow from the known length, the owned BCL reader can `Read` and `Skip` the first root directly, using its configured depth cap without creating an accounting context. An empty or incomplete first value still fails; a second/trailing value is still outside this scan. Otherwise validation uses the context with the remaining necessary accounting. This is an internal deduction, not a public trusted-input option.

## Temporary storage and ownership

The common stack budget is 256 bytes: at most 256 bytes, 128 UTF-16 characters, or 64 integer depth frames. Larger permitted temporary buffers rent from `ArrayPool`, with checked lengths before renting and return in the owning method's `finally`. When array accounting is needed, default depth stays on the stack and custom depth above 64 uses a scoped integer-array rental, bounded by the maximum depth of 1024. Token lengths remain `long` until budget and representability checks pass; negative or greater-than-`Int32.MaxValue` sizes fail without allocating a corresponding buffer. Parser-driven FastList doubling is checked before invoking its existing growth path.

Byte/character rentals are not securely erased; protected secret clearing belongs to A10. Cold metadata preparation and pool rental may allocate. These budgets constrain one parse, not interner retention or the lifetime capacity of a caller-owned collection. Interner retention, managed FastList capacity and deep reset remain A4 work. Primitive conversion and UTF-8 semantics remain A5 work; the [A2 enum contract](enum-safety.md) is preserved.

[JsonReadLimitsTests](../tests/ZeroAlloc.Json.Tests/JsonReadLimitsTests.cs) exercise exact boundaries, UTF-8/escape raw sizes, all two-segment splits of representative skipped values, array checks before growth, empty model metadata, pooled-depth accounting, external-reader origins, incomplete values, and legacy method-group signatures. [JsonReadKnownInputTests](../tests/ZeroAlloc.Json.Tests/JsonReadKnownInputTests.cs) compare owned span/sequence entrypoints against external-reader full accounting around custom limit boundaries, including UTF-8, escapes, unknown content, depth, incomplete values and whole-buffer message semantics. [ResourceHelperLimitsTests](../tests/ZeroAlloc.Json.Tests/ResourceHelperLimitsTests.cs) cover standalone decoding, normalization and routing helpers. [Source amendments](source-amendments.json) retain the original import hashes and pin the current intentionally changed imported files; historical evidence remains unchanged.

The amendment validator has one additional exact-path exception for the imported `benchmarks/ZeroAlloc.Json.Benchmarks/Original/RouterBenchmarks.cs`: A3 replaces its input-sized stack allocation. Other benchmark files, tests, fixtures and historical evidence cannot use that exception. The original hashes and measured archives are preserved; the current bytes require a matching successor hash and this local rationale.
