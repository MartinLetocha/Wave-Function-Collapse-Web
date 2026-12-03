"""Summarise the frozen recovery and boundary studies without pooling timing repeats as seeds."""
import csv
import json
import statistics as stats
import sys
from collections import defaultdict
from pathlib import Path

directory = Path(sys.argv[1] if len(sys.argv) > 1 else 'docs/experiments')

def read(name):
    with (directory / name).open(encoding='utf-8-sig', newline='') as stream:
        return list(csv.DictReader(stream))

def write(name, rows):
    with (directory / name).open('w', encoding='utf-8', newline='') as stream:
        writer = csv.DictWriter(stream, fieldnames=list(rows[0]))
        writer.writeheader()
        writer.writerows(rows)

def percentile(values, proportion):
    values = sorted(values)
    if not values: return None
    index = (len(values)-1)*proportion
    low = int(index)
    return values[low] + (values[min(low+1, len(values)-1)]-values[low])*(index-low)

recovery = read('recovery-results.csv')
boundary = read('boundary-results.csv')
assert len(recovery) == 810 and len(boundary) == 1620
stable = ['complete','cached_tiles','attempts','contradictions','backtracks','failed_chunks',
          'internal_edges','internal_violations','boundary_edges','boundary_violations','output_hash']
groups = defaultdict(list)
for row in recovery: groups[(row['fixture'], row['recovery'], int(row['backtrack_limit']))].append(row)
recovery_summary = []
pair_results = defaultdict(dict)
for (fixture, policy, budget), rows in sorted(groups.items()):
    by_seed = defaultdict(list)
    for row in rows: by_seed[row['seed']].append(row)
    assert len(by_seed) == 30
    for seed, repeats in by_seed.items():
        assert sorted(int(r['repeat']) for r in repeats) == [1,2,3]
        if not any(r['timed_out'] == 'True' for r in repeats):
            assert all(all(r[k] == repeats[0][k] for k in stable) for r in repeats), (fixture,policy,seed)
        pair_results[(fixture,seed)][(policy,budget)] = all(r['complete']=='True' for r in repeats)
    first = [next(r for r in repeat if r['repeat']=='1') for repeat in by_seed.values()]
    success = [repeat for repeat in by_seed.values() if all(r['complete']=='True' for r in repeat)]
    times = [stats.median(float(r['milliseconds']) for r in repeat) for repeat in success]
    allocated = [stats.median(int(r['allocated_bytes']) for r in repeat) for repeat in success]
    recovery_summary.append(dict(fixture=fixture,recovery=policy,backtrack_limit=budget,seeds=30,repetitions=3,
        complete_seeds=len(success),successful_executions=sum(r['complete']=='True' for r in rows),
        timed_out_executions=sum(r['timed_out']=='True' for r in rows),
        seeds_with_backtracks=sum(int(r['backtracks'])>0 for r in first),
        completed_with_backtracks=sum(int(r['backtracks'])>0 and r['complete']=='True' for r in first),
        median_attempts=stats.median(int(r['attempts']) for r in first),
        median_backtracks=stats.median(int(r['backtracks']) for r in first),
        median_ms=stats.median(times) if times else None,p95_ms=percentile(times,.95),
        median_allocated_bytes=stats.median(allocated) if allocated else None))
write('recovery-summary.csv', recovery_summary)

groups = defaultdict(list)
for row in boundary: groups[(row['fixture'],row['mode'],int(row['size']),row['route'])].append(row)
boundary_summary = []
for (fixture,mode,size,route), rows in sorted(groups.items()):
    assert len(rows)==30
    for row in rows:
        requests=json.loads(row['route_json'])
        assert len(requests)==(size//20)**2 and len({(p['X'],p['Y']) for p in requests})==len(requests)
        if route=='origin-last': assert requests[-1]=={'X':0,'Y':0}
        if row['complete']=='True':
            assert int(row['cached_tiles'])==size*size
            assert int(row['boundary_edges'])==2*size*(size//20-1)
            assert int(row['internal_edges'])+int(row['boundary_edges'])==2*size*(size-1)
        # Requests continue after ordinary failures; eight attempts at each distinct chunk at most.
        if row['timed_out']=='False': assert int(row['attempts']) >= (size//20)**2
    times=[float(r['milliseconds']) for r in rows if r['complete']=='True']
    boundary_summary.append(dict(fixture=fixture,mode=mode,size=size,route=route,runs=30,
        completed=sum(r['complete']=='True' for r in rows),timeouts=sum(r['timed_out']=='True' for r in rows),
        boundary_edges=sum(int(r['boundary_edges']) for r in rows),boundary_violations=sum(int(r['boundary_violations']) for r in rows),
        internal_violations=sum(int(r['internal_violations']) for r in rows),
        changed_published_tiles=sum(int(r['changed_published_tiles']) for r in rows),
        median_ms=stats.median(times) if times else None))
write('boundary-summary.csv', boundary_summary)
undirected = {(r['fixture'],r['seed'],r['size'],r['route']):r for r in boundary if r['mode']=='TileByTile'}
equivalent = [r for key,r in undirected.items() if key[0]=='Coast']
assert len(equivalent)==180
assert all(r['output_hash']==undirected[('River',r['seed'],r['size'],r['route'])]['output_hash'] for r in equivalent)
facts = dict(recovery_executions=len(recovery),recovery_seeded_problems=len(pair_results),
    recovery_timeouts=sum(r['timed_out']=='True' for r in recovery),
    recovery_invalid_edges=sum(int(r['internal_violations'])+int(r['boundary_violations']) for r in recovery),
    recovery=recovery_summary,
    boundary_executions=len(boundary),boundary_completed=sum(r['complete']=='True' for r in boundary),
    identical_undirected_coast_river_world_pairs=len(equivalent),
    boundary_timeouts=sum(r['timed_out']=='True' for r in boundary),
    boundary_edges_checked=sum(int(r['boundary_edges']) for r in boundary),
    boundary_violations=sum(int(r['boundary_violations']) for r in boundary),
    internal_edges_checked=sum(int(r['internal_edges']) for r in boundary),
    internal_violations=sum(int(r['internal_violations']) for r in boundary),
    published_tile_checks=sum(int(r['preserved_tile_checks']) for r in boundary),
    changed_published_tiles=sum(int(r['changed_published_tiles']) for r in boundary),
    incomplete_groups=[r for r in boundary_summary if r['completed']<30],
    paired_recovery={str(budget):dict(
        backtracking_only=sum(p[('Backtracking',budget)] and not p[('Restart',0)] for p in pair_results.values()),
        restart_only=sum(p[('Restart',0)] and not p[('Backtracking',budget)] for p in pair_results.values()),
        both=sum(p[('Restart',0)] and p[('Backtracking',budget)] for p in pair_results.values())) for budget in (10,100)})
(directory/'extended-findings.json').write_text(json.dumps(facts,indent=2)+'\n',encoding='utf-8')
print(json.dumps(facts,indent=2))
