# A4 bounded retention and FastList comparison

One sequential before/after series compares committed A3 (0f0cd26) with the validated A4 working tree. New benchmark source, existing selected workloads and fixture bytes are identical. No additional tuning runs or statistical gate were used.

| Case | Before mean / median, ns/op | After mean / median, ns/op | Mean change | B/op before / after |
| --- | ---: | ---: | ---: | ---: |
| Hit | 11.64 / 11.55 | 9.81 / 9.79 | -15.66% | 0 / 0 |
| NewStringsBatch128 | 63.58 / 63.45 | 75.68 / 75.37 | +19.04% | 161 / 161 |
| PreallocatedFastList | 1.09 / 1.08 | 1.15 / 1.14 | +5.71% | 0 / 0 |
| SaturatedRepeatedValues | 10.73 / 10.67 | 31.47 / 31.09 | +193.40% | 0 / 80 |
| PopulatorReusedInterned | 510.62 / 507.11 | 511.68 / 506.73 | +0.21% | 0 / 0 |
| Gate_JsonPopulator_FastList_Reused_Interned | 1863931.47 / 1856302.38 | 1809780.10 / 1806719.73 | -2.91% | 0 / 0 |

Units: Hit and SaturatedRepeatedValues are per lookup/candidate; NewStringsBatch128 is per inserted value including 1/128 of fresh-cache construction; PreallocatedFastList is per integer slot including 1/128 of Clear. Trade is per message; Gate is per complete array document (592 contracts). All 15 actual results are retained. The [summary](summary.json) contains ordered samples, ranges, medians, early/late-five averages and source fingerprints.

Saturation intentionally changes behavior: both phases fill the default-constructed cache with 16,384 distinct 14-character values, then prepare the same extra candidate. Old code retains that candidate, so measured repetitions hit. A4's entry budget is exhausted, so repetitions allocate an uncached string. This is the cost of the new retention policy, not a pure miss or hit comparison. Existing retained hits still return their canonical string. The fresh-cache insertion workload allocates by design and amortizes constructor and table costs across 128 inputs. These budgets bound retained content, not total process RSS.

All inputs, strings, delegates and destination graphs needed by reused scenarios are prepared outside timing. The new FastList case uses int slots and performs no growth or deep-reset work. Trade retains its existing warmed session interner; the original Gate workload uses Shared.GlobalInterner. Complete Gate input bytes and its existing setup oracle are unchanged. No fresh framework-parser measurement is included.

## Provenance

The before tree is git archive 0f0cd26 plus the one new benchmark source; the after tree is a frozen validated working copy. Exact source snapshots, source and Release hashes, actual generated worker/reference DLLs and sources, full JSON/CSV/Markdown/HTML and console logs are in the bundles. All selected benchmark and fixture hashes match across phases. Runtime hashes identify the candidate independently of uncommitted repository state.

The actual sample series show no large transition between slow and fast regimes; isolated higher observations remain included. Gate has a large warmup transition in both phases: about 8–10 ms/document in early warmups, about 2 ms in the last, then approximately 1.8 ms throughout actual measurements. BDN fixes 64 operations during its slower pilot, so actual Gate iterations last about 115–125 ms despite the requested 500 ms target. The summary retains actual durations and operation counts; no replacement run was added.

Settings: logical CPU 12, 5 warmups, 15 actual iterations targeting 500 ms, one launch and DontRemove, before followed by after. Exact commands, wall-clock times, .NET/OS/CPU details and pre/post conditions are retained. The CPU sibling is not isolated. Builds/tests did not run concurrently with timing. Observed ratios describe this pass and the explicit operations above.

Executed runner and packaging scripts and the unchanged snapshot/capture helper are archived under tooling. Only snapshot/capture/conditions helpers from enum-study.py are used; its historical A/A protocol is not applied. Temporary paths must be adapted for rerunning. Validation logs are retained inside the after archive: locked restore, final Release build with 0 warnings/errors, all 163 .NET tests, all 61 Dry cases, the 155-byte sample, documentation/evidence and 38 Python tests passed. The initial validation and the superseded builds with assertion-style warnings are retained too; the final tests-only style correction was followed by a clean build/test. Runtime and harness source hashes match the final validated candidate. Release builds from different directories and the actual generated workers have their own retained binary fingerprints. Independent read-only code review accepted the runtime before AFTER timing. Hosted Linux/Windows CI remains pending; no commit/push occurred.

[Summary](summary.json) · [Before raw bundle](before.tar.gz) · [After raw bundle](after.tar.gz) · [Checksums](artifacts.sha256.json)
