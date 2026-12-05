# Benchmark methodology

[English](benchmark-methodology.md) · [Русский](benchmark-methodology.ru.md)

The pinned upstream revision and split assemblies are measured sequentially on the same machine: Release/x64, 5 warmup and 15 measurement iterations targeting 500 ms, one launch. Error is the half-width of the BenchmarkDotNet 99.9% confidence interval. BenchmarkDotNet handles outliers; full samples, intervals, GC and allocations are retained in JSON. Iteration time is a target rather than a hard duration.

The published historical run contains 22 cases: 6 original population, 5 writing, 3 routing, plus 8 equal-model cases. The Gate fixture contains 592 contracts and 1,000,081 bytes. Original DTO and struct differ by Symbol; writing scenarios distinguish new arrays from reused writers. Additional cases compare identical models and buffer lifecycles, including source-generated System.Text.Json.

Routing handles 10,000 messages per invocation with OperationsPerInvoke = 10000; table time and memory are per message. Setup builds 5,000 symbols using seed 42. The fast router assumes a compact ASCII field; that scope is preserved.

Setup validates DTO fields, every Gate contract, class/struct writer output and every route before timing. Metadata, writers, interning and collection capacity are warmed. 0 B/op applies under these conditions and excludes cold compilation or new symbols.

```sh
python3 scripts/run-benchmarks.py --output results/local/MY_RUN
python3 scripts/render-results.py results/local/MY_RUN
```

For before/after comparison, copy the matching upstream control reports into MY_RUN/baseline/. The runner retains commands, environment, source/binary SHA-256, full BDN stdout and JSON/CSV/Markdown. render-results validates inputs and writes summary.json plus both README tables. verify-evidence checks copied files and published evidence.

A timing difference after extraction does not by itself establish an algorithm change: JIT, code layout, scheduling and background processes affect results. Compare intervals and raw samples. Verification establishes correctness and retained zero-allocation scenarios; tail latency was not measured separately.

## A1 fixed-string comparison

The additional FixedStringBenchmarks suite has 20 cases: contiguous and segmented population, property serialization, and Set plus hashing for capacities 8, 16, 32, 64 and 128 bytes. It uses full-capacity ASCII values, pre-created segments and the same public operations on both revisions. Two existing PopulatorReusedInterned workloads provide controls. The 22-case comparison is run sequentially with the 5/15/500 ms/one-launch settings above and CPU affinity fixed to logical CPU 12. Dry execution validates setup and output; it is not the performance result.

Source snapshots include uncommitted changes and the exact harness; binary hashes and full measurement samples are retained. Historical import fingerprints and published bundles are preserved; intentional A1 library changes are recorded in [source amendments](source-amendments.json). See the [API migration](fixed-string-safety.md).

## A2 enum comparison

The seven EnumBenchmarks cases use one dense Int32 enum: numeric, quoted numeric and named property reads from contiguous/two-segment input, plus known-name property writing. Both revisions handle these inputs correctly; setup validates every value and exact writer bytes. Two existing PopulatorReusedInterned workloads provide controls. Unsafe old 64-bit reads, unbounded sparse caches and outputs with different semantics are excluded from before/after timing. There is no fresh System.Text.Json speed comparison.

The [nine-case report and raw bundles](../results/a2-enum/20261204T063815Z/README.md) use the same sequential 5/15/500 ms/one-launch settings and logical CPU 12. Both phases retain the actual launched BenchmarkDotNet worker DLL, library/harness binaries, generated worker sources and fingerprints, in addition to the root Release fingerprints. The report preserves the 32 to 0 B/op segmented numeric change, the writing slowdown, the name-lookup-order caveat and material movement in unchanged controls; this single series does not isolate A2 timing costs. [Enum contract](enum-safety.md).

## Preregistered paired-process calibration

The [safe-A2 A/A study](../results/enum-stability/20261204T073319Z/README.md) uses a uniform synthetic corpus and four balanced pairs on MixedDocument plus the unchanged Trade/Large controls. Each process retains 5/15/500 ms/one-launch settings with DontRemove outliers; inference uses the four paired log ratios of launch means and 95% Student-t intervals, not the 15 within-process iterations. The immutable protocol, sources, actual worker identities, conditions and full samples are retained.

The preregistered ±3% equivalence gate failed for all three metrics. No runtime optimization or A/B was attempted. Order and within-process movement remain visible in the report; coarse host telemetry and the separate warmed-workload EventPipe/JIT diagnostics do not identify their cause. This is a feasibility result for the recorded host/protocol, and supplies no timing-speedup claim.

## A3 resource guards

The historical homepage tables predate the [default A3 input and scratch-buffer limits](json-read-limits.md). A [separate three-case before/after pass](../results/a3-resource-limits/20261204T111733Z/README.md) measures the existing Trade/Large reused parsers and compact-ASCII Span router with all 15 samples retained. The router now scans resources for the first root before extraction, so its added work is included explicitly; symbol-selection and trailing-value semantics remain separate A7 work. Sources, actual workers and full validation/raw measurements are retained without rewriting historical bundles.

The [bounded-input follow-up](../results/a3-bounded-input/20261204T123329Z/README.md) compares that guarded A3 version with accounting deductions from actual supplied length and owned-reader limits. It uses the same three cases and settings, retaining all 15 results; Trade's after mean and median differ materially because its process changes speed during the run. The report presents both, without a general speedup claim.

A4 adds [finite interner retention and owner-controlled FastList growth](retention-limits.md), including fixed storage and deep reset of previously used elements.

The [single A4 comparison](../results/a4-retention/20261204T185656Z/README.md) retains all samples: Trade +0.21%, complete Gate array -2.91%, new-string insertion including amortized cache construction +19.04%. After saturation A4 returns an uncached string (80 B/op); the old interner retained it and subsequent calls hit.

A5 defines [JSON reading and UTF-8 correctness](json-correctness.md): explicit invalid-value/document errors, scalar-safe FixedString truncation and the opt-in JsonRejectTruncation attribute.

The [single A5 comparison](../results/a5-json-correctness/20261205T065309Z/README.md) records Trade +20.97%, full Gate +44.79%, and 0 B/op in all five cases. Quoted-int AFTER and Large BEFORE change speed within measurement; all samples, means and medians are retained.

A [bounded A5 follow-up](../results/a5-string-validation/20261205T080209Z/README.md) compares against strict A5 with all validation preserved: Trade -10.74%, Large -10.90%, Gate -7.89%. Quoted-int mean is +73.30% with an in-process speed transition; all samples remain included. All cases retain 0 B/op.

The [full main-to-A5 comparison](../results/main-vs-a5/20261205T082629Z/README.md) completed all 63 cases on both versions, including fresh STJ controls. Reused/interned reading takes more time: Trade +32.84%, Large +64.75%, full Gate classes +55.44%; these cases retain 0 B/op. The package includes all means, medians, samples and workload differences.
