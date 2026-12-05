# A5 JSON correctness comparison

One sequential before/after series compares committed A4 (138317b) with the validated A5 working tree. New benchmark source, existing selected workloads and fixture bytes are identical. No additional tuning runs or statistical gate were used.

| Case | Before mean / median, ns/op | After mean / median, ns/op | Mean change | B/op before / after |
| --- | ---: | ---: | ---: | ---: |
| A5CorrectnessBenchmarks.FixedStringSetAscii | 23.46 / 23.32 | 37.13 / 36.78 | +58.26% | 0 / 0 |
| A5CorrectnessBenchmarks.QuotedIntSegmented | 160.65 / 158.69 | 344.28 / 434.97 | +114.30% | 0 / 0 |
| JsonParsingBenchmarks.PopulatorReusedInterned | 507.33 / 505.26 | 613.73 / 610.53 | +20.97% | 0 / 0 |
| LargeJsonParsingBenchmarks.PopulatorReusedInterned | 2920.46 / 3145.68 | 3445.17 / 3437.63 | +17.97% | 0 / 0 |
| PopulatorBenchmarks.Gate_JsonPopulator_FastList_Reused_Interned | 1788285.89 / 1785402.50 | 2589253.73 / 2579386.71 | +44.79% | 0 / 0 |

Each operation is one Set-plus-hash or one whole JSON document. The Gate document contains 592 contracts. All 15 actual results are retained. The [summary](summary.json) contains ordered samples, ranges, medians, early/late-five averages, actual iteration durations/operation counts and source fingerprints.

Only inputs with correct identical values on both revisions enter this timing comparison. The new FixedString32.Set workload uses 25 ASCII bytes within capacity, followed by hashing of the written bytes. The new quoted-int workload populates one reused int member from 123456 split after its first 3 digits; setup verifies both the actual token segmentation and an independent JSON oracle. Malformed values, incorrect legacy escape handling and invalid UTF-8 are checked for correctness rather than presented as speed baselines.

All inputs, segments and reusable destination graphs/delegates are prepared outside timing. Existing Trade/Large controls and the original full Gate workload retain their unchanged setup and warmed interning lifecycle. No fresh framework-parser comparison is included.

The quoted-int AFTER process changes speed during actual measurements: the first eight results are about 435–439 ns/document, the last seven are mostly 230 ns with one 292 ns sample. Its mean and median therefore differ materially, and all samples remain included. The Large BEFORE process changes from about 3.4–3.9 us/document to about 2.2–2.4 us; Large AFTER is approximately 3.4–3.5 us throughout actual measurements. These transitions prevent isolating A5 cost from the corresponding aggregate ratios. No extra profiling or replacement timing was performed.

Actual iterations differ from the requested target for some cases: Large BEFORE lasts 97–173 ms at 44,288 operations, quoted-int AFTER 103–197 ms at 445,920 operations, and Gate BEFORE/AFTER 114–117/123–129 ms at 64/48 operations. Normalization uses the actual operation counts, and the full duration/count arrays are retained.

## Provenance

The before tree is git archive 138317b plus the one new benchmark source; the after tree is a frozen validated working copy. Exact source snapshots, source and Release hashes, actual generated worker/reference DLLs and sources, full JSON/CSV/Markdown/HTML and console logs are in the bundles. All benchmark and fixture hashes match across phases. Runtime and harness source hashes match the final validated candidate. Release builds from different directories and actual generated workers have their own retained binary fingerprints.

Settings: logical CPU 12, 5 warmups, 15 actual iterations targeting 500 ms, one launch and DontRemove, before followed by after. Exact commands, wall-clock times, .NET/OS/CPU details and pre/post conditions are retained. The CPU sibling is not isolated. Builds/tests did not run concurrently with timing. Actual iteration durations can differ from their target when pilot/warmup speed changes; all durations are retained in the summary rather than replacing samples. Observed ratios describe this pass and these explicit operations.

Executed runner/packaging scripts and the unchanged snapshot/capture helper are archived under tooling. Only snapshot/capture/conditions helpers from enum-study.py are used; its historical A/A protocol is not applied. Temporary paths must be adapted for rerunning. Retained validation directories include complete commands and logs. Final locked restore and Release build passed with 0 warnings/errors, all 250 .NET tests passed, all 63 Dry cases passed, the 155-byte sample passed, and final scoped documentation/evidence plus 39 Python tests passed. Earlier compilation/test failures are retained. The final runtime validation stopped at the documentation provenance check; that check and all Python tests passed separately after a narrow tooling/test-amendment update. No extra runtime run was needed for that documentation-validator change. Independent read-only code review accepted the runtime before AFTER timing. Hosted Linux/Windows CI remains pending; no commit/push occurred during measurement.

[Summary](summary.json) · [Before raw bundle](before.tar.gz) · [After raw bundle](after.tar.gz) · [Checksums](artifacts.sha256.json)
