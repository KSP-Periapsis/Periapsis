"""biomewaypoints.py <install-root> <biome-dump-dir> -- doc 14 SS7.22.4 absolute-orientation oracle.

Collects every distinct WAYPOINT (celestialName, name, latitude, longitude) in every .sfs/.mission under
<install-root>. A waypoint whose name contains an attribute name of that body's biome map (longest match wins)
is an expectation: the map must return that attribute at that lat/lon. Scores every (row-0 = south/north,
longitude offset in 0.5-degree steps) mapping and prints the score distribution with its denominator, then the
per-waypoint result under the best mapping. Prints counts and names only.
"""
import os, re, sys, glob
root, dump = sys.argv[1], sys.argv[2]
pts = set()
for f in glob.glob(os.path.join(root, '**', '*.sfs'), recursive=True) + glob.glob(os.path.join(root, '**', '*.mission'), recursive=True):
    t = open(f, encoding='utf-8', errors='replace').read()
    for m in re.finditer(r'WAYPOINT\s*\{(.*?)\}', t, re.S):
        g = {k: v.strip() for k, v in re.findall(r'\n\s*(\w+) = (.*)', m.group(1))}
        if 'latitude' in g: pts.add((g.get('celestialName'), g.get('name'), float(g['latitude']), float(g['longitude'])))
maps = {}
for n in os.listdir(dump):
    if n.endswith('.txt'):
        L = open(os.path.join(dump, n)).read().splitlines(); w, h = map(int, L[0].split())
        cols = {}
        for l in L[1:]:
            rgb, nm = l.split('\t'); cols.setdefault(tuple(map(int, rgb.split())), nm)
        maps[n.split('_')[0].lower()] = (w, h, cols, open(os.path.join(dump, n[:-4] + '.rgb'), 'rb').read())
exp = []
for body, name, lat, lon in sorted(pts, key=str):
    mp = maps.get((body or '').lower())
    if not mp: continue
    hits = sorted((a for a in mp[2].values() if a.lower() in (name or '').lower()), key=len, reverse=True)
    if hits: exp.append((body.lower(), name, lat, lon, hits[0]))
print(f'waypoints: {len(pts)} distinct; with a biome-name expectation: {len(exp)}')
def look(m, lat, lon, south, off):
    w, h, cols, px = m
    u = int(((lon + off) / 360.0 % 1.0) * w) % w
    fr = (lat + 90.0) / 180.0
    v = min(h - 1, int((fr if south else 1 - fr) * h))
    return cols[tuple(px[(v * w + u) * 3:(v * w + u) * 3 + 3])]
res = []
for south in (True, False):
    for k in range(720):
        off = k / 2
        res.append((sum(look(maps[b], la, lo, south, off) == e for b, _, la, lo, e in exp), south, off))
res.sort(reverse=True)
print('top mappings:', '; '.join(f'{s}/{len(exp)} row0={"south" if so else "north"} off={o}' for s, so, o in res[:12]))
import collections
print('score histogram:', sorted(collections.Counter(r[0] for r in res).items()))
_, so, off = res[0]
for b, n, la, lo, e in exp:
    print(f'  {b:7s} {n!r:45s} lat={la:9.4f} lon={lo:10.4f} expect={e!r:22s} got={look(maps[b], la, lo, so, off)!r}')
