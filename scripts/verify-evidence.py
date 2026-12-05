#!/usr/bin/env python3
"""Read-only acceptance checks for imported files, licenses and measured artifacts."""
import hashlib,importlib.util,json,re,subprocess
from pathlib import Path
ROOT=Path(__file__).resolve().parents[1]
AMENDABLE_ROUTER_BENCHMARK = 'benchmarks/ZeroAlloc.Json.Benchmarks/Original/RouterBenchmarks.cs'
AMENDABLE_A5_TESTS = frozenset({
    'tests/ZeroAlloc.Json.Tests/JsonPopulatorGuidTests.cs',
    'tests/ZeroAlloc.Json.Tests/JsonPopulatorTests.cs',
    'tests/ZeroAlloc.Json.Tests/ParserContractTests.cs',
})
def digest(path):return hashlib.sha256(path.read_bytes()).hexdigest()
def load_source_amendments(root, provenance):
    """Accept only explicit, hash-pinned changes to imported library sources."""
    path = root / 'docs/source-amendments.json'
    if not path.exists():
        return {}
    document = json.loads(path.read_text(encoding='utf-8'))
    if not re.fullmatch(r'[0-9a-f]{40}', document.get('baseRevision', '')):
        raise ValueError('Missing source-amendment base revision')
    imported = {item['destination']: item['destinationSha256'] for item in provenance['files']}
    amendments = document['files']
    for relative, entry in amendments.items():
        parts = Path(relative).parts
        if ((not relative.startswith('src/') and relative != AMENDABLE_ROUTER_BENCHMARK
             and relative not in AMENDABLE_A5_TESTS)
                or '..' in parts or relative not in imported
                or Path(relative).suffix != '.cs'):
            raise ValueError(f'Unsupported source amendment: {relative}')
        if entry.get('baseSha256') != imported[relative]:
            raise ValueError(f'Source amendment changes its historical baseline: {relative}')
        if (not re.fullmatch(r'[0-9a-f]{64}', entry.get('sha256', ''))
                or digest(root / relative) != entry['sha256']):
            raise ValueError(f'Source amendment does not match current bytes: {relative}')
        reference = (root / 'docs' / entry.get('reference', '')).resolve()
        if (not entry.get('reason') or not reference.is_relative_to((root / 'docs').resolve())
                or reference.suffix != '.md' or not reference.is_file()):
            raise ValueError(f'Source amendment requires local rationale: {relative}')
    return amendments


def verify_source(root, relative, expected, amendments):
    """Keep old fingerprints intact; allow only their explicitly recorded successor."""
    actual = digest(root / relative)
    if actual == expected:
        return
    entry = amendments.get(relative)
    if entry is None or entry['baseSha256'] != expected or entry['sha256'] != actual:
        raise ValueError(f'Unrecorded source change: {relative}')


def main():
    """Fail on changed provenance, historical evidence or incomplete published runs."""
    provenance=json.loads((ROOT/'docs/split-provenance.json').read_text(encoding='utf-8'))
    inventory=json.loads((ROOT/'docs/upstream-inventory.json').read_text(encoding='utf-8'))['sha256']
    amendments=load_source_amendments(ROOT, provenance)
    for item in provenance['files']:
        if item['sourceSha256']!=inventory[item['source']]:raise ValueError(f'Invalid upstream hash: {item["source"]}')
        verify_source(ROOT, item['destination'], item['destinationSha256'], amendments)
        if item['source'].startswith(('tests/','results/')) or item['source']=='NOTICE':
            if item['destinationSha256']!=item['sourceSha256']:raise ValueError(f'Changed tests/evidence/license: {item["destination"]}')
    projects=list((ROOT/'src').rglob('*.csproj'))
    for p in projects:
        if 'ProjectReference' in p.read_text(encoding='utf-8'):raise ValueError(f'Library depends on another project: {p}')
    helpers=list((ROOT/'src').rglob('PoolRental.cs'))
    if len(helpers)!=1 or 'internal struct PoolRental' not in helpers[0].read_text(encoding='utf-8'):raise ValueError('PoolRental must be internal')
    spec=importlib.util.spec_from_file_location('measurements',ROOT/'scripts/render-results.py');module=importlib.util.module_from_spec(spec);spec.loader.exec_module(module)
    pointer=ROOT/'results/local/published-run.json'
    if not pointer.exists():raise ValueError('Missing published local run')
    run=ROOT/json.loads(pointer.read_text(encoding='utf-8'))['directory']
    for path in (run/'artifacts.sha256.json',run/'baseline/artifacts.sha256.json'):
        manifest=json.loads(path.read_text(encoding='utf-8'))
        for rel,expected in manifest.items():
            if digest(path.parent/rel)!=expected:raise ValueError(f'Changed measured artifact: {path.parent/rel}')
    snapshot=json.loads((run/'source-snapshot.json').read_text(encoding='utf-8'))['sha256']
    for relative,expected in snapshot.items():
        if relative.endswith(('.cs','.csproj','.props','packages.lock.json')):
            verify_source(ROOT, relative, expected, amendments)
    after=module.reports(run);before=module.reports(run/'baseline')
    streams=module.streaming(run) if module.KIND=='websocket' else None
    for filename,russian in [('README.md',False),('README.ru.md',True)]:
        section=(ROOT/filename).read_text(encoding='utf-8').split('<!-- LOCAL_RESULTS_START -->')[1].split('<!-- LOCAL_RESULTS_END -->')[0].strip()
        if section!=module.render_local(after,streams,russian).strip():
            raise ValueError(f'Generated benchmark table differs from measured reports: {filename}')
        if module.KIND=='websocket':
            ethernet=(ROOT/filename).read_text(encoding='utf-8').split('<!-- ETHERNET_RESULTS_START -->')[1].split('<!-- ETHERNET_RESULTS_END -->')[0].strip()
            if ethernet!=module.render_ethernet(russian).strip():
                raise ValueError(f'Generated Ethernet table differs from measured reports: {filename}')
    if module.KIND=='websocket':module.streaming(run/'baseline')
    print(f'PASS: {len(provenance["files"])} mapped files, hash-pinned tests and historical reports, {len(before)} + {len(after)} historical measured cases; {len(amendments)} documented source amendments; independent library, internal pool helper.')
if __name__=='__main__':main()
