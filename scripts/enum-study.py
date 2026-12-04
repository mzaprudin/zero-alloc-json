#!/usr/bin/env python3
"""Frozen-source paired enum study. No dependency installs or runtime edits."""
import argparse
import datetime as dt
import hashlib
import json
import math
import os
from pathlib import Path
import random
import re
import shutil
import signal
import statistics
import subprocess
import threading
import time

CPU = 12
MASK = 1 << CPU
SEED = 20261204
T95 = {4: 3.182446305284263, 10: 2.2621571628540995}
CORPUS = 'GapSonar.TransportLab.Benchmarks.EnumCorpusBenchmarks.'
TRADE = 'GapSonar.TransportLab.Benchmarks.JsonParsingBenchmarks.PopulatorReusedInterned'
LARGE = 'GapSonar.TransportLab.Benchmarks.LargeJsonParsingBenchmarks.PopulatorReusedInterned'
OLD = 'GapSonar.TransportLab.Benchmarks.EnumBenchmarks.'
AA_METRICS = [CORPUS + 'MixedDocument', TRADE, LARGE]
AB_METRICS = [CORPUS + 'MixedDocument', CORPUS + 'Uniform13', CORPUS + 'Uniform64', TRADE, LARGE,
              OLD + 'WriteKnownName', OLD + 'PopulateNumericSegmented']
PROJECT = 'benchmarks/ZeroAlloc.Json.Benchmarks'


def utc():
    return dt.datetime.now(dt.timezone.utc).isoformat()


def sha(path):
    return hashlib.sha256(Path(path).read_bytes()).hexdigest()


def write(path, value):
    Path(path).parent.mkdir(parents=True, exist_ok=True)
    Path(path).write_text(json.dumps(value, indent=2, ensure_ascii=False) + '\n')


def source_files(root):
    ignored = {'bin', 'obj', '.git', 'results', '__pycache__', 'BenchmarkDotNet.Artifacts', 'TestResults'}
    return [p for p in sorted(root.rglob('*')) if p.is_file()
            and not any(part in ignored for part in p.relative_to(root).parts)]


def snapshot(root, destination):
    files = source_files(root)
    values = {str(p.relative_to(root)): sha(p) for p in files}
    for p in files:
        dest = destination / 'source' / p.relative_to(root)
        dest = dest.with_name(dest.name + '.txt')
        dest.parent.mkdir(parents=True, exist_ok=True)
        shutil.copyfile(p, dest)
    write(destination / 'source-sha256.json', values)
    return values


