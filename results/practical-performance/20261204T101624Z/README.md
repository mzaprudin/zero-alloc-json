# Practical performance checks after A2

On the two existing application models, the measured reused-population path is not twice slower than System.Text.Json. Trade is 462.88 ns/document versus 490.59 ns for generated STJ; Large is 1986.26 versus 2342.16 ns for reflection STJ. These are point observations from one focused sequential run, not portable performance bounds.

## Current A2 and System.Text.Json

| Model / operation | Mean, ns/document | Median | Iteration min–max | B/op |
| --- | ---: | ---: | ---: | ---: |
| Large SystemTextJson | 2342.16 | 2324.18 | 2314.56–2458.14 | 208 |
| Large PopulatorReusedInterned | 1986.26 | 1977.18 | 1965.17–2068.02 | 0 |
| Trade SystemTextJson | 860.17 | 993.66 | 502.97–1102.09 | 120 |
| Trade SystemTextJsonGenerated | 490.59 | 487.01 | 484.61–519.04 | 120 |
| Trade PopulatorReusedInterned | 462.88 | 460.07 | 457.50–485.78 | 0 |

Trade is the identical seven-property model and 156-byte trade.json. STJ creates a new object and symbol string; PopulatorReusedInterned reuses the target and warmed interner. Large reads the 1312-byte gate.contract.json with 49 JSON properties into the same nine-member GateContract model; STJ uses AllowReadingFromString and creates a new object/strings. Existing setup compares three fields. After timing, an existing external helper compared serialized outputs across all nine mapped members: MATCH. This does not claim materialization of all 49 input properties. Probe code and output are retained.

Reflection Trade was nonstationary (early-five mean1000.40, late-five560.72 ns); its full 860.17 ns mean is retained. The stable generated/reference comparisons are more useful than presenting that noisy reflection ratio as an algorithmic gain.

## Same uniform corpus before and after A2

| Case | A1 mean / median | A2 mean / median | Mean change | B/op A1 / A2 |
| --- | ---: | ---: | ---: | ---: |
| Uniform13 | 179.26 / 181.08 | 229.15 / 217.50 | +27.83% | 0 / 0 |
| Uniform64 | 529.33 / 521.57 | 811.09 / 538.96 | +53.23% | 0 / 0 |
| MixedDocument | 903.18 / 892.07 | 912.41 / 901.66 | +1.02% | 0 / 0 |

The corpus is identical c5d6177a… source, 4992 precreated documents per invocation, normalized per document. All 13/64 Int32 enum names are equally weighted across exact names, ASCII-ignore-case names and D2 quoted integers, each contiguous/segmented. MixedDocument contains both enum properties and four ordinary fields. Both versions validate the entire prepared corpus in Setup. No unsafe old long/ulong reading, huge sparse cache or differing-output comparison is used.

The observed isolated-case mean regressions are substantial and are not hidden. Their sample order matters:

- Uniform13 A2 starts with seven samples around282–286 ns and ends mostly169–176 ns (one210 ns); early-five283.51 versus late-five178.77 ns. A1 is181.94 versus175.43 ns. This is a changing regime, not one removable outlier.
- Uniform64 A2 begins2671.76 and2327.44 ns, then mostly534–566 ns (one657 ns). Those two samples exceed twice its own538.96 ns median and account for41.09% of the fifteen-sample sum. Their excess above that median contributes261.42 ns to the full811.09 ns mean, compared with the observed A1→A2 mean difference281.76 ns. This arithmetic explains where the mean difference sits; it does not prove a cause or justify deleting the samples. A1/A2 medians are521.57/538.96 ns.
- MixedDocument changes from903.18 to912.41 ns mean,892.07 to901.66 ns median. The representative mixed full document does not show the isolated cases' large mean jump in this run.

All 15 ordered overhead-adjusted WorkloadResult samples, medians, early/late means and the descriptive >2×own-median peak rule are in summary.json. No samples were excluded. Warmup/JIT, scheduling, code layout and host conditions have not been separated as causes. No universal slowdown bound follows; no twofold regression is observed in the full mixed document. There is still no direct STJ comparator for this enum corpus.

## Execution and evidence

Date: 2026-12-04; Ryzen 9 5950X, Ubuntu 24.04.3/Linux x64, SDK 10.0.115/runtime 10.0.15, BDN 0.15.8. Each case: 5 warmups, 15 actual iterations targeting 500 ms, one launch, CPU 12, DontRemove. The order was current A2 five STJ/application cases, A1 preparation, A1 three corpus cases, then A2 three corpus cases. No simultaneous builds/tests/benchmarks. A1 locked restore/build/72 tests/sample/three new Dry cases passed; A2 reused the already validated frozen build (89 tests/57 Dry). No runtime source, historical evidence or registered protocol was changed.

[Summary and all ordered samples](summary.json) · [A1 sources, preparation and raw results](a1.tar.gz) · [A2 sources, current STJ/corpus results and Large probe](a2.tar.gz) · [Checksums](artifacts.sha256.json)

Archives retain exact source snapshots, fixture hashes, commands/environment, ordinary Release fingerprints, the actual launched worker/reference DLLs and generated projects, raw BDN exports/logs and executed runner. Source snapshots have an added .txt suffix to avoid project discovery conflicts. Temporary paths must be adjusted for a new reconstruction. This small focused run supplements the historical comparisons; it does not replace them or claim formal probabilities.
