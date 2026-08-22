"""dragcubecensus.py -- exhaustive text census of install-root `PartDatabase.cfg` drag-cube
lines, for 09-simulation-core.md SS1.5.

Stage 1 of the drag-cube layout investigation: establish the true denominator and the
*internal* structural invariants of a `cube =` line before any external oracle is brought in.

Two things are tested here, both purely from the shipped text:

  1. Field arity. 09 SS1.5 published "787 / 787 cube = lines have exactly 24 numerics after the
     variant label". Re-derived here against the whole file rather than trusted.

  2. The opposite-face area invariant. The published [P] layout is
     six faces x (area, Cd, depth), then centre (x,y,z), then size (x,y,z). If that grouping is
     right AND the six faces are ordered as three opposite pairs, then the *projected area* of
     two opposite faces of the same convex hull must be identical -- looking down +X and down -X
     sweeps the same silhouette. So fields 0 and 3, 6 and 9, 12 and 15 must be equal.
     This is a falsifiable prediction of the grouping that random or differently-grouped data
     would not satisfy, and it is checkable with no knowledge of the part's geometry at all.
     A competing "6 areas, then 6 Cd, then 6 depth" grouping predicts nothing of the kind.

Also emits the variant-label vocabulary and the per-part variant-count distribution, since
assuming one cube per part would silently corrupt every later count.

Never hardcodes an install path -- takes the reference-install root as its one argument.

Usage:
    python3 dragcubecensus.py <path-to-install-root> [--tsv out.tsv]
"""
import os
import re
import sys
from collections import Counter, defaultdict


CUBE_RE = re.compile(r"^\s*cube\s*=\s*(.*)$")


def parse_cubes(path):
    """Yield (part_url, label, [floats], raw_line, lineno).

    Deliberately a flat scan keyed on the `url =` line rather than a full container parse:
    01-config-container-format.md already covers the container, and a flat scan cannot be
    fooled into agreeing with the container reader about a structure neither has.
    """
    out = []
    url = None
    with open(path, "r", encoding="utf-8", errors="replace") as fh:
        for lineno, line in enumerate(fh, 1):
            s = line.strip()
            if s.startswith("url"):
                m = re.match(r"^url\s*=\s*(\S+)", s)
                if m:
                    url = m.group(1)
                continue
            m = CUBE_RE.match(line)
            if not m:
                continue
            body = m.group(1).strip()
            parts = [p.strip() for p in body.split(",")]
            label = parts[0]
            nums = []
            bad = []
            for tok in parts[1:]:
                if tok == "":
                    continue
                try:
                    nums.append(float(tok))
                except ValueError:
                    bad.append(tok)
            out.append((url, label, nums, bad, s, lineno))
    return out


def near(a, b, rel=1e-4):
    if a == b:
        return True
    scale = max(abs(a), abs(b), 1e-12)
    return abs(a - b) / scale <= rel


