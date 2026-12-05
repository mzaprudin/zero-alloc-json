<p align="center"><strong>English</strong> · <a href="README.ru.md">Русский</a> · <a href="https://github.com/mzaprudin/zero-alloc-json/actions/workflows/ci.yml">CI</a></p>

<h1><img src="assets/readme/hero-en.svg" width="100%" alt="zero-alloc-json — JSON for low-latency systems"></h1>

C# / .NET 10 components for low-latency JSON stream processing. Optimized parsing reduces processing time, while reused objects and buffers reduce garbage-collection pressure. This helps keep latency predictable and the system stable under continuous data load.

**0 B/op in the warmed reuse scenarios.** Metadata, capacity and interned symbols are prepared before measurement; initialization, growth and new strings allocate.

[Benchmarks](#json-and-routing-benchmarks) · [Reuse example](#reuse-in-practice) · [Build and run](#build-and-run-the-example)

## JSON and routing benchmarks

AMD Ryzen 9 5950X · Ubuntu 24.04 · .NET 10.0.14 · BenchmarkDotNet 0.15.8 · Release/x64. Five warmup and fifteen measurement iterations with a 500 ms target, one launch per case.

<!-- LOCAL_RESULTS_START -->
**Reuse + interning: 0 B/op · Reused writer: 0 B/op · Routing: 1.70×.**

### JSON population

One trade update and a list of 592 contracts. Objects, collection capacity and interned symbols are prepared before timing.

| Method | Mean | Error | Allocated | Speedup |
|---|---:|---:|---:|---:|
| `System.Text.Json · new object` | 577.22 ns | 5.51 ns | 120 B | 1.00× |
| `JsonPopulator · reused object` | 538.96 ns | 3.12 ns | 0 B | 1.07× |
| `JsonPopulator · struct (ref)` | 458.84 ns | 5.16 ns | 0 B | 1.26× |
| `System.Text.Json · new contract list` | 1.80 ms | 10.87 µs | 141408 B | 1.00× |
| `JsonPopulator · FastList<class>` | 1.51 ms | 9.47 µs | 0 B | 1.19× |
| `JsonPopulator · FastList<struct>` | 1.45 ms | 13.70 µs | 0 B | 1.24× |

The reused-object and FastList cases use warmed interning. The trade class includes Symbol; the struct omits it. Speedup uses a separate System.Text.Json baseline for one object and for the contract list.

### JSON writing

Fresh output arrays, reusable writers and direct field-by-field writing. Class and struct models match the population workloads above.

| Method | Mean | Error | Allocated | Speedup |
|---|---:|---:|---:|---:|
| `JsonSerializer → new byte[]` | 406.66 ns | 2.70 ns | 192 B | 1.00× |
| `JsonSerializer → reused writer` | 342.32 ns | 2.14 ns | 0 B | 1.00× |
| `JsonPushulator · class` | 306.83 ns | 2.78 ns | 0 B | 1.12× |
| `JsonPushulator · struct` | 262.68 ns | 1.51 ns | 0 B | 1.30× |
| `Utf8JsonWriter · manual` | 303.05 ns | 2.23 ns | 0 B | 1.13× |

Writer speedup is relative to JsonSerializer with a reused writer; the fresh-array row uses itself as baseline. Caller-owned buffers keep all reused-writer variants at 0 B/op.

### Symbol routing from UTF-8

Look up the symbol in each compact message without building an object tree. The workload covers 5,000 symbols; values below are per message.

| Method | Mean | Error | Allocated | Speedup |
|---|---:|---:|---:|---:|
| `Utf8JsonReader` | 82.00 ns | 0.14 ns | 0 B | 1.00× |
| `Span.IndexOf` | 48.24 ns | 0.24 ns | 0 B | 1.70× |
| `Regex` | 111.60 ns | 0.33 ns | 0 B | 0.73× |

Span.IndexOf searches the compact ASCII symbol field. The accepted message shape and multi-segment behavior are described in the architecture notes.

### Same-model parsing

All variants read the same seven-field trade, including Symbol. These rows separate object reuse from string interning.

| Method | Mean | Error | Allocated | Speedup |
|---|---:|---:|---:|---:|
| `System.Text.Json` | 530.64 ns | 4.04 ns | 120 B | 1.00× |
| `System.Text.Json · generated` | 503.30 ns | 6.68 ns | 120 B | 1.05× |
| `JsonPopulator · new object` | 476.48 ns | 3.00 ns | 120 B | 1.11× |
| `JsonPopulator · reused object` | 432.69 ns | 3.17 ns | 40 B | 1.23× |
| `JsonPopulator · reuse + interning` | 431.64 ns | 3.60 ns | 0 B | 1.23× |

Reusing only the object still allocates its Symbol string. Reusing the object and an already interned symbol reaches 0 B/op.

### Same-model writing

The same trade, output buffer and writer lifetime, including the source-generated System.Text.Json baseline.

| Method | Mean | Error | Allocated | Speedup |
|---|---:|---:|---:|---:|
| `System.Text.Json` | 347.13 ns | 1.83 ns | 0 B | 1.00× |
| `System.Text.Json · generated` | 268.85 ns | 2.54 ns | 0 B | 1.29× |
| `JsonPushulator → reused writer` | 310.22 ns | 1.63 ns | 0 B | 1.12× |

The source-generated framework writer is fastest here; all three variants allocate 0 B/op. Population of existing objects and reusable collections is covered separately above.

<!-- LOCAL_RESULTS_END -->

These tables retain results for the pinned pre-A1 revision. Current code includes the [FixedString memory-safety fix and API migration](docs/fixed-string-safety.md); the [A1 comparison](results/a1-fixed-string/20261204T055220Z/README.md) reports both versions separately.

A2 adds [checked full-width enum conversion and bounded naming caches](docs/enum-safety.md). The [separate A2 comparison](results/a2-enum/20261204T063815Z/README.md) retains supported-path timings, allocations and control checks before and after the change.

The historical tables above predate the [A3 default resource guards](docs/json-read-limits.md). The [separate A3 comparison](results/a3-resource-limits/20261204T111733Z/README.md) records their added parsing and routing cost.

A [bounded-input follow-up](results/a3-bounded-input/20261204T123329Z/README.md) measures the same three cases after omitting checks already implied by the supplied length and configured reader limits; all 15 samples, including the unstable Trade run, are retained.

A4 adds [finite interner retention and owner-controlled FastList growth](docs/retention-limits.md), including fixed storage and deep reset of previously used elements.

The [single A4 comparison](results/a4-retention/20261204T185656Z/README.md) retains all samples: Trade +0.21%, complete Gate array -2.91%, new-string insertion including amortized cache construction +19.04%. After saturation A4 returns an uncached string (80 B/op); the old interner retained it and subsequent calls hit.

A5 defines [JSON reading and UTF-8 correctness](docs/json-correctness.md): explicit invalid-value/document errors, scalar-safe FixedString truncation and the opt-in JsonRejectTruncation attribute.

The [single A5 comparison](results/a5-json-correctness/20261205T065309Z/README.md) records Trade +20.97%, full Gate +44.79%, and 0 B/op in all five cases. Quoted-int AFTER and Large BEFORE change speed within measurement; all samples, means and medians are retained.

A [bounded A5 follow-up](results/a5-string-validation/20261205T080209Z/README.md) compares against strict A5 with all validation preserved: Trade -10.74%, Large -10.90%, Gate -7.89%. Quoted-int mean is +73.30% with an in-process speed transition; all samples remain included. All cases retain 0 B/op.

The [full main-to-A5 comparison](results/main-vs-a5/20261205T082629Z/README.md) completed all 63 cases on both versions, including fresh STJ controls. Reused/interned reading takes more time: Trade +32.84%, Large +64.75%, full Gate classes +55.44%; these cases retain 0 B/op. The package includes all means, medians, samples and workload differences.

Allocated memory is managed bytes per operation; routing is normalized per message. Error is the half-width of the 99.9% confidence interval. Speedup is the corresponding standard mean divided by the method mean.

[Raw reports and samples](results/local/20261110T182522Z/bdn/results/) · [Workloads and reproduction](docs/benchmark-methodology.md)

## Reuse in practice

The destination is created once. Here, `intern` is a cached interning delegate and `writer` is a reusable `Utf8JsonWriter`:

```csharp
var trade = new Trade();
JsonPopulator.Populate(firstUpdate, trade, intern);
JsonPopulator.Populate(nextUpdate, trade, intern); // Update the same object.
JsonPushulator.Push(trade, writer);
writer.Flush();
```

[Complete parsing and writing example](samples/ZeroAlloc.Json.Demo/Program.cs) · [Ownership and parser behavior](docs/architecture.md)

### Engineering decisions

- **Reuse destinations.** `JsonPopulator` updates prepared classes, structs and `FastList<T>` slots. Partial updates retain fields absent from the message.
- **Prepare access once.** Member lookup and compiled writers are cached per type. The caller reuses `Utf8JsonWriter` and its output buffer.
- **Reuse known strings.** Optional interning shares recurring symbols; fixed-size strings provide another way to avoid managed string allocation.
- **Route the incoming bytes.** The compact-message router finds the symbol in UTF-8 and resolves it without building an object tree.

## Build and run the example

Requires the .NET 10 SDK:

```sh
dotnet restore ZeroAlloc.Json.sln --locked-mode
dotnet build ZeroAlloc.Json.sln -c Release --no-restore
dotnet test tests/ZeroAlloc.Json.Tests -c Release --no-build
dotnet run -c Release --no-build --project samples/ZeroAlloc.Json.Demo
```

The example checks parsed fields and serialized bytes against System.Text.Json. Tests exercise reusable destinations, escaped and segmented input, numeric strings, GUIDs and writer output. Linux and Windows CI run the tests, example and every benchmark setup.

## Documentation

[Architecture and memory ownership](docs/architecture.md) · [Development](docs/development.md) · [Verification](docs/verification.md) · [Source and measurement provenance](docs/provenance.md)

Published for portfolio review without an open-source license. See [NOTICE](NOTICE).
