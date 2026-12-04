# Preregistered paired-process enum A/A study

**NO-GO.** None of the three preregistered equivalence intervals is wholly inside [0.97,1.03]. No candidate, runtime optimization or A/B was attempted. All 24 measured cases retained 0 B/op.

The baseline is the current safe A2 working tree plus the new synthetic corpus. A and B label the same implementation. This is a feasibility study of this host and protocol, with no runtime optimization or comparison against unsafe pre-A2 code. Historical A1/A2 evidence remains unchanged.

The canonical [protocol](protocol.json) and [protocol SHA-256](protocol.sha256) were published before the first worker Execute. The sequence was BA, AB, AB, BA; three metrics per arm, 24 independent worker processes, four process pairs per metric. Each worker used 5 warmups and 15 actual iterations targeting 500 ms, one launch, logical CPU 12 and DontRemove outliers. All 15 overhead-adjusted BDN WorkloadResult samples enter its launch mean. The inference observations are the four log ratios of paired launch means; 95% Student-t intervals use df=3. The point estimate is the geometric mean of paired ratios, not a ratio of pooled arithmetic means. Normal log ratios and independent pairs are modeling assumptions; four pairs cannot rule out systematic bias.

| Metric | Paired geometric B/A | 95% CI | Within [0.97,1.03] |
| --- | ---: | ---: | --- |
| MixedDocument | 1.0127 | [0.9315, 1.1010] | No |
| Trade | 0.9957 | [0.9197, 1.0780] | No |
| Large | 0.9763 | [0.7504, 1.2702] | No |

The preregistered gate requires **all three intervals wholly inside [0.97, 1.03]**, with no invalid processes, fingerprints, samples or confirmed cgroup throttling. Failure permits no A/B or runtime optimization and no extra pairs until favorable. The conditional ten-pair A/B order, seven metrics and 5% primary / 3% critical-guardrail thresholds are retained in the protocol, but were not executed here.

## Pair and iteration diagnostics

| Pair | Order | Mixed B/A | Trade B/A | Large B/A |
| ---: | --- | ---: | ---: | ---: |
| 1 | BA | 0.9717 | 0.9303 | 1.2183 |
| 2 | AB | 1.0937 | 1.0489 | 0.9254 |
| 3 | AB | 0.9930 | 1.0073 | 0.8207 |
| 4 | BA | 0.9966 | 1.0001 | 0.9819 |

| Metric | AB descriptive geometric ratio | BA descriptive geometric ratio |
| --- | ---: | ---: |
| MixedDocument | 1.0422 | 0.9841 |
| Trade | 1.0279 | 0.9646 |
| Large | 0.8715 | 1.0937 |

| Metric | Eight launch means, ns/document | Late5 / early5 range | B/op |
| --- | ---: | ---: | ---: |
| MixedDocument | 870.52–969.02 | 1.0123–1.1211 | 0 |
| Trade | 427.74–459.77 | 1.0050–1.0197 | 0 |
| Large | 1891.41–2366.59 | 0.7301–1.0345 | 0 |

Warmup, actual and result order is retained for every worker. Early/late ratios compare the arithmetic means of the first/last five overhead-adjusted result samples and diagnose within-process movement; they are not extra independent replicates or exclusion rules. Differences by time/order remain limitations to timing attribution. Noise was retained in full.

## Inputs, provenance and conditions

The corpus has 4,992 documents per invocation, normalized per document. MixedDocument contains both a 13-value and a 64-value enum plus int/decimal/bool/long fields. Six equal synthetic variants combine exact name, ASCII-ignore-case name or quoted D2 integer with contiguous or genuinely segmented enum tokens. Leading zeros (00..09) guarantee two content bytes for low quoted values. Every enum constant is equally represented; this is not production weighting. Setup independently validates every field after reset, actual token segmentation, coverage and checksums outside timing. Uniform13/Uniform64 are separate local cases for profiling and conditional A/B guardrails.

Corpus content/order/layout/expectation SHA-256: e678aa8b43dfcecbde477edfefd24640f92ee807452eb35fd0e1c27dae04d178. Coverage SHA-256: c7a04a5ed6fc2f3c059b21f6c360f29d27097999f9c37165337419bb2f81c5ef. Harness SHA-256: c5d6177add46c0063c74c9df296292b86af35c323c949980e6315e34066a44ad.

Frozen source and root Release fingerprints were checked before every arm. BenchmarkDotNet rebuilds references under a different ArtifactsPath, so root and worker DLL hashes need not agree. At the first Execute, before actual samples, the BDN-specific library/harness identity was frozen; every subsequent A/A worker had to match. Every actual generated worker DLL, source and SHA-256 is retained separately. Profiling has its own build context. Failed processes or identity changes invalidate the experiment rather than permitting replacement.

