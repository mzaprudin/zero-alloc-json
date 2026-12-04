# A2 enum before and after

This comparison measures seven enum operations supported correctly by both revisions and two existing parser controls. It does not measure historical unsafe 64-bit enum reads or old sparse caches. Results apply to a warmed dense Int32 enum with 13 constants (0 through 12), reused models and reused writer buffers. All timed outputs are validated in setup.

Times are ns/op. Error is the BenchmarkDotNet 99.9% confidence-interval half-width. Delta is `(after / before - 1) * 100`; positive values are slower. Each case uses 5 warmups and 15 measurement iterations targeting 500 ms, one launch. BenchmarkDotNet may remove outliers from the final statistics; the complete raw samples and retained counts are in JSON. Both phases ran sequentially on logical CPU 12 with .NET SDK 10.0.115 / runtime 10.0.15, Ryzen 9 5950X, Ubuntu 24.04.3, Linux x64. CPU affinity does not establish physical-core isolation.

| Type | Operation | Before, ns/op | After, ns/op | Delta | B/op before / after |
| --- | --- | ---: | ---: | ---: | ---: |
| EnumBenchmarks | PopulateNameContiguous | 91.41 ± 0.71 | 59.70 ± 0.35 | -34.69% | 0 / 0 |
| EnumBenchmarks | PopulateNameSegmented | 180.68 ± 0.90 | 120.66 ± 0.82 | -33.22% | 0 / 0 |
| EnumBenchmarks | PopulateNumericContiguous | 66.32 ± 0.33 | 65.23 ± 0.64 | -1.64% | 0 / 0 |
| EnumBenchmarks | PopulateNumericSegmented | 192.96 ± 2.54 | 127.83 ± 1.03 | -33.75% | 32 / 0 |
| EnumBenchmarks | PopulateQuotedNumericContiguous | 113.43 ± 0.69 | 89.39 ± 0.74 | -21.20% | 0 / 0 |
| EnumBenchmarks | PopulateQuotedNumericSegmented | 217.23 ± 1.52 | 207.64 ± 0.66 | -4.41% | 0 / 0 |
| EnumBenchmarks | WriteKnownName | 49.77 ± 0.51 | 51.70 ± 0.42 | +3.87% | 0 / 0 |
| JsonParsingBenchmarks | PopulatorReusedInterned | 485.84 ± 4.14 | 419.82 ± 3.38 | -13.59% | 0 / 0 |
| LargeJsonParsingBenchmarks | PopulatorReusedInterned | 1888.48 ± 15.19 | 1999.61 ± 11.63 | +5.88% | 0 / 0 |

Enum mean-time changes range from -34.69% to +3.87%. The unchanged parser controls change by -13.59%, +5.88%. Name timings depend on lookup position: Active=12 is last in the old numeric-order name list and first in the new ordinal field-name list. A reduction in these rows is specific to that position and is not a general enum speedup. Known-name writing replaces the old dense array lookup with a typed dictionary whose size depends on declared constants. Numeric parsing now consumes the whole token and checks the actual underlying range. These mechanisms explain the changed paths; this single before/after series does not isolate the cost of each change. Segmented numeric reading allocates 32 B/op before and 0 B/op after. Other measured cases have 0 B/op. These are warmed, prepared short-token paths; cold initialization or long-token pool rental can allocate. The sizable, opposite-direction changes in unchanged parser controls mean this series cannot isolate A2 timing costs or establish a stable speedup; the allocation change is directly observed for the matched segmented numeric path.

The numeric input is {"Value":12}, the quoted numeric input is {"Value":"12"}, and the name input/output is {"Value":"Active"}. The two-segment inputs split inside their tokens: after the first digit for both numeric forms and after Act for the name. The harness and all fixtures/control sources have matching SHA-256 in both phases. Setup resets the destination before checking each reader, and checks both exact writer bytes and parsed output.

