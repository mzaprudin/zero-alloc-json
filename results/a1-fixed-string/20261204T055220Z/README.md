# A1 FixedString before and after

All 22 matched cases completed with 0 B/op before and after. Times below are ns/op. Error is the BenchmarkDotNet 99.9% confidence-interval half-width. Delta is `(after / before - 1) * 100`; positive values are slower. One before and one after launch per case do not establish deployment tail latency or eliminate code-layout/host drift.

The same harness measures 20 fixed-string cases and two unchanged parser controls. Full-capacity ASCII input, warmed metadata and reused targets/writers are prepared outside timing. Both phases use .NET 10.0.15 / SDK 10.0.115 on Ryzen 9 5950X, Linux x64, logical CPU 12; 5 warmups and 15 measurement iterations targeting 500 ms, one launch. BenchmarkDotNet may remove outliers; raw samples are retained.

| Type | Operation | Before, ns/op | After, ns/op | Delta | B/op before / after |
| --- | --- | ---: | ---: | ---: | ---: |
| FixedStringBenchmarks<FixedString128> | PopulateContiguous | 81.56 ± 1.06 | 85.28 ± 1.11 | +4.56% | 0 / 0 |
| FixedStringBenchmarks<FixedString128> | PopulateSegmented | 144.15 ± 0.96 | 146.71 ± 1.43 | +1.78% | 0 / 0 |
| FixedStringBenchmarks<FixedString128> | Serialize | 54.28 ± 0.31 | 55.81 ± 0.30 | +2.82% | 0 / 0 |
| FixedStringBenchmarks<FixedString128> | SetAndHash | 118.84 ± 1.80 | 118.56 ± 1.22 | -0.24% | 0 / 0 |
| FixedStringBenchmarks<FixedString16> | PopulateContiguous | 72.44 ± 0.91 | 72.95 ± 1.07 | +0.71% | 0 / 0 |
| FixedStringBenchmarks<FixedString16> | PopulateSegmented | 125.06 ± 0.91 | 126.70 ± 0.59 | +1.31% | 0 / 0 |
| FixedStringBenchmarks<FixedString16> | Serialize | 49.06 ± 0.33 | 46.34 ± 0.08 | -5.55% | 0 / 0 |
| FixedStringBenchmarks<FixedString16> | SetAndHash | 14.87 ± 0.09 | 15.16 ± 0.34 | +1.95% | 0 / 0 |
| FixedStringBenchmarks<FixedString32> | PopulateContiguous | 75.43 ± 0.54 | 74.73 ± 0.45 | -0.92% | 0 / 0 |
| FixedStringBenchmarks<FixedString32> | PopulateSegmented | 135.55 ± 0.35 | 136.22 ± 0.77 | +0.50% | 0 / 0 |
| FixedStringBenchmarks<FixedString32> | Serialize | 47.94 ± 0.32 | 46.88 ± 0.20 | -2.21% | 0 / 0 |
| FixedStringBenchmarks<FixedString32> | SetAndHash | 23.54 ± 0.23 | 25.60 ± 0.25 | +8.76% | 0 / 0 |
| FixedStringBenchmarks<FixedString64> | PopulateContiguous | 77.58 ± 1.24 | 74.97 ± 0.64 | -3.37% | 0 / 0 |
| FixedStringBenchmarks<FixedString64> | PopulateSegmented | 134.44 ± 1.78 | 132.55 ± 0.28 | -1.40% | 0 / 0 |
| FixedStringBenchmarks<FixedString64> | Serialize | 50.20 ± 0.23 | 48.67 ± 0.38 | -3.04% | 0 / 0 |
| FixedStringBenchmarks<FixedString64> | SetAndHash | 52.24 ± 1.24 | 52.01 ± 0.24 | -0.44% | 0 / 0 |
| FixedStringBenchmarks<FixedString8> | PopulateContiguous | 71.00 ± 1.00 | 73.19 ± 0.82 | +3.08% | 0 / 0 |
| FixedStringBenchmarks<FixedString8> | PopulateSegmented | 137.57 ± 3.24 | 129.35 ± 1.39 | -5.97% | 0 / 0 |
| FixedStringBenchmarks<FixedString8> | Serialize | 47.34 ± 0.23 | 46.81 ± 0.98 | -1.12% | 0 / 0 |
| FixedStringBenchmarks<FixedString8> | SetAndHash | 6.93 ± 0.09 | 7.82 ± 0.13 | +12.82% | 0 / 0 |
| JsonParsingBenchmarks | PopulatorReusedInterned | 440.65 ± 4.21 | 441.57 ± 5.62 | +0.21% | 0 / 0 |
| LargeJsonParsingBenchmarks | PopulatorReusedInterned | 1881.03 ± 15.69 | 1878.52 ± 12.56 | -0.13% | 0 / 0 |

## Evidence and reproduction

[Machine-readable comparison](summary.json) · [Before raw bundle](before.tar.gz) · [After raw bundle](after.tar.gz) · [Checksums](artifacts.sha256.json)

Archives contain commands, environment, exact source snapshots (stored with a .txt suffix to avoid BenchmarkDotNet project-discovery collisions), binary hashes, full BenchmarkDotNet logs and JSON/CSV/Markdown/HTML exports. The after bundle also contains test/Dry/documentation logs and the comparison script. The first baseline attempt stopped before measurement because archived project files were found as duplicate projects; it is retained separately inside the before bundle and excluded from the comparison.

To regenerate the table data, extract both archives into one temporary directory and run `python3 compare.py EXTRACTED_DIR OUTPUT_DIR`. To repeat measurements, reconstruct each source snapshot in an isolated checkout, remove the .txt storage suffix, restore/build Release and use its recorded command with the artifacts path changed to the new output directory. Original import and historical published reports remain byte-identical.

[API migration and remaining scope](../../../docs/fixed-string-safety.md)

Binary provenance limitation: both phases retain root Release-build fingerprints; the exact auto-generated BenchmarkDotNet worker hashes were captured only after the fixed-version run. The before worker separate binary hash was not captured; exact sources and root build hashes are available.