def main(argv):
    if len(argv) < 2:
        print(__doc__)
        return 2
    root = argv[1]
    tsv = None
    if "--tsv" in argv:
        tsv = argv[argv.index("--tsv") + 1]

    db = os.path.join(root, "PartDatabase.cfg")
    if not os.path.isfile(db):
        # tolerate being handed GameData or a subdirectory
        cand = os.path.join(os.path.dirname(root.rstrip("/\\")), "PartDatabase.cfg")
        if os.path.isfile(cand):
            db = cand
        else:
            print(f"PartDatabase.cfg not found under {root}", file=sys.stderr)
            return 1

    rows = parse_cubes(db)
    print(f"file                     : {db}")
    print(f"cube = lines             : {len(rows)}")

    arity = Counter(len(r[2]) for r in rows)
    print(f"numeric-field arity      : {dict(sorted(arity.items()))}")
    nonnum = [r for r in rows if r[3]]
    print(f"lines with non-numeric   : {len(nonnum)} of {len(rows)}")
    for r in nonnum[:5]:
        print(f"   line {r[5]}: unparsed {r[3]}")

    labels = Counter(r[1] for r in rows)
    print(f"distinct variant labels  : {len(labels)}")
    for lab, n in labels.most_common():
        print(f"   {lab:<24} {n}")

    per_part = defaultdict(list)
    for r in rows:
        per_part[r[0]].append(r[1])
    percount = Counter(len(v) for v in per_part.values())
    print(f"PART entries with a cube : {len(per_part)}")
    print(f"cubes per part           : {dict(sorted(percount.items()))}")
    labelsets = Counter(",".join(v) for v in per_part.values())
    print("label-set combinations   :")
    for combo, n in labelsets.most_common():
        print(f"   {n:>5}  {combo}")

    # ---- invariant 1: opposite-face projected areas must match -----------------------
    ok = bad = 0
    worst = []
    for url, label, nums, _b, raw, lineno in rows:
        if len(nums) != 24:
            continue
        pairs = [(0, 3), (6, 9), (12, 15)]
        allok = True
        for i, j in pairs:
            if not near(nums[i], nums[j], 1e-3):
                allok = False
                worst.append((abs(nums[i] - nums[j]) / max(abs(nums[i]), abs(nums[j]), 1e-12),
                              url, label, i, nums[i], nums[j]))
        if allok:
            ok += 1
        else:
            bad += 1
    print()
    print("INVARIANT A -- fields (0,3) (6,9) (12,15) equal within 0.1% "
          "[predicted by 6 x (area,Cd,depth) with faces in opposite pairs]")
    print(f"   holds  : {ok} of {ok + bad}")
    print(f"   fails  : {bad} of {ok + bad}")
    for w in sorted(worst, reverse=True)[:10]:
        print(f"      {w[0]*100:8.3f}%  {w[1]} [{w[2]}] f{w[3]}: {w[4]} vs {w[5]}")

    # ---- competing grouping: [6 areas][6 Cd][6 depth] --------------------------------
    # Under that reading fields 6..11 are the six Cd values. A Cd above ~2 is not a drag
    # coefficient for a convex hull face; count how often that reading is impossible.
    impossible = 0
    for _u, _l, nums, _b, _r, _n in rows:
        if len(nums) != 24:
            continue
        if any(nums[k] > 2.0 for k in range(6, 12)):
            impossible += 1
    print()
    print("INVARIANT B -- competing [6 area][6 Cd][6 depth] grouping requires fields 6..11 to be")
    print("               drag coefficients, i.e. <= ~2 for a convex face")
    print(f"   lines where that reading yields a value > 2.0 : {impossible} of {len(rows)}")

    # ---- range statistics per field slot --------------------------------------------
    print()
    print("per-slot range over all 24-field lines (slot: min .. max, mean)")
    n24 = [r[2] for r in rows if len(r[2]) == 24]
    for k in range(24):
        col = [v[k] for v in n24]
        role = ("area" if k % 3 == 0 else "Cd" if k % 3 == 1 else "depth") if k < 18 else \
               ("centre" if k < 21 else "size")
        print(f"   [{k:2d}] {role:<7} {min(col):12.5g} .. {max(col):12.5g}   mean {sum(col)/len(col):10.5g}")

    # Cd slots bounded to [0,1]?
    cds = [v[k] for v in n24 for k in (1, 4, 7, 10, 13, 16)]
    inside = sum(1 for c in cds if 0.0 <= c <= 1.0)
    print()
    print(f"INVARIANT C -- slots 1,4,7,10,13,16 (hypothesised Cd) inside [0,1]: "
          f"{inside} of {len(cds)} ({100.0*inside/len(cds):.2f}%)")
    areas = [v[k] for v in n24 for k in (0, 3, 6, 9, 12, 15)]
    print(f"             slots 0,3,6,9,12,15 (hypothesised area)  >= 0    : "
          f"{sum(1 for a in areas if a >= 0)} of {len(areas)}")
    sizes = [v[k] for v in n24 for k in (21, 22, 23)]
    print(f"             slots 21,22,23 (hypothesised size)       >  0    : "
          f"{sum(1 for a in sizes if a > 0)} of {len(sizes)}")

    if tsv:
        with open(tsv, "w", encoding="utf-8") as fh:
            fh.write("url\tlabel\t" + "\t".join(f"f{k}" for k in range(24)) + "\n")
            for url, label, nums, _b, _r, _n in rows:
                if len(nums) != 24:
                    continue
                fh.write(f"{url}\t{label}\t" + "\t".join(repr(v) for v in nums) + "\n")
        print(f"\nwrote {tsv}")
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv))
