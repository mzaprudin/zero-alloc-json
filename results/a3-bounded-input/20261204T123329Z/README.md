# A3 bounded-input deductions: before and after

This small follow-up avoids accounting already implied by the actual supplied input length and the owned reader's configured depth. Both phases have the same A3 limits; the before version already includes the guards. The [original A3 comparison](../../a3-resource-limits/20261204T111733Z/README.md) separately records their introduction. Historical tables and archives are unchanged.

| Case | Before mean / median, ns/message | After mean / median, ns/message | Mean change | B/op before / after |
| --- | ---: | ---: | ---: | ---: |
| Trade reused/interned | 571.61 / 565.23 | 838.38 / 540.15 | +46.67% | 0 / 0 |
| Large reused/interned | 2536.43 / 2515.95 | 2222.91 / 2205.13 | -12.36% | 0 / 0 |
| Original compact-ASCII Span router | 387.58 / 387.56 | 299.85 / 296.52 | -22.64% | 0 / 0 |

All 15 overhead-adjusted result samples enter each mean and median. The [summary](summary.json) retains their original order, ranges and early/late-five means. These are one sequential pass's observations on this host, not portable bounds or an isolated causal measurement of each change. No extra measurements, tuning candidates or statistical gate were added. All six warmed cases remain 0 B/op.

Trade has no mean improvement in this run: its after mean rises 46.67% while the median falls 4.44%. The after first five results average 1420.47 ns (range 1334.85–1453.71ns), result 6 is 721.97 ns, and the final nine span 513.97–568.68ns. Before is 559.75–606.19ns. Every one of those observations is retained. Large mean/median fall 12.36%/12.35%, and router 22.64%/23.49%; these case-specific observations do not establish a general throughput gain. Timing alone does not identify the cause of the Trade transition.

## What changed

[The public A3 contract](../../../docs/json-read-limits.md) is unchanged. For owned span/sequence inputs, the code checks the full supplied byte length once against MaxMessageBytes before constructing the reader. Own-reader MaxDepth bounds depth. When that same whole length fits the actual configured token or collection-element budget, the corresponding per-token or syntactic array accounting is redundant and omitted. Actual destination collection counts are always checked before growth. Foreign ref-reader entry points retain full accounting. These deductions use the configured limits and actual length, with no fixture-specific branch.

The router's pure resource validation can use BCL Read/Skip when those same bounds already follow from input length and owned-reader options. It still validates the first root before copy/decode/extraction; A7 selection, escape and trailing-value semantics remain outside this change. The three benchmark sources and all fixture bytes match across phases. No helper, benchmark, fixture or generator was modified by this pass.

## Inputs, provenance and validation

The baseline is the validated, uncommitted A3 tree, reused from the previous A3 after-source after all src/benchmark/fixture bytes were verified equal to the current tree before editing. It is not the f172fbb no-guards revision. The after tree contains only two changed runtime files, JsonPopulator.cs and JsonReadContext.cs, whose before/after hashes are in summary.json. Exact source snapshots and actual generated worker/reference DLLs identify both versions independently of the uncommitted branch.

Trade uses the existing 156-byte fixture and a reused target with warmed interning. Large uses 1312 bytes, 49 JSON properties and nine mapped members. The original compact-ASCII Span router processes 10,000 generated messages per invocation and normalizes per message. Its seed 42, 5000-symbol workload and generator are unchanged; the existing UtcNow timestamp is regenerated per setup, so raw generated timestamp bytes are not identical between phases. There is no fresh System.Text.Json comparison in this pass.

Both phases use Ryzen 9 5950X, Ubuntu 24.04.3/Linux x64, SDK 10.0.115/runtime 10.0.15, BDN 0.15.8, logical CPU 12, 5 warmups/15 actual iterations targeting 500 ms/one launch and DontRemove. The before phase precedes after; each runs Trade, Large, then router. Exact commands, wall-clock times and pre/post host conditions are retained; physical-core isolation is not asserted. No builds/tests ran concurrently with timing.

After integration, locked restore, Release build (0 warnings/errors), 137 tests, the 155-byte sample, all 57 Dry cases, documentation/evidence and 38 Python tests passed. An initial build failure in a new test's protected RunningIndex assignment was corrected inside its derived segment helper; both attempts are preserved. Baseline successful validation logs (133 tests/57 Dry/38 Python) are also retained. Separate read-only code review cleared the candidate before after timing. Hosted Linux/Windows CI remains unverified. No commit/push or branch switch occurred.

[Summary and all ordered samples](summary.json) · [Before raw bundle](before.tar.gz) · [After raw bundle and validation](after.tar.gz) · [Checksums](artifacts.sha256.json)

Archives retain exact source snapshots (additional .txt suffix prevents project discovery collisions), commands, environment, source/Release fingerprints, actual generated worker/reference DLLs and sources, full BDN JSON/CSV/Markdown/HTML and logs. Executed external runner/validation/packaging scripts are retained under tooling. Their temporary paths must be adapted for a new run. Only the snapshot/capture/conditions helpers from enum-study.py are used; its separate historical A/A protocol is not applied here.