def sequence(count):
    order = ['AB'] * (count // 2) + ['BA'] * (count // 2)
    random.Random(SEED).shuffle(order)
    return [{'pair': i + 1, 'order': list(labels)} for i, labels in enumerate(order)]


def interval(ratios):
    """One observation per independent process pair, never per BDN iteration."""
    if len(ratios) not in T95 or any(not math.isfinite(x) or x <= 0 for x in ratios):
        raise ValueError('Expected 4 or 10 positive finite paired ratios.')
    logs = [math.log(x) for x in ratios]
    mean = statistics.mean(logs)
    margin = T95[len(logs)] * statistics.stdev(logs) / math.sqrt(len(logs))
    return {'pairs': len(logs), 'df': len(logs) - 1, 'geomean_ratio': math.exp(mean),
            'lower95': math.exp(mean - margin), 'upper95': math.exp(mean + margin),
            'log_ratios': logs, 't_critical_two_sided95': T95[len(logs)]}


def read_optional(path):
    try:
        return Path(path).read_text()
    except (OSError, UnicodeError):
        return None


def conditions():
    """Read host/process conditions without changing global host settings."""
    cgroup = read_optional('/proc/self/cgroup') or ''
    cg = next((line.split('::', 1)[1] for line in cgroup.splitlines() if '::' in line), '')
    cg_path = Path('/sys/fs/cgroup') / cg.lstrip('/')
    cpus = {}
    for cpu in (12, 28):
        prefix = Path(f'/sys/devices/system/cpu/cpu{cpu}')
        cpus[str(cpu)] = {name: read_optional(prefix / 'cpufreq' / name)
                          for name in ('scaling_cur_freq', 'scaling_governor', 'scaling_driver',
                                       'energy_performance_preference')}
    sensors = {}
    for p in sorted(Path('/sys/class/hwmon').glob('hwmon*/temp*_input')):
        sensors[str(p)] = {'millidegrees_c': read_optional(p), 'label': read_optional(p.with_name(p.name.replace('_input', '_label'))),
                           'device': read_optional(p.parent / 'name')}
    return {'utc': utc(), 'loadavg': read_optional('/proc/loadavg'),
            'cpu_stat': '\n'.join(line for line in (read_optional('/proc/stat') or '').splitlines()
                                  if line.startswith(('cpu12 ', 'cpu28 ', 'procs_running ', 'procs_blocked '))),
            'cpu_pressure': read_optional('/proc/pressure/cpu'), 'cpufreq': cpus, 'temperatures': sensors,
            'cgroup': cgroup, 'local_cpu_stat': read_optional(cg_path / 'cpu.stat'),
            'local_cpu_max': read_optional(cg_path / 'cpu.max'),
            'root_cpu_stat': read_optional('/sys/fs/cgroup/cpu.stat')}


def throttled(record):
    values = {}
    for scope in ('local_cpu_stat', 'root_cpu_stat'):
        values[scope] = {line.split()[0]: int(line.split()[1])
                         for line in (record.get(scope) or '').splitlines() if len(line.split()) == 2}
    return values


def worker_process(name):
    matches = []
    for p in Path('/proc').glob('[0-9]*/cmdline'):
        try:
            args = p.read_bytes().decode().split('\0')
            if any(Path(arg).name == name for arg in args) and '--anonymousPipes' in args:
                matches.append(int(p.parent.name))
        except (OSError, UnicodeError):
            pass
    return matches[0] if len(matches) == 1 else None


def capture(root, out):
    """Retain the actual launched worker, not only the ordinary Release build."""
    log = (out / 'benchmark.log').read_text()
    launches = re.findall(r'^// Execute: dotnet (\S+\.dll).* in (.+)$', log, re.M)
    if not launches:
        raise ValueError('No actual generated worker launches found.')
    launched = []
    fingerprints = {}
    generated = {}
    for name, cwd in sorted(set(launches)):
        directory = Path(cwd)
        worker = directory / name
        launched.append({'file': str(worker.relative_to(root)), 'sha256': sha(worker)})
        for p in sorted(directory.rglob('*')):
            if p.is_file() and p.suffix in ('.dll', '.pdb', '.json'):
                key = str(p.relative_to(root))
                fingerprints[key] = sha(p)
                if p.name.startswith('ZeroAlloc.Json'):
                    dest = out / 'worker-binaries' / key
                    dest.parent.mkdir(parents=True, exist_ok=True)
                    shutil.copyfile(p, dest)
        for p in sorted(directory.parents[2].iterdir()):
            if p.is_file():
                key = str(p.relative_to(root))
                generated[key] = sha(p)
                dest = out / 'worker-source' / key
                dest = dest.with_name(dest.name + '.txt')
                dest.parent.mkdir(parents=True, exist_ok=True)
                shutil.copyfile(p, dest)
    write(out / 'actual-workers.json', {'launch_count': len(launches), 'workers': launched})
    write(out / 'worker-binaries-sha256.json', fingerprints)
    write(out / 'generated-worker-source-sha256.json', generated)


def verify_worker_identity(root, execute_line, identity_path):
    match = re.match(r'^// Execute: dotnet (\S+\.dll).* in (.+)$', execute_line.strip())
    if not match:
        raise ValueError('Cannot identify actual worker build context.')
    worker_name, cwd = match.groups()
    directory = Path(cwd)
    files = {name: sha(directory / name) for name in ('ZeroAlloc.Json.dll', 'ZeroAlloc.Json.Benchmarks.dll')}
    worker_hash = sha(directory / worker_name)
    if identity_path.exists():
        if sha(identity_path) != identity_path.with_suffix('.sha256').read_text().strip():
            raise ValueError('Supplemental BDN identity record changed.')
        frozen_identity = json.loads(identity_path.read_text())
        if files != frozen_identity['library_harness_sha256']:
            raise ValueError('BDN-specific baseline binary identity changed; experiment invalid, no replacement.')
    else:
        write(identity_path, {'frozen_utc': utc(), 'capture_phase': 'First Execute line, before any WorkloadActual sample is read',
                              'worker_path': str((directory / worker_name).relative_to(root)),
                              'library_harness_sha256': files, 'generated_worker_sha256': worker_hash})
        identity_path.with_suffix('.sha256').write_text(sha(identity_path) + '\n')
    return {'utc': utc(), 'event': 'frozen_worker_identity_verified', 'identity_record_sha256': sha(identity_path),
            'library_harness_sha256': files, 'generated_worker_sha256': worker_hash}


def execute(root, out, metrics, profile=False):
    out.mkdir(parents=True, exist_ok=False)
    identity_path = out.parents[2] / 'baseline/bdn-aa-identity.json' if not profile else out.parent / 'baseline/bdn-profile-identity.json'
    before = conditions()
    write(out / 'conditions-before.json', before)
    cmd = ['taskset', '-c', str(CPU), 'dotnet', 'run', '-c', 'Release', '--no-build', '--project', PROJECT,
           '--', '--filter', *metrics, '--warmupCount', '5', '--iterationCount', '15', '--iterationTime', '500',
           '--launchCount', '1', '--affinity', str(MASK), '--outliers', 'DontRemove', '--exporters', 'json',
           '--keepFiles', 'true', '--artifacts', str(out / 'bdn')]
    if profile:
        cmd += ['--disasm', '--disasmDepth', '4']
    meta = {'cwd': str(root), 'argv': cmd, 'started_utc': utc(), 'profile_only': profile}
    write(out / 'command.json', meta)
    stop = threading.Event()
    def monitor():
        with (out / 'conditions-series.jsonl').open('w') as stream:
            while not stop.is_set():
                stream.write(json.dumps(conditions()) + '\n')
                stream.flush()
                stop.wait(1)
    thread = threading.Thread(target=monitor, daemon=True)
    thread.start()
    events = []
    traces = []
    profiled = set()
    current_worker = None
    current_case = None
    try:
        with (out / 'benchmark.log').open('w') as stream:
            process = subprocess.Popen(cmd, cwd=root, stdout=subprocess.PIPE, stderr=subprocess.STDOUT,
                                       text=True, bufsize=1, start_new_session=True)
            for line in process.stdout:
                stream.write(line)
                stream.flush()
                if line.startswith('// Benchmark: '):
                    current_case = line.strip()
                if line.startswith('// Execute: dotnet '):
                    current_worker = line.split()[3]
                    try:
                        events.append(verify_worker_identity(root, line, identity_path))
                    except ValueError as error:
                        meta['identity_error'] = str(error)
                        events.append({'utc': utc(), 'event': 'invalid_identity_stop', 'error': str(error)})
                        os.killpg(process.pid, signal.SIGTERM)
                        for remaining in process.stdout:
                            stream.write(remaining)
                        break
                    events.append({'utc': utc(), 'event': 'execute', 'line': line.strip()})
                if line.startswith(('WorkloadWarmup', 'WorkloadActual', 'WorkloadResult', '// Benchmark Process')):
                    events.append({'utc': utc(), 'event': line.split()[0], 'case': current_case, 'line': line.strip()})
                if profile and re.match(r'^WorkloadActual\s+1:', line) and current_case not in profiled:
                    pid = worker_process(current_worker)
                    event = {'utc': utc(), 'event': 'profile_attach_after_first_actual', 'case': current_case,
                             'worker_name': current_worker, 'pid': pid}
                    profiled.add(current_case)
                    if pid:
                        trace = out / f'workload-{len(traces)+1}.nettrace'
                        tracecmd = ['dotnet-trace', 'collect', '--process-id', str(pid), '--duration', '00:00:05',
                                    '--profile', 'cpu-sampling', '--buffersize', '64', '--output', str(trace)]
                        tracelog = (out / f'workload-{len(traces)+1}-trace.log').open('w')
                        tracer = subprocess.Popen(tracecmd, stdout=tracelog, stderr=subprocess.STDOUT)
                        traces.append((tracer, tracelog, event, tracecmd))
                        event['argv'] = tracecmd
                    events.append(event)
            meta['exit_code'] = process.wait()
        for tracer, tracelog, event, tracecmd in traces:
            try:
                event['trace_exit_code'] = tracer.wait(timeout=30)
            except subprocess.TimeoutExpired:
                tracer.kill()
                event['trace_exit_code'] = tracer.wait()
                event['trace_timeout'] = True
            tracelog.close()
    finally:
        stop.set()
        thread.join()
        meta['finished_utc'] = utc()
        write(out / 'command.json', meta)
        write(out / 'worker-events.json', events)
        after = conditions()
        write(out / 'conditions-after.json', after)
    b = throttled(before)
    a = throttled(after)
    delta = {scope: {key: a[scope].get(key, 0) - b[scope].get(key, 0)
                      for key in ('nr_throttled', 'throttled_usec')}
             for scope in b}
    write(out / 'throttling-delta.json', delta)
    capture(root, out)
    if meta.get('identity_error'):
        raise ValueError(meta['identity_error'])
    if meta['exit_code']:
        raise ValueError(f'Benchmark command failed; all output retained: {out}')
    return meta


def records(out, metrics):
    saved_command = json.loads((out / 'command.json').read_text())
    if saved_command.get('exit_code') != 0:
        raise ValueError('Saved process failed; experiment invalid.')
    command = saved_command['argv']
    for option, expected in (('--warmupCount', '5'), ('--iterationCount', '15'), ('--iterationTime', '500'),
                             ('--launchCount', '1'), ('--affinity', str(MASK)), ('--outliers', 'DontRemove')):
        if command[command.index(option) + 1] != expected:
            raise ValueError(f'Unexpected launch setting: {option}')
    result = {}
    for p in sorted((out / 'bdn/results').glob('*-report-full-compressed.json')):
        for b in json.loads(p.read_text())['Benchmarks']:
            key = b['FullName']
            if key not in metrics or key in result:
                raise ValueError(f'Unexpected/duplicate metric {key}')
            raw = b['Measurements']
            actual = [m for m in raw if m['IterationMode'] == 'Workload' and m['IterationStage'] == 'Actual']
            warmup = [m for m in raw if m['IterationMode'] == 'Workload' and m['IterationStage'] == 'Warmup']
            values = b['Statistics']['OriginalValues']
            if len(actual) != 15 or len(warmup) != 5 or len(values) != 15 or b['Statistics']['N'] != 15:
                raise ValueError(f'Incomplete samples or unexpected outlier filtering: {key}')
            mean = b['Statistics']['Mean']
            if not math.isclose(mean, statistics.mean(values), rel_tol=1e-12):
                raise ValueError('BDN launch mean does not match all 15 result samples.')
            result[key] = {'mean_ns_per_document': mean, 'statistics': b['Statistics'],
                           'bytes_per_op': b['Memory']['BytesAllocatedPerOperation'],
                           'actual_raw': actual, 'warmup_raw': warmup,
                           'late5_over_early5': statistics.mean(values[-5:]) / statistics.mean(values[:5])}
    if set(result) != set(metrics):
        raise ValueError('Missing benchmark metrics.')
    workers = json.loads((out / 'actual-workers.json').read_text())
    if workers['launch_count'] != len(metrics):
        raise ValueError('Unexpected independent worker launch count.')
    for worker in workers['workers']:
        if sha(out / 'worker-binaries' / worker['file']) != worker['sha256']:
            raise ValueError('Actual launched worker fingerprint mismatch.')
    identity_path = out.parents[2] / 'baseline/bdn-aa-identity.json'
    if sha(identity_path) != identity_path.with_suffix('.sha256').read_text().strip():
        raise ValueError('Saved supplemental BDN identity checksum changed.')
    expected_identity = json.loads(identity_path.read_text())['library_harness_sha256']
    for worker in workers['workers']:
        directory = Path(worker['file']).parent
        for name, expected in expected_identity.items():
            if sha(out / 'worker-binaries' / directory / name) != expected:
                raise ValueError('Saved AA library/harness differs from frozen BDN identity.')
    return result


def analyze(protocol, evidence):
    pairs = []
    metric_ratios = {metric: [] for metric in AA_METRICS}
    metric_order = {metric: {'AB': [], 'BA': []} for metric in AA_METRICS}
    throttling = False
    for pair in protocol['aa']['pairs']:
        launches = {}
        for label in pair['order']:
            out = evidence / 'aa' / f"pair-{pair['pair']:02d}" / label
            launches[label] = records(out, AA_METRICS)
            delta = json.loads((out / 'throttling-delta.json').read_text())
            throttling |= any(value > 0 for scope in delta.values() for value in scope.values())
        row = {'pair': pair['pair'], 'order': pair['order'], 'metrics': {}}
        for metric in AA_METRICS:
            ratio = launches['B'][metric]['mean_ns_per_document'] / launches['A'][metric]['mean_ns_per_document']
            metric_ratios[metric].append(ratio)
            metric_order[metric][''.join(pair['order'])].append(ratio)
            row['metrics'][metric] = {'B_over_A': ratio, 'A': launches['A'][metric], 'B': launches['B'][metric]}
        pairs.append(row)
    summaries = {}
    for metric, ratios in metric_ratios.items():
        ci = interval(ratios)
        ci['AA_equivalent_within3percent'] = ci['lower95'] >= 0.97 and ci['upper95'] <= 1.03
        ci['order_stratum_geomean_ratios'] = {order: math.exp(statistics.mean(map(math.log, values)))
                                             for order, values in metric_order[metric].items()}
        summaries[metric] = ci
    passed = all(value['AA_equivalent_within3percent'] for value in summaries.values()) and not throttling
    return {'status': 'go' if passed else 'no-go', 'meaning': 'Feasibility only; four pairs do not establish lack of systematic bias.',
            'confirmed_cgroup_throttling': throttling, 'metrics': summaries, 'pairs': pairs,
            'note': 'Ratios are geometric means of paired independent-launch mean ratios; iteration samples are diagnostic, not independent inference observations.'}


def prepare(work, destination):
    if destination.exists():
        raise ValueError('Refusing to overwrite an existing preregistered protocol.')
    root = work / 'A'
    snapshot_values = snapshot(root, work / 'evidence' / 'baseline')
    metadata = json.loads((work / 'validation/corpus-metadata.log').read_text().splitlines()[-1])
    write(work / 'evidence/baseline/corpus-metadata.json', metadata)
    write(work / 'evidence/baseline/release-binaries-sha256.json', {str(p.relative_to(root)): sha(p) for p in sorted(root.glob('**/bin/Release/net10.0/*')) if p.is_file()})
    protocol = {
        'protocol_version': 1, 'registered_utc': utc(), 'seed': SEED,
        'baseline': 'Current safe A2 working tree plus identical new benchmark corpus, not unsafe pre-A2 code.',
        'source_manifest_sha256': sha(work / 'evidence/baseline/source-sha256.json'),
        'release_binary_manifest_sha256': sha(work / 'evidence/baseline/release-binaries-sha256.json'),
        'binary_identity': 'Check frozen root Release fingerprints before every arm. BDN rebuilds project references in a different ArtifactsPath, so root/worker DLL hashes need not agree. At the first Execute line before any actual sample, freeze BDN-specific library and harness SHA256 in supplemental immutable UTC+hash records; require library/harness equality at all 24 AA worker Executes. Generated-worker SHA256/source is pinned separately for every launch, not required to equal across rebuilds; exact metric sets and 5/15/500/1+affinity/outlier settings are validated. Any mismatch invalidates/stops the experiment; no selective replacement. Profiling has a separate build-context identity and is never part of timed inference.',
        'runtime_sha256': {path: value for path, value in snapshot_values.items() if path.startswith('src/')},
        'runner_sha256': sha(__file__), 'harness_sha256': snapshot_values['benchmarks/ZeroAlloc.Json.Benchmarks/EnumCorpusBenchmarks.cs'],
        'settings': {'warmup_count': 5, 'iteration_count': 15, 'iteration_time_ms': 500, 'launch_count': 1,
                     'outliers': 'DontRemove', 'logical_cpu': CPU, 'affinity_mask': MASK, 'smt_sibling': 28, 'orchestrator_cpu': 0},
        'launch_mean': 'BenchmarkDotNet Statistics.Mean of all 15 overhead-adjusted WorkloadResult samples; ns per JSON document. Raw WorkloadActual and Warmup retained. No process or iteration excluded for being noisy.',
        'inference': 'Natural log of each paired B/A launch-mean ratio; exponentiate mean ± t(n-1,.975)*sample_sd/sqrt(n). Unit=pair of independent benchmark worker processes, not the 15 iterations. Approximate normal log-ratios and independent pairs are assumptions; time/order/nonstationarity diagnostics remain material.',
        'aa': {'pairs': sequence(4), 'metrics': AA_METRICS, 'df': 3, 't_critical': T95[4],
               'metric_order': 'BDN canonical type/method order within each arm; recorded actual Execute order retained.',
               'labels': 'A and B are labels for the exact same frozen build. Each metric launches its own worker process.',
               'gate': 'All three 95% CIs wholly within [0.97,1.03], no failed setup/process/samples/fingerprints or confirmed cgroup throttling; feasibility only. Failure => no runtime optimization and no A/B; retain all runs, diagnose/profile A separately. Never add pairs until favorable.'},
        'conditional_ab': {'pairs': sequence(10), 'metrics': AB_METRICS, 'primary': CORPUS + 'MixedDocument',
                           'critical_guardrails': [m for m in AB_METRICS if m != CORPUS + 'MixedDocument'],
                           'df': 9, 't_critical': T95[10], 'success': 'Primary upper95 <0.95 and every guardrail upper95 <=1.03; correctness and warmed allocations cannot worsen. One candidate only after baseline profile and independent review. No new local path superiority claim is preregistered.'},
        'corpus': {'documents_per_invocation': 4992, 'weights': 'Uniform synthetic, not production-weighted: 13*64*6; exact ASCII name / ASCII-ignore-case name / quoted integer D2 (00..09 included), each contiguous or actually segmented inside every enum token; fixed xorshift32 shuffle. MixedDocument contains two enum fields plus int/decimal/bool/long.',
                   'content_order_layout_expectations_sha256': metadata['CorpusSha256'],
                   'coverage_sha256': metadata['CoverageSha256'], 'corpus_shuffle_seed': '0x5EED2026',
                   'setup': 'Independent JsonDocument + typed oracle per input after resetting every field; checks actual HasValueSequence, checksum and complete coverage; public content/order/layout/expectation and coverage hashes retained separately.'},
        'failure_policy': 'All attempts retained. Crash, setup failure, incomplete samples or changed fingerprints invalidate the experiment; no selective replacement. Noise remains. Host drift or order dependence limits inference; no adaptive extension. No host-global changes or other builds/tests while measurement lock is held.',
        'conditions': 'Read-only pre/post and 1-second loadavg, CPU12/28 counters/frequency, temperatures where exposed, CPU pressure/cgroup throttling; warmup/actual/result sequences plus worker start/end timestamps. No observation dropped on this basis.',
        'profiling': 'Separate baseline diagnostic run even if AA no-go. EventPipe CPU sampling attaches only after first WorkloadActual line, after setup/oracle and all warmups; requested 5 seconds in subsequent actual workload. Disassembly is separate from inference and profiling timings are never substituted. Missing profiler data is reported explicitly.'}
    write(destination, protocol)
    destination.with_suffix('.sha256').write_text(sha(destination) + '\n')
    write(work / 'protocol-registration.json', {'path': str(destination.resolve()), 'sha256': sha(destination), 'registered_utc': utc()})
    print(destination, sha(destination), flush=True)


def verify_saved_snapshot(work, protocol):
    if sha(__file__) != protocol['runner_sha256']:
        raise ValueError('Runner changed after protocol registration.')
    baseline = work / 'evidence/baseline'
    manifest = baseline / 'source-sha256.json'
    if sha(manifest) != protocol['source_manifest_sha256']:
        raise ValueError('Saved source manifest checksum changed.')
    for path, expected in json.loads(manifest.read_text()).items():
        file = baseline / 'source' / path
        file = file.with_name(file.name + '.txt')
        if sha(file) != expected:
            raise ValueError(f'Saved source bytes changed: {path}')
    if sha(baseline / 'release-binaries-sha256.json') != protocol['release_binary_manifest_sha256']:
        raise ValueError('Saved root Release manifest changed.')


def frozen(work, protocol):
    if sha(__file__) != protocol['runner_sha256']:
        raise ValueError('Runner changed after protocol registration.')
    source = json.loads((work / 'evidence/baseline/source-sha256.json').read_text())
    if sha(work / 'evidence/baseline/source-sha256.json') != protocol['source_manifest_sha256']:
        raise ValueError('Source manifest changed after registration.')
    actual = {str(p.relative_to(work / 'A')): sha(p) for p in source_files(work / 'A')}
    binary_manifest = work / 'evidence/baseline/release-binaries-sha256.json'
    if sha(binary_manifest) != protocol['release_binary_manifest_sha256']:
        raise ValueError('Frozen root Release manifest changed.')
    for path, expected in json.loads(binary_manifest.read_text()).items():
        if sha(work / 'A' / path) != expected:
            raise ValueError(f'Frozen root Release binary changed: {path}')
    if actual != source:
        raise ValueError('Frozen A source changed.')


def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument('action', choices=('prepare', 'aa', 'analyze', 'profile'))
    p.add_argument('--work', type=Path, required=True)
    p.add_argument('--protocol', type=Path, required=True)
    args = p.parse_args()
    work = args.work.resolve()
    if args.action == 'prepare':
        prepare(work, args.protocol)
        return
    protocol = json.loads(args.protocol.read_text())
    if sha(args.protocol) != args.protocol.with_suffix('.sha256').read_text().strip():
        raise ValueError('Protocol checksum mismatch.')
    if args.action == 'analyze':
        verify_saved_snapshot(work, protocol)
    else:
        frozen(work, protocol)
    if args.action in ('aa', 'profile'):
        os.sched_setaffinity(0, {0})
    if args.action == 'aa':
        validation = json.loads((work / 'validation/commands.json').read_text())
        if len(validation) != 7 or any(c.get('exit_code') != 0 for c in validation):
            raise ValueError('Complete successful validation required before timing.')
        for pair in protocol['aa']['pairs']:
            for label in pair['order']:
                frozen(work, protocol)
                target = work / 'evidence/aa' / f"pair-{pair['pair']:02d}" / label
                print(utc(), 'AA', pair['pair'], label, flush=True)
                execute(work / 'A', target, AA_METRICS)
                records(target, AA_METRICS)
        write(work / 'summary.json', analyze(protocol, work / 'evidence'))
    elif args.action == 'analyze':
        write(work / 'summary.json', analyze(protocol, work / 'evidence'))
    elif args.action == 'profile':
        execute(work / 'A', work / 'evidence/profile', [CORPUS + m for m in ('MixedDocument', 'Uniform13', 'Uniform64')], profile=True)


if __name__ == '__main__':
    main()