Before uses d1b7e8c7816673d161779764de215075c720baf7 plus the shared new harness, archived before live runtime edits. After uses an isolated snapshot of the uncommitted A2 working tree on that same base. The exact source files, snapshots, dirty status/diff, binary fingerprints, generated worker sources, executed worker binaries, commands, environment and complete BDN logs/JSON/CSV/Markdown/HTML are retained. Historical import/A1 evidence remains unchanged.

The before/after parser controls use the existing Trade and LargeJson workloads; no new System.Text.Json speed comparison was run. Fixed 64-bit conversions, full signed/unsigned boundaries, undefined output values, sparse/empty enums, aliases and collections are evaluated through correctness tests. The defective before paths do not provide a valid speed baseline. These measurements do not establish p99, cold metadata/cache cost, arbitrary long-token allocation behavior, Windows behavior or hosted CI completion. One measured launch per case in each series also leaves code-layout and host drift as limitations.

## Reverse-order control recheck

The main controls moved materially in opposite directions, so a focused second series reran only those two unchanged workloads on the same frozen source snapshots, **after first, then before**, with the same 5/15/500 ms/one-launch settings and CPU affinity. The main nine-case table above is unchanged.

| Type | Operation | Before, ns/op | After, ns/op | Delta | B/op before / after |
| --- | --- | ---: | ---: | ---: | ---: |
| JsonParsingBenchmarks | PopulatorReusedInterned | 435.43 ± 4.57 | 447.26 ± 3.26 | +2.72% | 0 / 0 |
| LargeJsonParsingBenchmarks | PopulatorReusedInterned | 2319.14 ± 431.03 | 1885.16 ± 9.11 | -18.71% | 0 / 0 |

The signs reverse relative to the main series; the large-input before interval is particularly wide. Its retained iteration times move from roughly 2.6–3.0 µs/op early to 1.9–2.0 µs/op later. Source/fixture hashes and setup correctness match, so the recheck reveals timing instability rather than a demonstrated harness mismatch. Neither series isolates stable A2 timing effects. All repeated control cases report 0 B/op. Full recheck commands, samples, logs and separate actual worker copies/fingerprints are under control-recheck/ in each archive. The main enum cases were not repeated.

## Evidence and reproduction

[Machine-readable comparison](summary.json) · [Before raw bundle](before.tar.gz) · [After raw bundle](after.tar.gz) · [Checksums](artifacts.sha256.json) · [Enum contract](../../../docs/enum-safety.md)

Extract both archives into one temporary directory. They create before/ and after/ directories. To regenerate summary.json and the table:

```sh
python3 after/compare.py EXTRACTED_DIR OUTPUT_DIR
```

The comparison script checks the main nine cases and separate two-control recheck, 5 raw workload warmups and 15 actual raw samples per case, the matching actual launch counts, worker DLL checksums, exact source snapshot hashes and identical harness/fixtures/controls. Recheck source hashes must match the main frozen snapshots. Source files are stored with an added .txt suffix to avoid BenchmarkDotNet project-discovery collisions. Reconstruct each source snapshot in an isolated directory and remove that storage suffix before rebuilding. Recorded command paths belong to the original temporary directories and must be replaced for a new run.

The measurement command in each commands.json is:

```sh
taskset -c 12 dotnet run -c Release --no-build --project benchmarks/ZeroAlloc.Json.Benchmarks -- --filter '*EnumBenchmarks*' '*JsonParsingBenchmarks.PopulatorReusedInterned*' --warmupCount 5 --iterationCount 15 --iterationTime 500 --launchCount 1 --affinity 4096 --exporters json --keepFiles true --artifacts OUTPUT_DIR/bdn
```

Locked restore reused the installed SDK and cached packages; NuGetAudit=false and --ignore-failed-sources apply only to the recorded restore command. The first before collection helper assumed a different generated worker filename; it was corrected immediately after the successful nine-case measurement, and actual launched binaries were retained before any rebuild or cleanup. No measurement was repeated for that collection correction.
