# All current benchmarks: main versus A5

One sequential series measures all 63 current cases on verified origin/main 9b26b181494a96457ed9e137edcdf7bf91a7e3eb and on the validated working tree after A5's bounded follow-up. Main's runtime is unchanged. Five benchmark source files are imported into its snapshot to expose 36 additional cases alongside 27 native cases. Restore/build succeed with 0 warnings/errors. The exact 63-case inventories match. Native Program.cs returns 1 for listing because no measurement summaries are created; all 63 case names are printed and retained, without altering Program.cs.

| Case | Main mean / median, ns/op | A5 mean / median, ns/op | Mean change | B/op main / A5 |
| --- | ---: | ---: | ---: | ---: |
| A4RetentionBenchmarks.Hit | 7.54 / 7.50 | 11.82 / 11.75 | +56.76% | 0 / 0 |
| A4RetentionBenchmarks.NewStringsBatch128 | 60.65 / 60.37 | 73.98 / 73.62 | +21.98% | 161 / 161 |
| A4RetentionBenchmarks.PreallocatedFastList | 1.07 / 1.06 | 1.16 / 1.16 | +8.96% | 0 / 0 |
| A4RetentionBenchmarks.SaturatedRepeatedValues | 10.19 / 10.11 | 32.59 / 32.28 | +219.94% | 0 / 80 |
| A5CorrectnessBenchmarks.FixedStringSetAscii | 22.88 / 22.76 | 37.95 / 37.76 | +65.88% | 0 / 0 |
| A5CorrectnessBenchmarks.QuotedIntSegmented | 120.53 / 119.01 | 197.69 / 197.53 | +64.02% | 0 / 0 |
| EnumBenchmarks.PopulateNameContiguous | 85.99 / 85.55 | 102.43 / 102.02 | +19.12% | 0 / 0 |
| EnumBenchmarks.PopulateNameSegmented | 237.89 / 273.10 | 206.16 / 204.85 | -13.34% | 0 / 0 |
| EnumBenchmarks.PopulateNumericContiguous | 63.84 / 63.45 | 102.55 / 102.00 | +60.64% | 0 / 0 |
| EnumBenchmarks.PopulateNumericSegmented | 128.46 / 127.65 | 178.08 / 177.16 | +38.63% | 32 / 0 |
| EnumBenchmarks.PopulateQuotedNumericContiguous | 106.30 / 105.37 | 130.66 / 130.04 | +22.92% | 0 / 0 |
| EnumBenchmarks.PopulateQuotedNumericSegmented | 222.43 / 220.42 | 314.70 / 313.41 | +41.48% | 0 / 0 |
| EnumBenchmarks.WriteKnownName | 48.95 / 48.60 | 52.36 / 52.08 | +6.96% | 0 / 0 |
| EnumCorpusBenchmarks.MixedDocument | 892.10 / 882.69 | 1020.00 / 1006.44 | +14.34% | 0 / 0 |
| EnumCorpusBenchmarks.Uniform13 | 179.16 / 178.47 | 431.36 / 234.93 | +140.76% | 0 / 0 |
| EnumCorpusBenchmarks.Uniform64 | 561.69 / 558.14 | 624.22 / 611.30 | +11.13% | 0 / 0 |
| FixedStringBenchmarks<FixedString128>.PopulateContiguous | 80.41 / 80.07 | 196.83 / 195.91 | +144.78% | 0 / 0 |
| FixedStringBenchmarks<FixedString128>.PopulateSegmented | 146.01 / 145.42 | 561.43 / 333.39 | +284.51% | 0 / 0 |
| FixedStringBenchmarks<FixedString128>.Serialize | 52.94 / 52.72 | 56.08 / 55.84 | +5.91% | 0 / 0 |
| FixedStringBenchmarks<FixedString128>.SetAndHash | 110.08 / 109.42 | 184.38 / 183.13 | +67.50% | 0 / 0 |
| FixedStringBenchmarks<FixedString16>.PopulateContiguous | 71.69 / 71.32 | 114.95 / 114.14 | +60.36% | 0 / 0 |
| FixedStringBenchmarks<FixedString16>.PopulateSegmented | 126.40 / 125.96 | 208.50 / 208.44 | +64.96% | 0 / 0 |
| FixedStringBenchmarks<FixedString16>.Serialize | 47.65 / 47.42 | 48.53 / 48.38 | +1.83% | 0 / 0 |
| FixedStringBenchmarks<FixedString16>.SetAndHash | 14.90 / 14.83 | 26.11 / 25.79 | +75.23% | 0 / 0 |
| FixedStringBenchmarks<FixedString32>.PopulateContiguous | 76.44 / 75.84 | 129.90 / 129.24 | +69.94% | 0 / 0 |
| FixedStringBenchmarks<FixedString32>.PopulateSegmented | 138.58 / 138.06 | 227.33 / 226.40 | +64.05% | 0 / 0 |
| FixedStringBenchmarks<FixedString32>.Serialize | 47.90 / 47.62 | 47.22 / 47.08 | -1.43% | 0 / 0 |
| FixedStringBenchmarks<FixedString32>.SetAndHash | 25.02 / 24.91 | 46.78 / 46.52 | +86.98% | 0 / 0 |
| FixedStringBenchmarks<FixedString64>.PopulateContiguous | 74.79 / 74.49 | 144.79 / 143.68 | +93.59% | 0 / 0 |
| FixedStringBenchmarks<FixedString64>.PopulateSegmented | 138.46 / 132.30 | 416.66 / 229.00 | +200.93% | 0 / 0 |
| FixedStringBenchmarks<FixedString64>.Serialize | 50.87 / 50.61 | 49.80 / 49.58 | -2.10% | 0 / 0 |
| FixedStringBenchmarks<FixedString64>.SetAndHash | 59.35 / 58.98 | 89.70 / 89.06 | +51.15% | 0 / 0 |
| FixedStringBenchmarks<FixedString8>.PopulateContiguous | 71.47 / 71.26 | 115.58 / 114.89 | +61.73% | 0 / 0 |
| FixedStringBenchmarks<FixedString8>.PopulateSegmented | 130.06 / 129.55 | 222.11 / 220.93 | +70.77% | 0 / 0 |
| FixedStringBenchmarks<FixedString8>.Serialize | 48.80 / 48.49 | 48.03 / 47.72 | -1.57% | 0 / 0 |
| FixedStringBenchmarks<FixedString8>.SetAndHash | 6.97 / 6.94 | 13.71 / 13.68 | +96.63% | 0 / 0 |
| JsonParsingBenchmarks.PopulatorNewObject | 486.12 / 483.35 | 576.16 / 573.45 | +18.52% | 120 / 120 |
| JsonParsingBenchmarks.PopulatorReusedInterned | 434.59 / 432.32 | 577.31 / 574.86 | +32.84% | 0 / 0 |
| JsonParsingBenchmarks.PopulatorReusedObject | 813.57 / 994.05 | 588.22 / 585.33 | -27.70% | 40 / 40 |
| JsonParsingBenchmarks.SystemTextJson | 836.26 / 520.23 | 885.26 / 543.93 | +5.86% | 120 / 120 |
| JsonParsingBenchmarks.SystemTextJsonGenerated | 504.87 / 503.67 | 678.93 / 520.91 | +34.47% | 120 / 120 |
| JsonWritingBenchmarks.PushulatorReusedWriter | 311.12 / 309.89 | 309.31 / 308.05 | -0.58% | 0 / 0 |
| JsonWritingBenchmarks.SystemTextJson | 350.28 / 348.57 | 362.70 / 358.25 | +3.55% | 0 / 0 |
| JsonWritingBenchmarks.SystemTextJsonGenerated | 274.34 / 272.53 | 279.62 / 278.01 | +1.92% | 0 / 0 |
| LargeJsonParsingBenchmarks.PopulatorNewObject | 2105.97 / 2098.95 | 3086.64 / 3081.43 | +46.57% | 208 / 208 |
| LargeJsonParsingBenchmarks.PopulatorReusedInterned | 1911.88 / 1901.39 | 3149.77 / 3139.15 | +64.75% | 0 / 0 |
| LargeJsonParsingBenchmarks.PopulatorReusedObject | 2239.96 / 2160.17 | 3024.74 / 3019.06 | +35.04% | 120 / 120 |
| LargeJsonParsingBenchmarks.PopulatorStructRef | 1853.99 / 1847.01 | 3085.09 / 3065.99 | +66.40% | 0 / 0 |
| LargeJsonParsingBenchmarks.SystemTextJson | 2293.92 / 2294.64 | 2324.84 / 2318.94 | +1.35% | 208 / 208 |
| PopulatorBenchmarks.Gate_JsonPopulator_FastList_Reused_Interned | 1552646.04 / 1526972.11 | 2413430.29 / 2415526.98 | +55.44% | 0 / 0 |
| PopulatorBenchmarks.Gate_JsonPopulator_FastList_Reused_Interned_Struct | 1598802.14 / 1575921.64 | 2307185.99 / 2306662.69 | +44.31% | 0 / 0 |
| PopulatorBenchmarks.Gate_Standard_Deserialize_List | 1831769.90 / 1809718.93 | 1873441.49 / 1842434.56 | +2.27% | 141408 / 141408 |
| PopulatorBenchmarks.JsonPopulator_Class_Reused_Interned | 568.81 / 564.05 | 661.82 / 658.42 | +16.35% | 0 / 0 |
| PopulatorBenchmarks.JsonPopulator_Struct_Ref | 481.52 / 478.42 | 582.86 / 579.78 | +21.05% | 0 / 0 |
| PopulatorBenchmarks.Standard_Deserialize_Class | 625.73 / 623.69 | 590.97 / 587.43 | -5.55% | 120 / 120 |
| PushulatorBenchmarks.JsonPushulator_Class | 305.08 / 304.05 | 307.91 / 305.89 | +0.93% | 0 / 0 |
| PushulatorBenchmarks.JsonPushulator_Struct | 275.19 / 274.04 | 280.03 / 278.35 | +1.76% | 0 / 0 |
| PushulatorBenchmarks.Manual_Utf8JsonWriter_Direct | 320.19 / 317.70 | 311.17 / 309.52 | -2.82% | 0 / 0 |
| PushulatorBenchmarks.Standard_Serialize_Class | 424.54 / 422.88 | 402.09 / 400.18 | -5.29% | 192 / 192 |
| PushulatorBenchmarks.Standard_Serialize_Writer | 355.58 / 353.89 | 340.96 / 338.54 | -4.11% | 0 / 0 |
| RouterBenchmarks.Route10kMessages_Custom | 48.94 / 48.59 | 298.51 / 293.86 | +509.93% | 0 / 0 |
| RouterBenchmarks.Route10kMessages_JsonReader | 82.92 / 82.90 | 324.21 / 321.88 | +290.98% | 0 / 0 |
| RouterBenchmarks.Route10kMessages_Regex | 93.57 / 92.92 | 343.95 / 337.94 | +267.58% | 0 / 0 |

