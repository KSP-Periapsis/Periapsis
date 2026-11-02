import sys, os, glob, collections, json
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from craftparse import parse, parts_of, getall, get1

ROOT = sys.argv[1]
files = sorted(glob.glob(os.path.join(ROOT, '**', '*.craft'), recursive=True))
DECOUP = {'ModuleDecouple', 'ModuleAnchoredDecoupler', 'ModuleProceduralFairing', 'ModuleServiceModule'}
ENGINE = {'ModuleEngines', 'ModuleEnginesFX', 'MultiModeEngine'}

def mods(part):
    return [c['name'] for c in part['children'] if c['name'] == 'MODULE' and False] or \
           [get1(c, 'name') for c in part['children'] if c['name'] == 'MODULE']

stats = collections.Counter()
root_pos = collections.Counter()
mismatch = []
depth_vals = collections.defaultdict(collections.Counter)
se_vals = collections.Counter()
se_by_mod = collections.defaultdict(collections.Counter)
anomalies = []
engine_ok = engine_tot = 0
istg_ok_dstg_root = 0
nfiles = 0
noncanon_dstg_edges = [0, 0]
for f in files:
    rel = os.path.relpath(f, ROOT)
    root = parse(f)
    P = parts_of(root)
    if not P:
        anomalies.append((rel, 'no PART')); continue
    nfiles += 1
    stats['files'] += 1
    stats['PART blocks'] += len(P)
    ids = [get1(p, 'part') for p in P]
    if len(set(ids)) != len(ids):
        anomalies.append((rel, 'duplicate part ids'))
    idx = {}
    for i, pid in enumerate(ids):
        idx.setdefault(pid, i)
    indeg = collections.Counter()
    kids = collections.defaultdict(list)
    for i, p in enumerate(P):
        for L in getall(p, 'link'):
            j = idx.get(L)
            if j is None:
                anomalies.append((rel, f'link to unknown {L}')); continue
            kids[i].append(j); indeg[j] += 1
    multi = [ids[j] for j in indeg if indeg[j] > 1]
    roots = [i for i in range(len(P)) if indeg[i] == 0]
    if multi: stats['files with multi-parent parts'] += 1; anomalies.append((rel, 'multi-parent ' + str(multi[:3])))
    stats[f'indeg0 count == 1'] += (len(roots) == 1)
    stats['files with exactly one indeg-0 part'] += (len(roots) == 1)
    # acyclic + reachability from unique root
    if len(roots) >= 1:
        r0 = roots[0] if len(roots) == 1 else None
        seen = {}; order = []
        st = [(roots[0], 0)] if roots else []
        while st:
            n, d = st.pop()
            if n in seen: continue
            seen[n] = d
            for c in kids[n]: st.append((c, d + 1))
        if len(seen) != len(P): anomalies.append((rel, f'{len(P)-len(seen)} parts unreachable from indeg-0 root'))
        else: stats['trees reach all parts from indeg-0 root'] += 1
    # first PART vs indeg-0 root
    if len(roots) == 1:
        if roots[0] == 0: stats['first PART is the unique link root'] += 1
        else:
            stats['first PART NOT the link root'] += 1
            root_pos[('pos', roots[0])] += 1
            rp = P[roots[0]]
            rmods = {get1(c, 'name') for c in rp['children'] if c['name'] == 'MODULE'}
            root_pos[('root_is_decoupler', bool(rmods & DECOUP))] += 1
            mismatch.append((rel, get1(P[0], 'partName'), get1(rp, 'partName'), roots[0], len(P)))
    # depth from unique root
    if len(roots) == 1:
        d0 = {}; st = [(roots[0], 0)]
        while st:
            n, d = st.pop()
            if n in d0: continue
            d0[n] = d
            for c in kids[n]: st.append((c, d + 1))
        maxd = max(d0.values())
        stats['max link depth (files)'] = max(stats.get('max link depth (files)', 0), maxd)
        # stored values by depth (using unique root)
        for i, p in enumerate(P):
            d = d0.get(i)
            if d is None: continue
            for key in ('istg', 'dstg', 'sidx', 'sqor', 'sepI', 'attm'):
                depth_vals[(key, min(d, 6))][int(get1(p, key, '999'))] += 1
            for c in p['children']:
                if c['name'] == 'MODULE':
                    se = get1(c, 'stagingEnabled', 'ABSENT')
                    se_vals[se] += 1
                    se_by_mod[get1(c, 'name')][se] += 1
        # direction check: engines vs nearest decoupler ancestor
        par = {}
        for n, ch in kids.items():
            for c in ch: par[c] = n
        for i, p in enumerate(P):
            if not any(get1(c, 'name') in ENGINE for c in p['children'] if c['name'] == 'MODULE'): continue
            a = par.get(i)
            while a is not None and not any(get1(c, 'name') in DECOUP for c in P[a]['children'] if c['name'] == 'MODULE'):
                a = par.get(a)
            if a is None: continue
            engine_tot += 1
            if int(get1(p, 'istg', '-9')) >= int(get1(P[a], 'istg', '-9')): engine_ok += 1
        # dstg edge rule with root-first-PART base
        for n, ch in kids.items():
            for c in ch:
                ip = any(get1(x, 'name') in DECOUP for x in P[n]['children'] if x['name']=='MODULE')
                ic = any(get1(x, 'name') in DECOUP for x in P[c]['children'] if x['name']=='MODULE')
                delta = int(get1(P[c], 'dstg')) - int(get1(P[n], 'dstg'))
                noncanon_dstg_edges[0] += 1
                noncanon_dstg_edges[1] += (delta == (ip + ic))

print('FILES', nfiles, 'of', len(files))
for k, v in sorted(stats.items(), key=lambda x: str(x[0])): print('STAT', k, v)
print('ROOT_POS', dict(root_pos))
print('MISMATCH_COUNT', len(mismatch))
for m in mismatch[:40]: print('MIS', m)
print('ANOMALIES', len(anomalies))
for a in anomalies[:30]: print('ANOM', a)
print('STAGINGENABLED', dict(se_vals))
print('SE_BY_MOD top', sorted(((m, dict(c)) for m, c in se_by_mod.items()), key=lambda x: -sum(x[1].values()))[:25])
print('ENGINE_DIR', engine_ok, '/', engine_tot)
print('DSTG_EDGE_DELTA', noncanon_dstg_edges)
for key in ('istg','dstg','sidx','sqor','sepI','attm'):
    for d in range(0, 7):
        c = depth_vals.get((key, d))
        if c: print('DEPTH', key, 'd' + ('>=6' if d == 6 else str(d)), 'n=%d' % sum(c.values()), 'vals', sorted(c.items())[:14])
