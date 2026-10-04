# Instrument for doc 14 SS7.14.6 (plan 066): terrain-height samples from save files the user recorded
# while playing the reference install. Every surface VESSEL carries lat, lon, alt (metres above sea level)
# and hgt (metres above terrain); terrain = alt - hgt. A behavioural observation (doc 11): it measures what
# the running game stored, not how it computed it. Saves whose folder names a mod are reported separately.
#   python analysis-tools/sfsterrain.py <install-root> [radius_deg]
import os, re, sys, math

root = sys.argv[1]
radius = float(sys.argv[2]) if len(sys.argv) > 2 else 0.25
SITES = {"spacecentre": (-0.0969, -74.6004), "island": (-1.5409, -71.9099)}  # doc 17 SS3.2

def vessels(text):
    # Top-level VESSEL blocks: tracked by brace depth on lines.
    lines = text.splitlines()
    i = 0
    while i < len(lines):
        if lines[i].strip() == "VESSEL":
            depth = 0; j = i + 1; block = []
            while j < len(lines):
                s = lines[j].strip()
                if s == "{": depth += 1
                elif s == "}":
                    depth -= 1
                    if depth == 0: break
                elif depth == 1: block.append(s)
                j += 1
            kv = {}
            for s in block:
                if " = " in s:
                    k, v = s.split(" = ", 1)
                    kv.setdefault(k, v)
            yield kv
            i = j
        i += 1

rows = []
seen = set()
for dp, _, fs in os.walk(os.path.join(root, "saves")):
    for f in fs:
        if not f.endswith(".sfs"): continue
        p = os.path.join(dp, f)
        try: text = open(p, encoding="utf-8", errors="replace").read()
        except OSError: continue
        for v in vessels(text):
            if v.get("sit") not in ("LANDED", "PRELAUNCH", "SPLASHED"): continue
            try: lat, lon, alt, hgt = (float(v[k]) for k in ("lat", "lon", "alt", "hgt"))
            except (KeyError, ValueError): continue
            for site, (slat, slon) in SITES.items():
                if abs(lat - slat) <= radius and abs(lon - slon) <= radius:
                    key = (round(lat, 6), round(lon, 6), round(alt, 2), round(hgt, 2))
                    if key in seen: continue
                    seen.add(key)
                    save = os.path.relpath(dp, os.path.join(root, "saves")).split(os.sep)[0]
                    rows.append((site, save, v.get("sit"), lat, lon, alt, hgt, alt - hgt, v.get("landedAt", ""), v.get("name", "")))

print(f"distinct surface samples within {radius} deg of a site: {len(rows)}")
for site in SITES:
    rs = sorted([r for r in rows if r[0] == site], key=lambda r: (r[3], r[4]))
    print(f"\n== {site}: {len(rs)} samples (saves: {sorted(set(r[1] for r in rs))})")
    print(f"{'save':<22}{'sit':<10}{'lat':>12}{'lon':>13}{'alt':>10}{'hgt':>9}{'terrain':>10}  landedAt / name")
    for r in rs:
        print(f"{r[1][:21]:<22}{r[2]:<10}{r[3]:>12.6f}{r[4]:>13.6f}{r[5]:>10.2f}{r[6]:>9.2f}{r[7]:>10.2f}  {r[8]} / {r[9]}")