All successful cases retain 5 warmups and 15 actual measurements per launch, target 500 ms, one launch, CPU 12, DontRemove. The summary retains each ordered sample, mean/median, B/op, actual duration and actual operation count. Failed or incomplete cases are explicit rather than retried. BenchmarkDotNet normalizes batches: router time is per message among 10,000; enum corpus is per document among 4992; A4 string/list batches are per item among 128. Other cases are per invocation/document or one Set-plus-hash.

Several processes change speed during actual samples, and every observation is kept. Trade framework reflection means/medians differ materially on both phases; generated Trade also differs on A5. The A5 Uniform13 corpus and segmented FixedString64/128 rows likewise have high means relative to medians. Main's non-interned reused Trade case changes regime too. The full ordered samples in the summary show these transitions; no late-only replacement statistic or timing rerun is used. Reading both means and medians is necessary for these rows.

## Comparability and safety

Sixty cases use identical benchmark source on both snapshots. The three router methods retain each revision's native harness: the current lookup helper has bounded scratch storage while main uses the original small input-derived stack buffer. Same seed 42, symbol universe, price/quantity generation and validation oracle are preserved; generated UtcNow timestamps differ, so message bytes are not identical between processes. Current resource scanning cost is included. A7 semantic routing fixes remain separate work.

