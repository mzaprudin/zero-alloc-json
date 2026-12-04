# Bounded enum code follow-up

This single before/after pass evaluates two small changes to the safe A2 implementation: cached-name property writing uses one Utf8JsonWriter.WriteString operation, and reader copy/decode/stack/pool handling moves to a private NoInlining helper. Numeric conversions, validation, name policy, standalone/collection WriteValue behavior and the benchmark inputs remain unchanged. Two escaping theory rows cover the changed property-writing path.

| Case | Before mean / median, ns | After mean / median, ns | Mean change | B/op before / after |
| --- | ---: | ---: | ---: | ---: |
| PopulateNameContiguous | 79.27 / 84.56 | 59.44 / 59.18 | -25.02% | 0 / 0 |
| PopulateNumericContiguous | 65.20 / 65.01 | 63.51 / 62.98 | -2.59% | 0 / 0 |
| PopulateNumericSegmented | 129.87 / 127.08 | 130.52 / 130.00 | +0.50% | 0 / 0 |
| WriteKnownName | 52.52 / 52.31 | 54.58 / 54.36 | +3.93% | 0 / 0 |
| MixedDocument | 891.40 / 879.60 | 1410.51 / 896.76 | +58.24% | 0 / 0 |
| Uniform64 | 761.91 / 535.71 | 716.92 / 494.08 | -5.90% | 0 / 0 |

All 15 overhead-adjusted result samples enter each mean and median; none were removed. All 12 measured cases reported 0 B/op. These are point observations from one sequential pass, not portable speed bounds or causal estimates for each individual edit.

The result is mixed. Known-name writing became slower in this pass (+3.93% mean), while numeric contiguous reading changed -2.59% and segmented reading +0.50%. The name-reading point estimate improved, but that baseline also changes within its sample sequence. Uniform64 means improve while both series contain large early values. MixedDocument mean grows +58.24%, whereas its median grows +1.95%; after samples span 833.87–2313.53ns. The full sequence and early/late means are retained, so this substantial mean regression is visible rather than replaced by a filtered result. No extra measurements, candidate search or STJ comparisons were added to obtain a preferred outcome.

The common Uniform64/Mixed corpus uses 4992 precreated documents per invocation, normalized per document, with equal legal Int32 names/ASCII case-insensitive names/D2 quoted integers and contiguous/segmented layouts. MixedDocument includes two enum fields plus four ordinary fields. Source SHA256 remains c5d6177add46c0063c74c9df296292b86af35c323c949980e6315e34066a44ad. The unchanged smaller harness is 0ec179387d6a3a97cc448acacadca87073b8b65c3a6b70ff6c7f11e79589aff7. Setup validates the outputs before timing.

Before sources exactly matched the live preimage before edits and were already preserved in an external safe-A2 snapshot. After uses an external copy of the exact reviewed candidate and validated build. All runtime source differences are limited to EnumCodec.cs and JsonPushulator.cs; benchmark/fixture bytes match. The actual generated worker/reference DLLs and generated projects are retained and point to the corresponding source variant. The new helper's presence is checked in the actual after library and absence in before.

Candidate validation ran outside timing: locked restore, Release build with 0 warnings/errors, all 91 tests, the 155-byte sample, all 57 Dry cases, documentation/evidence and 37 Python tests passed. Full logs and exact commands are retained. The separate read-only code review passed before validation; the raw-evidence review follows publication. Hosted CI was not run. No commit/push or branch switch occurred.

Environment: Ryzen 9 5950X, Ubuntu 24.04.3/Linux x64, SDK 10.0.115/runtime 10.0.15, BDN 0.15.8. Each case used 5 warmups, 15 actual iterations targeting 500 ms, one launch, CPU 12, DontRemove. Before completed, then candidate checks, then after snapshot and the after pass. No builds/tests ran concurrently with timing. Conditions and environment are retained; the host is not physically isolated. No cause such as JIT or scheduling is inferred from sample shape alone.

[Summary and all ordered 15 samples](summary.json) · [Before raw bundle](before.tar.gz) · [After raw bundle and validation](after.tar.gz) · [Checksums](artifacts.sha256.json)

Archives contain exact source snapshots (additional .txt suffix prevents project discovery collisions), source/Release/generated-worker fingerprints, actual worker binaries, complete BDN exports/logs, commands, environment and the executed orchestration. Temporary paths must be adjusted to reconstruct a new run. Historical A1/A2, the registered calibration and the practical STJ comparisons remain byte-identical.
