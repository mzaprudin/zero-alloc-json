# A5 bounded validation/decode follow-up

One sequential before/after series compares the validated strict A5 working snapshot with its bounded duplicate-validation/decode follow-up. Both versions already enforce the A5 correctness contract; the baseline is not committed A4 (138317b). The existing A5 benchmark source, selected workloads and fixture bytes are identical. No additional tuning runs or statistical gate were used.

| Case | Before mean / median, ns/op | After mean / median, ns/op | Mean change | B/op before / after |
| --- | ---: | ---: | ---: | ---: |
| A5CorrectnessBenchmarks.FixedStringSetAscii | 37.27 / 37.11 | 36.94 / 36.70 | -0.89% | 0 / 0 |
| A5CorrectnessBenchmarks.QuotedIntSegmented | 227.88 / 226.84 | 394.92 / 553.77 | +73.30% | 0 / 0 |
| JsonParsingBenchmarks.PopulatorReusedInterned | 611.50 / 609.40 | 545.85 / 545.28 | -10.74% | 0 / 0 |
| LargeJsonParsingBenchmarks.PopulatorReusedInterned | 3382.83 / 3360.50 | 3014.05 / 3007.80 | -10.90% | 0 / 0 |
| PopulatorBenchmarks.Gate_JsonPopulator_FastList_Reused_Interned | 2538811.53 / 2535672.42 | 2338383.14 / 2330994.08 | -7.89% | 0 / 0 |

Each operation is one Set-plus-hash or one whole JSON document. The Gate document contains 592 contracts. All 15 actual results are retained. The [summary](summary.json) contains ordered samples, ranges, medians, early/late-five averages, actual iteration durations/operation counts and source fingerprints.

Only inputs with correct identical values on both revisions enter this timing comparison. The FixedString32.Set control workload uses 25 ASCII bytes within capacity, followed by hashing of the written bytes. The quoted-int workload populates one reused int member from 123456 split after its first 3 digits; setup verifies both the actual token segmentation and an independent JSON oracle. Malformed values, incorrect legacy escape handling and invalid UTF-8 are checked for correctness rather than presented as speed baselines.

All inputs, segments and reusable destination graphs/delegates are prepared outside timing. Existing Trade/Large workloads and the original full Gate workload retain their unchanged setup and warmed interning lifecycle. FixedString.Set is an unchanged runtime control; only JsonReadContext and JsonPopulator differ between these phases. No fresh framework-parser comparison is included.

The quoted-int AFTER process changes speed during actual measurements: the first eight results are about 554–573 ns/document, the ninth is 318 ns, and the final six are mostly 178–181 ns with one 255 ns sample. All 15 values remain included: the mean increases 73.30% and median 144.12%. The final values are descriptive observations, not a replacement aggregate. The cause of the transition was not profiled. Other actual series show no comparable regime transition, with isolated higher results retained. No replacement timing was performed.

Actual iterations differ from the requested target for some cases: quoted-int AFTER lasts 65–208 ms at 361,472 operations (BEFORE 501–529 ms at 2,196,672 operations), and Gate BEFORE/AFTER lasts 121–124/111–116 ms at 48 operations. Normalization uses actual operation counts, and full duration/count arrays are retained. The other cases are approximately 500 ms/iteration.


## Provenance

The before tree is the validated strict A5 working snapshot, with 63 runtime/test/harness/fixture source identities verified against the initial A5 after snapshot. The after tree is the validated bounded follow-up. Commit 138317b identifies their common A4 ancestor and does not by itself identify either working snapshot. Exact source snapshots, source and Release hashes, actual generated worker/reference DLLs and sources, full JSON/CSV/Markdown/HTML and console logs are in the bundles. All benchmark and fixture hashes match across phases. Runtime and harness source hashes match the final validated candidate. Release builds from different directories and actual generated workers have their own retained binary fingerprints.

Settings: logical CPU 12, 5 warmups, 15 actual iterations targeting 500 ms, one launch and DontRemove, before followed by after. Exact commands, wall-clock times, .NET/OS/CPU details and pre/post conditions are retained. The CPU sibling is not isolated. Builds/tests did not run concurrently with timing. Actual iteration durations can differ from their target when pilot/warmup speed changes; all durations are retained in the summary rather than replacing samples. Observed ratios describe this pass and these explicit operations.

Executed runner/packaging scripts and the unchanged snapshot/capture helper are archived under tooling. Only snapshot/capture/conditions helpers from enum-study.py are used; its historical A/A protocol is not applied. Temporary paths must be adapted for rerunning. Retained validation includes complete commands and logs: locked restore, Release build with 0 warnings/errors, all 259 .NET tests, all 63 Dry cases, the 155-byte sample, documentation/evidence and 39 Python tests passed. Earlier initial A5 compilation/test attempts remain in the separate initial A5 package. Both phases preserve strict A5 behavior; only duplicate validation/decode work is reduced. Independent read-only code review accepted the runtime before AFTER timing. Hosted Linux/Windows CI remains pending; no commit/push occurred during measurement.

[Summary](summary.json) · [Before raw bundle](before.tar.gz) · [After raw bundle](after.tar.gz) · [Checksums](artifacts.sha256.json)