FixedString tests use valid full-capacity ASCII within live local owners; no escaping span is exercised. Enum values are dense Int32 with 13 or 64 declared names; State64 means 64 names rather than 64-bit storage. No unsafe 64-bit enum read, giant sparse cache, malformed-input crash or uncontrolled retention stress test is timed. Cache preparation is bounded to predefined values. Enum Active-only lookup benefits from changed name order; uniform corpus rows cover the complete declared-name distributions separately.

The saturation row intentionally changes behavior: after filling 16,384 entries, old code retains the extra candidate, whereas the new bounded interner returns it uncached. Subsequent repetitions are an old hit versus a new allocation. New-string insertion batches include amortized cache construction. These costs cannot be described as equal-cache lookup overhead.

The Large fixture has 49 JSON fields and 9 mapped model members; it does not materialize 50 properties. Methods create new objects/strings, reuse destinations, or reuse warmed interners as named. Framework parser/writer rows are measured freshly in both phases. Ownership differences remain part of those workloads; framework control movement cannot be attributed to custom parser changes.

## Evidence

[Summary](summary.json) · [Main raw bundle](before.tar.gz) · [Current A5 raw bundle](after.tar.gz) · [Checksums](artifacts.sha256.json)

Bundles retain frozen source snapshots, exact commands and wall-clock times, .NET/OS/CPU conditions, all BenchmarkDotNet exports/logs, source and Release fingerprints, actual generated worker/reference binaries and generated project sources. Runtime/harness source hashes identify the candidate; binary builds from different roots and generated workers have separate retained fingerprints. The CPU sibling is not isolated. Builds/tests did not run concurrently with timing. Actual iteration durations may differ from their requested target, and all samples are kept. No optimization or replacement timing is performed in this comparison. Historical evidence is unchanged; no commit/push is made.

Runner and capture-helper scripts are retained under tooling. Adapt temporary paths when reproducing. Source snapshot files have an extra .txt suffix to remove when restoring sources. Inventory compilation/listing commands and expected listing exit semantics are retained separately in each bundle. Independent static review confirmed all 63 workloads are safe and bounded before timing. Final evidence acceptance is separate.
