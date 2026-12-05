"""Keep imported/historical evidence immutable while recording deliberate library fixes."""
import hashlib
import importlib.util
import json
from pathlib import Path
import tempfile
import unittest

SPEC = importlib.util.spec_from_file_location('evidence', Path(__file__).with_name('verify-evidence.py'))
EVIDENCE = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(EVIDENCE)


class SourceAmendmentTests(unittest.TestCase):
    def setUp(self):
        self.temporary = tempfile.TemporaryDirectory()
        self.addCleanup(self.temporary.cleanup)
        self.root = Path(self.temporary.name)
        (self.root / 'src/Library').mkdir(parents=True)
        (self.root / 'docs').mkdir()
        self.relative = 'src/Library/Value.cs'
        self.path = self.root / self.relative
        self.path.write_bytes(b'original')
        self.baseline = hashlib.sha256(b'original').hexdigest()
        self.provenance = {'files': [{'destination': self.relative, 'destinationSha256': self.baseline}]}
        (self.root / 'docs/fix.md').write_text('Reason and migration.\n')

    def record(self, **overrides):
        entry = {'baseSha256': self.baseline, 'sha256': EVIDENCE.digest(self.path),
                 'reason': 'A1 bounded owner access', 'reference': 'fix.md'}
        entry.update(overrides)
        (self.root / 'docs/source-amendments.json').write_text(json.dumps({
            'baseRevision': 'a' * 40, 'files': {self.relative: entry}}))

    def test_unchanged_sources_need_no_amendment(self):
        amendments = EVIDENCE.load_source_amendments(self.root, self.provenance)
        self.assertEqual({}, amendments)
        EVIDENCE.verify_source(self.root, self.relative, self.baseline, amendments)

    def test_unrecorded_source_change_fails(self):
        self.path.write_bytes(b'changed')
        with self.assertRaises(ValueError):
            EVIDENCE.verify_source(self.root, self.relative, self.baseline, {})

    def test_pinned_successor_accepts_both_original_and_current_snapshot(self):
        self.path.write_bytes(b'fixed')
        self.record()
        amendments = EVIDENCE.load_source_amendments(self.root, self.provenance)
        EVIDENCE.verify_source(self.root, self.relative, self.baseline, amendments)
        EVIDENCE.verify_source(self.root, self.relative, EVIDENCE.digest(self.path), amendments)

    def test_runtime_tampering_after_recording_fails(self):
        self.record()
        self.path.write_bytes(b'tampered')
        with self.assertRaises(ValueError):
            EVIDENCE.load_source_amendments(self.root, self.provenance)

    def test_historical_baseline_cannot_be_replaced(self):
        self.record(baseSha256='b' * 64)
        with self.assertRaises(ValueError):
            EVIDENCE.load_source_amendments(self.root, self.provenance)

    def test_unknown_historical_snapshot_is_not_accepted(self):
        self.path.write_bytes(b'fixed')
        self.record()
        amendments = EVIDENCE.load_source_amendments(self.root, self.provenance)
        with self.assertRaises(ValueError):
            EVIDENCE.verify_source(self.root, self.relative, 'c' * 64, amendments)

    def test_tests_and_evidence_cannot_use_amendments(self):
        self.relative = 'results/report.cs'
        self.path = self.root / self.relative
        self.path.parent.mkdir()
        self.path.write_bytes(b'original')
        self.provenance['files'][0]['destination'] = self.relative
        self.record()
        with self.assertRaises(ValueError):
            EVIDENCE.load_source_amendments(self.root, self.provenance)

    def test_unknown_import_cannot_use_an_amendment(self):
        self.record()
        self.provenance['files'] = []
        with self.assertRaises(ValueError):
            EVIDENCE.load_source_amendments(self.root, self.provenance)

    def test_only_the_imported_router_benchmark_can_use_the_a3_exception(self):
        allowed = 'benchmarks/ZeroAlloc.Json.Benchmarks/Original/RouterBenchmarks.cs'
        for relative in (allowed,
                         'benchmarks/ZeroAlloc.Json.Benchmarks/Original/Other.cs',
                         'tests/Tests/RouterBenchmarks.cs',
                         'fixtures/RouterBenchmarks.cs',
                         'results/RouterBenchmarks.cs'):
            with self.subTest(relative=relative):
                self.relative = relative
                self.path = self.root / relative
                self.path.parent.mkdir(parents=True, exist_ok=True)
                self.path.write_bytes(b'fixed')
                self.provenance['files'][0]['destination'] = relative
                self.record()
                if relative == allowed:
                    amendments = EVIDENCE.load_source_amendments(self.root, self.provenance)
                    EVIDENCE.verify_source(self.root, relative, self.baseline, amendments)
                    self.path.write_bytes(b'tampered')
                    with self.assertRaises(ValueError):
                        EVIDENCE.load_source_amendments(self.root, self.provenance)
                else:
                    with self.assertRaises(ValueError):
                        EVIDENCE.load_source_amendments(self.root, self.provenance)

    def test_rationale_must_exist_inside_docs(self):
        for reference in ('missing.md', '../outside.md', 'source-amendments.json'):
            with self.subTest(reference=reference):
                self.record(reference=reference)
                with self.assertRaises(ValueError):
                    EVIDENCE.load_source_amendments(self.root, self.provenance)

    def test_only_exact_a5_contract_tests_allow_pinned_successors(self):
        allowed = {
            'tests/ZeroAlloc.Json.Tests/JsonPopulatorGuidTests.cs',
            'tests/ZeroAlloc.Json.Tests/JsonPopulatorTests.cs',
            'tests/ZeroAlloc.Json.Tests/ParserContractTests.cs',
        }
        for relative in (*sorted(allowed),
                         'tests/ZeroAlloc.Json.Tests/OtherTests.cs',
                         'tests/Elsewhere/JsonPopulatorTests.cs',
                         'results/JsonPopulatorTests.cs'):
            with self.subTest(relative=relative):
                self.relative = relative
                self.path = self.root / relative
                self.path.parent.mkdir(parents=True, exist_ok=True)
                self.path.write_bytes(b'fixed contract')
                self.provenance['files'][0]['destination'] = relative
                self.record()
                if relative in allowed:
                    amendments = EVIDENCE.load_source_amendments(self.root, self.provenance)
                    EVIDENCE.verify_source(self.root, relative, self.baseline, amendments)
                    self.path.write_bytes(b'unrecorded edit')
                    with self.assertRaises(ValueError):
                        EVIDENCE.load_source_amendments(self.root, self.provenance)
                else:
                    with self.assertRaises(ValueError):
                        EVIDENCE.load_source_amendments(self.root, self.provenance)

    def test_empty_reason_fails(self):
        self.record(reason='')
        with self.assertRaises(ValueError):
            EVIDENCE.load_source_amendments(self.root, self.provenance)


if __name__ == '__main__':
    unittest.main()
