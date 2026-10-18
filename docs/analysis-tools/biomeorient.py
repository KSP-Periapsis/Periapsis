"""biomeorient.py <install-root> <biome-dump-dir>  -- doc 14 SS7.22.4 orientation oracle.

Reads every VESSEL in every .sfs under <install-root> with sit = LANDED or SPLASHED, its lat/lon and ORBIT REF,
dedupes by (REF, lat, lon), and scores candidate (row direction, longitude offset) mappings of each biome map
(dumped by `assetprobe biomemaps <scriptId> <dir>`): a SPLASHED vessel must fall on a water-named attribute,
a LANDED one should not. Which REF is which body is not assumed: every (REF, map) pair is scored and the
denominators printed. Prints counts only.
"""
import os, re, sys, glob, collections
root, dump = sys.argv[1], sys.argv[2]
WATER = re.compile(r'Water|Sea|Bay|Shallows|Lake', re.I)

def vessels():
    seen = set()
    for f in glob.glob(os.path.join(root, '**', '*.sfs'), recursive=True):
        txt = open(f, encoding='utf-8', errors='replace').read()
        for m in re.finditer(r'\n(\t*)VESSEL\s*\n\1\{(.*?)\n\1\}', txt, re.S):
            body = m.group(2)
            sit = re.search(r'\n\t*sit = (\w+)', body); lat = re.search(r'\n\t*lat = ([-\d.Ee]+)', body)
            lon = re.search(r'\n\t*lon = ([-\d.Ee]+)', body); ref = re.search(r'ORBIT\s*\{[^}]*?\n\t*REF = (\d+)', body, re.S)
            if not (sit and lat and lon and ref) or sit.group(1) not in ('LANDED', 'SPLASHED'): continue
            k = (int(ref.group(1)), round(float(lat.group(1)), 4), round(float(lon.group(1)), 4), sit.group(1))
            if k not in seen: seen.add(k); yield k

def load(name):
    lines = open(os.path.join(dump, name + '.txt')).read().splitlines()
    w, h = map(int, lines[0].split())
    cols = {}
    for l in lines[1:]:
        rgb, nm = l.split('\t'); cols.setdefault(tuple(map(int, rgb.split())), nm)
    return w, h, cols, open(os.path.join(dump, name + '.rgb'), 'rb').read()

vs = list(vessels())
print('distinct landed/splashed vessels by REF:', collections.Counter((v[0], v[3]) for v in vs))
for name in sorted(n[:-4] for n in os.listdir(dump) if n.endswith('.txt')):
    w, h, cols, px = load(name)
    if not any(WATER.search(n) for n in cols.values()): continue
    for ref in sorted({v[0] for v in vs}):
        sub = [v for v in vs if v[0] == ref]
        if not any(v[3] == 'SPLASHED' for v in sub): continue
        best = []
        for south_first in (True, False):
            for off in range(0, 360, 1):
                ok = 0
                for _, lat, lon, sit in sub:
                    u = int(((lon + off) / 360.0 % 1.0) * w) % w
                    fr = (lat + 90.0) / 180.0
                    v = min(h - 1, int((fr if south_first else 1 - fr) * h))
                    p = (v * w + u) * 3
                    wet = bool(WATER.search(cols[tuple(px[p:p + 3])]))
                    ok += wet == (sit == 'SPLASHED')
                best.append((ok, south_first, off))
        best.sort(reverse=True)
        print(f'{name} REF={ref} n={len(sub)} top: ' + '; '.join(f'{o}/{len(sub)} row0={"south" if s else "north"} off={f}' for o, s, f in best[:6]))