Ryzen 9 5950X, Linux x64 / Ubuntu 24.04.3, SDK 10.0.115, runtime 10.0.15, BDN 0.15.8. Governor was already performance; no host-global setting was changed. The worker is pinned to CPU 12; SMT sibling 28 and other host work are not isolated. Orchestration/monitoring is pinned to CPU 0. Read-only pre/post and one-second samples preserve loadavg, CPU12/28 counters/frequency, exposed temperatures, CPU pressure and available cgroup throttling counters. Missing sensors/counters are recorded as null. No lack-of-hardware-throttling claim follows from absent cgroup increments.

Full validation before timing passed locked restore, Release build (0 warnings/errors), 89 tests, the 155-byte sample, all 57 Dry cases and documentation/Python checks. Five new pair-statistics tests bring Python checks to 37. Raw validation logs are retained. The independent read-only preflight approved the frozen corpus, protocol, statistics and capture logic before timing. Hosted Linux/Windows CI was not run.

The retained telemetry also supports narrower descriptive windows between receipt of the first and last actual-iteration lines (14 intervals, first iteration excluded). This approximate stdout-time alignment excludes build/idle. Across the eight windows per metric:

| Metric | Qualified 1 Hz samples per launch | CPU12 frequency, GHz | Tctl, °C | Sibling28 utilization over available sample span |
| --- | ---: | ---: | ---: | ---: |
| MixedDocument | 3 | 4.192–4.307 | 82.375–87.250 | 0–1.90% |
| Trade | 1–7 | 4.038–4.317 | 80.375–87.250 | 0.48–1.29% |
| Large | 2–7 | 4.018–4.226 | 80.625–86.000 | 0–2.08% |

Per-phase rows are in baseline/actual-window-conditions.json inside the A/A archive. Utilization is a /proc/stat delta between the first and last qualifying sample; the one Trade window with only one sample has no utilization estimate. Context-switch counters were not collected and are explicitly unavailable; procs_running is not a substitute. Sparse frequency/temperature/utilization samples do not isolate the cause of the timing variation.

## Separate baseline profiling

Three EventPipe traces succeeded (Uniform13, Uniform64, MixedDocument), each attaching after the first actual iteration; requested duration was five seconds or until worker exit. Setup, corpus creation, JsonDocument oracle and warmups precede attachment. Trace tails can include GC/cleanup, IPC and runtime activity; top-N all-thread percentages are not pure workload CPU shares. Separate inclusive/exclusive top-25 reports and the 946 KB BDN assembly listing are retained.

MixedDocument has EnumCodec<State64>.Read/Parse and Utf8JsonReader.CompareToSequence among prominent sampled frames; the 13-value reader and ASCII fallback also appear. Assembly snapshots retain the name-search paths and indirect calls. These observations identify code executing on this synthetic workload; they neither measure a candidate's effect nor establish that a specific delegate or loop causes the A/A drift. The profile did not capture a demonstrated Large-input JIT tier transition during the A/A series.

Read-only arm telemetry (including BDN build/idle phases) observed CPU12 frequency 0.55–4.450 GHz, Tctl 79.5–88.75°C and one-minute load 1.77–2.77. Available cgroup counters showed no throttling increments. These coarse observations do not isolate thermal control, scheduling, code layout or JIT as the cause. No host setting was changed. A dedicated/quieter host or a separately preregistered stabilization experiment would be needed before attributing a 5% timing difference; no untested JIT flag is presented as a proven fix.

## Evidence and reproduction

[Machine-readable results](summary.json) · [A/A sources, validation and raw workers](aa.tar.gz) · [Separate profiling bundle](profile.tar.gz) · [Checksums](artifacts.sha256.json)

Extract both archives into one external directory; EXTRACTED_DIR below is its absolute path. To regenerate the summary using the exact retained runner and protocol:

```sh
python3 EXTRACTED_DIR/tooling/enum-study.py analyze --work EXTRACTED_DIR --protocol EXTRACTED_DIR/protocol.json
```

The analyze action verifies the immutable protocol/runner, exact saved source snapshot, recorded CLI/settings, exit codes, actual worker DLLs, frozen library/harness identities and all 5/15 sample counts. It needs no build or .NET process. Source/project snapshots are stored with an additional .txt suffix to avoid BDN project-discovery collisions. Commands and full environment are retained; replace old temporary paths when reconstructing a fresh snapshot. The aa action runs the registered four pairs against a separately prepared A/ snapshot only after complete validation, and refuses changed fingerprints. Never overwrite this registered run to retry noise.
