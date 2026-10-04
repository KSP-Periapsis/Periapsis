"""dragcubegeom.py -- cross-reference install-root `PartDatabase.cfg` drag-cube fields against
the composed mesh bounding box of the part's own `.mu` model, for 09-simulation-core.md SS1.5.

THE ORACLE. 09 SS1.5 published, at [P], that a 24-field `cube =` payload is
six faces x (area, Cd, depth), then centre (x,y,z), then size (x,y,z) -- untested. The last six
fields make a claim about real geometry, and this project already has the geometry
independently: `muprobe bbox` composes every mesh vertex into the part frame straight out of
the `.mu` bytes (doc 02 SS8.2 positions, SS8.9.1 parenting, doc 18 SS10.8 root-translation rule)
and reports the axis-aligned bounds. Neither side knows anything about the other, so agreement
between them is a real falsification test and not a restatement.

Pipeline:
  PartDatabase.cfg `url` -> part .cfg + part name -> MODEL{model=} / mesh= -> .mu -> bbox row
  then compare fields 18..20 with the bbox centre and 21..23 with the bbox extent.

Tolerance is relative and stated per run. `PartDatabase.cfg` stores 4 significant figures
(`1.25`, `0.6694`, `11.33`), so anything tighter than ~0.1% relative is testing the printer,
not the layout; 1% is used as the headline bar and the distribution is printed so the reader
can pick a different one.

Never hardcodes an install path.

Usage:
    dotnet run -c Release --project analysis-tools/muprobe -- <GameData> bbox "*" > bbox.tsv
    python3 dragcubegeom.py <path-to-install-root> bbox.tsv [--dump N]
"""
import os
import re
import sys
from collections import Counter, defaultdict


# ---------------------------------------------------------------------------------------
# minimal config container reader, per 01-config-container-format.md: nesting is by brace
# balance alone, braces are tokens not lines, indentation is not structure.
# ---------------------------------------------------------------------------------------
def strip_comment(line):
    i = line.find("//")
    return line if i < 0 else line[:i]


class Node:
    __slots__ = ("name", "pairs", "kids")

    def __init__(self, name):
        self.name = name
        self.pairs = []          # (key, value) in file order, duplicates preserved
        self.kids = []

    def get(self, key, default=None):
        for k, v in self.pairs:
            if k == key:
                return v
        return default

    def all_kids(self, name):
        return [k for k in self.kids if k.name == name]


def parse_cfg(path):
    root = Node("")
    stack = [root]
    pending = None
    try:
        text = open(path, "r", encoding="utf-8-sig", errors="replace").read()
    except OSError:
        return None
    for raw in text.splitlines():
        s = strip_comment(raw)
        # walk the line character-wise so that "} }" and "NODE {" on one line both work
        buf = ""
        for ch in s:
            if ch == "{":
                nm = (pending if pending is not None else buf).strip()
                pending = None
                n = Node(nm)
                stack[-1].kids.append(n)
                stack.append(n)
                buf = ""
            elif ch == "}":
                tok = buf.strip()
                if tok:
                    _assign(stack[-1], tok)
                buf = ""
                if len(stack) > 1:
                    stack.pop()
            else:
                buf += ch
        tok = buf.strip()
        if tok:
            if "=" in tok:
                _assign(stack[-1], tok)
                pending = None
            else:
                pending = tok
    return root


def _assign(node, tok):
    if "=" not in tok:
        return
    k, v = tok.split("=", 1)
    node.pairs.append((k.strip(), v.strip()))


# ---------------------------------------------------------------------------------------
def parse_cubes(db):
    out = []
    url = None
    for line in open(db, "r", encoding="utf-8", errors="replace"):
        s = line.strip()
        m = re.match(r"^url\s*=\s*(\S+)", s)
        if m:
            url = m.group(1)
            continue
        m = re.match(r"^cube\s*=\s*(.*)$", s)
        if not m:
            continue
        fields = [p.strip() for p in m.group(1).split(",")]
        label = fields[0]
        try:
            nums = [float(x) for x in fields[1:] if x != ""]
        except ValueError:
            continue
        if len(nums) == 24:
            out.append((url, label, nums))
    return out


def vec3(s, default=(0.0, 0.0, 0.0)):
    if not s:
        return default
    parts = [p for p in re.split(r"[,\s]+", s.strip()) if p]
    try:
        v = [float(p) for p in parts]
    except ValueError:
        return default
    if len(v) == 1:
        return (v[0], v[0], v[0])
    if len(v) >= 3:
        return (v[0], v[1], v[2])
    return default


def find_part(gamedata, url):
    """url = <dirs...>/<cfg stem>/<part name>. Return (Node, cfg_dir) or (None, None)."""
    bits = url.split("/")
    if len(bits) < 2:
        return None, None
    part_name = bits[-1]
    cfg_rel = "/".join(bits[:-1]) + ".cfg"
    cfg_path = os.path.join(gamedata, cfg_rel.replace("/", os.sep))
    if not os.path.isfile(cfg_path):
        return None, None
    root = parse_cfg(cfg_path)
    if root is None:
        return None, None
    for n in root.kids:
        if n.name in ("PART", "PROP", "INTERNAL") and n.get("name") == part_name:
            return n, os.path.dirname(cfg_path)
    for n in root.kids:
        if n.get("name") == part_name:
            return n, os.path.dirname(cfg_path)
    return None, None


def models_of(part, cfg_dir, gamedata):
    """Return list of (mu_relpath_lowercase, position, scale) for the part's model refs."""
    out = []
    for m in part.all_kids("MODEL"):
        ref = m.get("model")
        if not ref:
            continue
        rel = ref.strip().replace("\\", "/")
        cand = [rel, rel + ".mu"]
        got = None
        for c in cand:
            p = os.path.join(gamedata, c.replace("/", os.sep))
            if os.path.isfile(p):
                got = c if c.lower().endswith(".mu") else c + ".mu"
                got = c
                break
        if got is None:
            continue
        out.append((got.lower(), vec3(m.get("position")), vec3(m.get("scale"), (1.0, 1.0, 1.0))))
    if out:
        return out
    # doc 18 SS10.2: the older top-level `mesh =` key, relative to the part's own directory,
    # and the extension may be missing.
    ref = part.get("mesh")
    if ref:
        base = os.path.relpath(cfg_dir, gamedata).replace(os.sep, "/")
        for c in (ref, ref + ".mu"):
            p = os.path.join(cfg_dir, c)
            if os.path.isfile(p):
                out.append((f"{base}/{c}".lower(), (0.0, 0.0, 0.0), (1.0, 1.0, 1.0)))
                break
    return out


def load_bbox(tsv):
    """path -> dict of the two boxes."""
    out = {}
    for line in open(tsv, "r", encoding="utf-8"):
        if line.startswith("#"):
            continue
        f = line.rstrip("\n").split("\t")
        if len(f) < 20:
            continue
        rec = {"exact": f[3] == "yes", "objects": int(f[2])}
        for tag, off in (("all", 8), ("rend", 14), ("loc", 20)):
            try:
                rec[tag] = [float(f[off + k]) for k in range(6)]
            except (ValueError, IndexError):
                rec[tag] = None
        rec["rootTrivial"] = len(f) > 26 and f[26] == "1"
        try:
            rec["centroid"] = [float(f[27 + k]) for k in range(3)]
        except (ValueError, IndexError):
            rec["centroid"] = None
        out[f[0].lower()] = rec
    return out


def combine(boxes):
    """union of a list of [minx,miny,minz,maxx,maxy,maxz]"""
    lo = [min(b[i] for b in boxes) for i in range(3)]
    hi = [max(b[3 + i] for b in boxes) for i in range(3)]
    return lo + hi


def main(argv):
    if len(argv) < 3:
        print(__doc__)
        return 2
    root = argv[1]
    tsv = argv[2]
    dump = int(argv[argv.index("--dump") + 1]) if "--dump" in argv else 0
    gamedata = os.path.join(root, "GameData")
    if not os.path.isdir(gamedata):
        gamedata = root
    db = os.path.join(root, "PartDatabase.cfg")
    if not os.path.isfile(db):
        print(f"PartDatabase.cfg not found under {root}", file=sys.stderr)
        return 1

    cubes = parse_cubes(db)
    boxes = load_bbox(tsv)
    print(f"cube lines (24 fields)   : {len(cubes)}")
    print(f"bbox rows                : {len(boxes)}")

    by_url = defaultdict(list)
    for url, label, nums in cubes:
        by_url[url].append((label, nums))

    # ---- resolution ------------------------------------------------------------------
    resolved = {}
    stats = Counter()
    for url in by_url:
        part, cfg_dir = find_part(gamedata, url)
        if part is None:
            stats["no part cfg / node"] += 1
            continue
        mods = models_of(part, cfg_dir, gamedata)
        if not mods:
            stats["no model reference resolved"] += 1
            continue
        stats[f"models per part = {len(mods)}"] += 1
        rows = [boxes.get(mu) for mu, _p, _s in mods]
        if any(r is None for r in rows):
            stats["model not in bbox dump"] += 1
            continue
        resolved[url] = (part, mods, rows)
    print(f"parts with cubes         : {len(by_url)}")
    print(f"parts resolved to bbox   : {len(resolved)}")
    for k, v in sorted(stats.items()):
        print(f"   {k:<32} {v}")

    rescale = Counter()
    for url, (part, _m, _r) in resolved.items():
        rescale[part.get("rescaleFactor", "<absent>")] += 1
    print("rescaleFactor values     :")
    for k, v in rescale.most_common(10):
        print(f"   {k:<12} {v}")

    # ---- the test ---------------------------------------------------------------------
    def placed_box(part, mods, rows, which, rf_default):
        """Union of the part's models' boxes, each placed by its own MODEL position/scale,
        the whole then multiplied by rescaleFactor. MODEL placement is plain cfg data (01),
        so folding it in adds no new hypothesis about the cube layout.

        rf_default is what an ABSENT rescaleFactor key is taken to mean; None means
        rescaleFactor is not applied at all."""
        bs = []
        for (mu, pos, sc), r in zip(mods, rows):
            b = r[which]
            if b is None:
                return None
            lo = [b[i] * sc[i] + pos[i] for i in range(3)]
            hi = [b[3 + i] * sc[i] + pos[i] for i in range(3)]
            bs.append([min(lo[i], hi[i]) for i in range(3)] + [max(lo[i], hi[i]) for i in range(3)])
        bb = combine(bs)
        rf = 1.0
        if rf_default is not None:
            try:
                rf = float(part.get("rescaleFactor", str(rf_default)))
            except ValueError:
                rf = 1.0
        s = [(bb[3 + i] - bb[i]) * rf for i in range(3)]
        ctr = [(bb[3 + i] + bb[i]) * 0.5 * rf for i in range(3)]
        return s, ctr

    def errors(s, ctr, nums):
        se = max(abs(s[i] - nums[21 + i]) / max(abs(nums[21 + i]), 1e-9) for i in range(3))
        # centre error is normalised by the part's own size, not by the centre value: a centre
        # component near zero would otherwise make any absolute error look infinite.
        ce = max(abs(ctr[i] - nums[18 + i]) / max(abs(nums[21 + i]), 1e-9) for i in range(3))
        return se, ce

    def modules(part):
        return [m.get("name", "") for m in part.all_kids("MODULE")]

    # Modules that make the shipped mesh a poor stand-in for whatever geometry the cube was
    # captured from, each for a reason visible in the residual list rather than assumed:
    #   ModulePartVariants     -- a variant can add or remove whole MODELs
    #   ModuleProceduralFairing-- the shipped mesh carries template panels the base cube omits
    #   ModuleAnimateGeneric / ModuleDeployable* / ModuleAnimateHeat / FXModuleAnimate*
    #                          -- the mesh is in one authored pose out of several
    POSE_MODULES = ("ModulePartVariants", "ModuleProceduralFairing", "ModuleAnimateGeneric",
                    "ModuleDeployableSolarPanel", "ModuleDeployableRadiator",
                    "ModuleDeployableAntenna", "ModuleAnimateHeat", "ModuleAnimationGroup",
                    "ModuleLight", "ModuleColorChanger")

    def has_pose_module(part):
        ms = modules(part)
        return any(any(m.startswith(p) for p in POSE_MODULES) for m in ms) \
            or any(m.startswith("FXModuleAnimate") for m in ms)

    def score(which, rf_default, tol, cohort, pick, report=None):
        """cohort: 'single' = parts with exactly one cube variant (no animated states, so the
        authored mesh pose is unambiguous); 'clean' = 'single' and carrying none of the modules
        that change which geometry is present; 'all' = every resolved part.
        pick: 'first' = the first-listed variant; 'best' = whichever variant fits best."""
        ok_size = ok_ctr = ok_both = n = 0
        rel = []
        for url, (part, mods, rows) in resolved.items():
            variants = by_url[url]
            if cohort in ("single", "clean") and len(variants) != 1:
                continue
            if cohort == "clean" and has_pose_module(part):
                continue
            pb = placed_box(part, mods, rows, which, rf_default)
            if pb is None:
                continue
            s, ctr = pb
            cands = [variants[0]] if pick == "first" else variants
            best_e = None
            for label, nums in cands:
                se, ce = errors(s, ctr, nums)
                if best_e is None or max(se, ce) < max(best_e[0], best_e[1]):
                    best_e = (se, ce, label, nums)
            se, ce, label, nums = best_e
            n += 1
            rel.append((se, ce, url, label, s, ctr, nums, modules(part)))
            if se <= tol:
                ok_size += 1
            if ce <= tol:
                ok_ctr += 1
            if se <= tol and ce <= tol:
                ok_both += 1
        if report is not None:
            report.extend(sorted(rel, reverse=True))
        return ok_size, ok_ctr, ok_both, n

    print()
    print("=== TEST: fields 21..23 == bbox extent, fields 18..20 == bbox centre ===")
    print("   box  rend = renderer meshes, root translation dropped (18 SS10.8)")
    print("        all  = every mesh chunk, same root rule")
    print("        loc  = renderer meshes with the root's WHOLE transform treated as identity")
    print("   rf   what an absent rescaleFactor key is taken to mean; None = key ignored")
    print()
    print(f"{'box':<6}{'rf':<7}{'cohort':<9}{'pick':<7}{'tol':<7}"
          f"{'size ok':>12}{'centre ok':>12}{'both ok':>12}")
    best = None
    for cohort in ("single", "all"):
        for pick in ("first", "best"):
            if cohort == "single" and pick == "best":
                continue      # identical by construction: one variant
            for which in ("rend", "all", "loc"):
                for rf_def in (None, 1.0, 1.25):
                    a, b, c, n = score(which, rf_def, 0.01, cohort, pick)
                    print(f"{which:<6}{str(rf_def):<7}{cohort:<9}{pick:<7}{0.01:<7}"
                          f"{f'{a}/{n}':>12}{f'{b}/{n}':>12}{f'{c}/{n}':>12}")
                    if best is None or c / max(n, 1) > best[0]:
                        best = (c / max(n, 1), which, rf_def, cohort, pick)

    which, use_rf = best[1], best[2]
    print()
    print(f"headline configuration: box={which} absent-rescaleFactor={use_rf} "
          f"cohort=single-variant parts")
    print("tolerance sweep:")
    for tol in (0.5, 0.2, 0.1, 0.05, 0.02, 0.01, 0.005, 0.002, 0.001):
        a, b, c, n = score(which, use_rf, tol, "single", "first")
        print(f"   tol {tol:<7} size {a}/{n}   centre {b}/{n}   both {c}/{n}")
    print("same sweep over every resolved part, best-fitting variant:")
    for tol in (0.1, 0.05, 0.02, 0.01, 0.005, 0.002):
        a, b, c, n = score(which, use_rf, tol, "all", "best")
        print(f"   tol {tol:<7} size {a}/{n}   centre {b}/{n}   both {c}/{n}")
    print("CLEAN cohort -- one cube variant AND none of the geometry-changing modules:")
    for tol in (0.1, 0.05, 0.02, 0.01, 0.005, 0.002, 0.001):
        a, b, c, n = score(which, use_rf, tol, "clean", "first")
        print(f"   tol {tol:<7} size {a}/{n}   centre {b}/{n}   both {c}/{n}")

    for cohort, pick in (("clean", "first"), ("single", "first"), ("all", "best")):
        errs = []
        score(which, use_rf, 0.01, cohort, pick, report=errs)
        k = dump or 12
        print()
        print(f"worst {min(k, len(errs))} by max(size,centre) error -- cohort {cohort}/{pick}:")
        for se, ce, url, label, s, ctr, nums, mods_ in errs[:k]:
            if max(se, ce) <= 0.01:
                break
            print(f"   sizeErr {se*100:9.3f}%  ctrErr {ce*100:9.3f}%  {url} [{label}]")
            print(f"      bbox size   {s[0]:10.5g} {s[1]:10.5g} {s[2]:10.5g}"
                  f"   cube size   {nums[21]:10.5g} {nums[22]:10.5g} {nums[23]:10.5g}")
            print(f"      bbox centre {ctr[0]:10.5g} {ctr[1]:10.5g} {ctr[2]:10.5g}"
                  f"   cube centre {nums[18]:10.5g} {nums[19]:10.5g} {nums[20]:10.5g}")
            print(f"      modules {','.join(mods_) if mods_ else '<none>'}")
            # a uniform ratio means a missed scale; a per-axis one means a pose/geometry
            # difference. Printing it stops the two being lumped together.
            rt = [s[i] / nums[21 + i] if nums[21 + i] else float('nan') for i in range(3)]
            print(f"      bbox/cube size ratio {rt[0]:.4f} {rt[1]:.4f} {rt[2]:.4f}")

    # ---- the verified cohort ----------------------------------------------------------
    # Everything below tests the FIRST 18 fields, and it can only do so on parts where the
    # cfg->.mu->geometry link has itself been verified. Using the whole corpus here would let
    # the stale and pose-mismatched parts above contaminate a different question.
    def clean_pool():
        for url, (part, mods, rows) in resolved.items():
            if len(by_url[url]) != 1 or has_pose_module(part):
                continue
            pb = placed_box(part, mods, rows, which, use_rf)
            if pb is None:
                continue
            label, nums = by_url[url][0]
            yield url, label, nums, pb[0], pb[1]

    verified = []
    skewof = {}
    for url, label, nums, sz, ctr in clean_pool():
        se, ce = errors(sz, ctr, nums)
        if se <= 0.01 and ce <= 0.01:
            verified.append((url, label, nums, sz, ctr))
            part, mods, rows = resolved[url]
            if len(mods) == 1 and rows[0].get("centroid") and rows[0][which]:
                bb, cd = rows[0][which], rows[0]["centroid"]
                skewof[url] = [((cd[k] - (bb[k] + bb[3 + k]) * 0.5) /
                                max(bb[3 + k] - bb[k], 1e-9)) for k in range(3)]
    print()
    print(f"VERIFIED COHORT (clean, size and centre both within 1%): {len(verified)} parts")

    # ---- axis-permutation control ----------------------------------------------------
    # If X->X, Y->Y, Z->Z is really the mapping, every other assignment of the three bbox
    # extents to the three cube size slots must score far worse. A layout claim that cannot
    # beat its own permutations has not been established. Rotationally symmetric parts cannot
    # tell an X<->Z swap from the identity, so the decisive figure is the one restricted to
    # parts whose three extents are pairwise distinct.
    print()
    print("axis-permutation control (size slots 21,22,23 vs bbox extents), tol 0.01,")
    print("   clean single-variant cohort; 'asym' = the subset whose three extents are")
    print("   pairwise distinct by more than 2%, i.e. the parts a permutation can be wrong on")
    perms = [(0, 1, 2), (0, 2, 1), (1, 0, 2), (1, 2, 0), (2, 0, 1), (2, 1, 0)]
    pool = [(sz, nums) for _u, _l, nums, sz, _c in clean_pool()]
    asym = [(sz, nums) for sz, nums in pool
            if all(abs(sz[a] - sz[b]) / max(sz[a], sz[b], 1e-9) > 0.02
                   for a, b in ((0, 1), (0, 2), (1, 2)))]
    for name, group in (("all ", pool), ("asym", asym)):
        cells = []
        for pm in perms:
            ok = sum(1 for sz, nums in group
                     if all(abs(sz[pm[k]] - nums[21 + k]) / max(abs(nums[21 + k]), 1e-9) <= 0.01
                            for k in range(3)))
            cells.append("%s=%d/%d" % (pm, ok, len(group)))
        print("   " + name + ": " + "  ".join(cells))

    # ---- residual taxonomy: wrong size, or wrong shape? ------------------------------
    # A part whose three size ratios share one common factor is a correctly-shaped box of the
    # wrong magnitude -- itself evidence FOR the centre/size reading, because a mis-parsed
    # field trio would not produce one factor across all three axes.
    print()
    print("residual taxonomy over the clean single-variant cohort (1% bar):")
    uni, shape, unis, shapes = 0, 0, [], []
    for url, label, nums, sz, ctr in clean_pool():
        se, ce = errors(sz, ctr, nums)
        if se <= 0.01 and ce <= 0.01:
            continue
        rt = [sz[k] / nums[21 + k] for k in range(3) if nums[21 + k] > 1e-9]
        if len(rt) == 3 and max(rt) / min(rt) <= 1.02:
            uni += 1
            unis.append((sum(rt) / 3, url))
        else:
            shape += 1
            shapes.append(url)
    print(f"   uniform-ratio (shape right, magnitude wrong) : {uni}")
    print(f"   shape genuinely different                    : {shape}")
    for f, u in sorted(unis):
        print(f"      factor {f:.4f}  {u}")
    for u in shapes:
        print(f"      shape    {u}")

    # ---- do face areas track the other two axes' extents? ----------------------------
    # A convex silhouette on axis k projects into the plane of the other two axes, so its area
    # cannot exceed extent[i]*extent[j], and that bound is tight for a box. Testing the BOUND
    # rather than equality is what distinguishes the axis assignment of the 18 face fields
    # without assuming anything about the part's shape.
    # ---- the two secondary rules, with their own denominators ------------------------
    # (a) an absent rescaleFactor key. Counted, not inferred from the aggregate score: how
    #     many clean parts omit the key, and how many of those only fit under each reading.
    noKey = [url for url in resolved
             if len(by_url[url]) == 1 and not has_pose_module(resolved[url][0])
             and resolved[url][0].get("rescaleFactor") is None]
    fits = {}
    for rf_def in (1.0, 1.25):
        ok = 0
        for url in noKey:
            part, mods, rows = resolved[url]
            pb = placed_box(part, mods, rows, which, rf_def)
            if pb is None:
                continue
            se, ce = errors(pb[0], pb[1], by_url[url][0][1])
            if se <= 0.01 and ce <= 0.01:
                ok += 1
        fits[rf_def] = ok
    print()
    print(f"absent rescaleFactor: {len(noKey)} clean parts omit the key; "
          f"fit at 1% reading it as 1.0 -> {fits[1.0]}, as 1.25 -> {fits[1.25]}")

    # (b) whether the model root's own rotation/scale belongs in the cube frame. Only parts
    #     with a NON-trivial root can distinguish the two, so that is the denominator.
    nt = []
    for url in resolved:
        part, mods, rows = resolved[url]
        if len(by_url[url]) != 1 or has_pose_module(part) or len(mods) != 1:
            continue
        if rows[0].get("rootTrivial"):
            continue
        nt.append(url)
    counts = {}
    for w in ("rend", "loc"):
        ok = 0
        for url in nt:
            part, mods, rows = resolved[url]
            pb = placed_box(part, mods, rows, w, use_rf)
            if pb is None:
                continue
            se, ce = errors(pb[0], pb[1], by_url[url][0][1])
            if se <= 0.01 and ce <= 0.01:
                ok += 1
        counts[w] = ok
    print(f"model-root transform: {len(nt)} clean single-model parts have a non-identity root; "
          f"fit at 1% applying it -> {counts['rend']}, treating it as identity -> {counts['loc']}")

    print()
    print("face-area axis test over the verified cohort:")
    print("   assignment (0,3)->X (6,9)->Y (12,15)->Z; predicted area <= product of the other")
    print("   two extents (+0.5% slack for 4-significant-figure storage)")
    for shift, name in ((0, "identity"), (1, "rotated +1"), (2, "rotated +2")):
        w = t = 0
        ratios = defaultdict(list)
        for _u, _l, nums, sz, _c in verified:
            for axis, slot in ((0, 0), (1, 6), (2, 12)):
                ax = (axis + shift) % 3
                o = [k for k in range(3) if k != ax]
                bound = sz[o[0]] * sz[o[1]]
                for sl in (slot, slot + 3):
                    t += 1
                    if nums[sl] <= bound * 1.005 + 1e-9:
                        w += 1
                    if bound > 1e-9 and shift == 0:
                        ratios[axis].append(nums[sl] / bound)
        print(f"   {name:<11} within bound {w} of {t}  ({100.0 * w / max(t, 1):.1f}%)")
        for axis in (0, 1, 2):
            r = sorted(ratios[axis])
            if r:
                print(f"      axis {'XYZ'[axis]} area/(other two extents): "
                      f"median {r[len(r) // 2]:.4f}  p95 {r[int(len(r) * 0.95)]:.4f}  max {r[-1]:.4f}")

    eq = neq = 0
    for _u, _l, nums, _s, _c in verified:
        for a, b in ((0, 3), (6, 9), (12, 15)):
            if abs(nums[a] - nums[b]) <= 1e-3 * max(abs(nums[a]), abs(nums[b]), 1e-12):
                eq += 1
            else:
                neq += 1
    print(f"   opposite-face area slots equal within 0.1%: {eq} of {eq + neq} pairs")

    # ---- depth slots vs the axis extent ----------------------------------------------
    print()
    print("depth-slot test over the verified cohort: slots 2,5 -> X, 8,11 -> Y, 14,17 -> Z")
    for shift, name in ((0, "identity"), (1, "rotated +1"), (2, "rotated +2")):
        dw = dt = 0
        dratio = defaultdict(list)
        for _u, _l, nums, sz, _c in verified:
            for axis, slots in ((0, (2, 5)), (1, (8, 11)), (2, (14, 17))):
                ax = (axis + shift) % 3
                for sl in slots:
                    dt += 1
                    if nums[sl] <= sz[ax] * 1.005 + 1e-9:
                        dw += 1
                    if shift == 0 and sz[axis] > 1e-9:
                        dratio[axis].append(nums[sl] / sz[axis])
        print(f"   {name:<11} depth <= that axis's extent: {dw} of {dt} "
              f"({100.0 * dw / max(dt, 1):.1f}%)")
        for axis in (0, 1, 2):
            r = sorted(dratio[axis])
            if r:
                print(f"      axis {'XYZ'[axis]} depth/extent: median {r[len(r) // 2]:.4f}  "
                      f"p95 {r[int(len(r) * 0.95)]:.4f}  max {r[-1]:.4f}")

    # Is depth bounded by the axis extent at all? Reported as a distribution rather than
    # asserted either way -- 05 SS4: a rule that only mostly fits is not a rule.
    over = Counter()
    for _u, _l, nums, sz, _c in verified:
        for axis, slots in ((0, (2, 5)), (1, (8, 11)), (2, (14, 17))):
            for sl in slots:
                if sz[axis] > 1e-9:
                    r = nums[sl] / sz[axis]
                    over["<=1.005" if r <= 1.005 else "1.005-1.5" if r <= 1.5 else
                         "1.5-2" if r <= 2 else ">2"] += 1
    print(f"   depth/extent buckets: {dict(over)}")

    # Does depth instead equal the OPPOSITE-face pair's shared value? Slots 2 and 5 are equal
    # on some parts and not others; count it, because a pairwise-equal depth would mean the
    # field is a property of the axis, not of the facing direction.
    deq = dneq = 0
    for _u, _l, nums, _s, _c in verified:
        for a, b in ((2, 5), (8, 11), (14, 17)):
            if abs(nums[a] - nums[b]) <= 1e-3 * max(abs(nums[a]), abs(nums[b]), 1e-12):
                deq += 1
            else:
                dneq += 1
    print(f"   depth slots equal within a pair: {deq} of {deq + dneq}")

    cdeq = cdneq = 0
    for _u, _l, nums, _s, _c in verified:
        for a, b in ((1, 4), (7, 10), (13, 16)):
            if abs(nums[a] - nums[b]) <= 1e-3 * max(abs(nums[a]), abs(nums[b]), 1e-12):
                cdeq += 1
            else:
                cdneq += 1
    print(f"   Cd slots equal within a pair   : {cdeq} of {cdeq + cdneq}")

    # ---- which of the two trailing slots is the dimensionless one? --------------------
    # The published layout reads a face triple as (area, Cd, depth): slot+1 dimensionless,
    # slot+2 a length. The alternative (area, depth, Cd) is only excluded by showing that
    # slot+1 does NOT scale with the part and slot+2 does. Scale-invariance is measured as the
    # spread of the raw value against the spread of the value divided by that axis's extent:
    # a length divided by a length is the tighter of the two, a dimensionless number is not.
    def spread(v):
        v = sorted(v)
        if len(v) < 8:
            return float("nan")
        lo, hi = v[int(len(v) * 0.1)], v[int(len(v) * 0.9)]
        return hi / lo if lo > 1e-9 else float("inf")

    print()
    print("dimensional test on the two trailing slots of a face triple, verified cohort")
    print("   p90/p10 spread of the raw value vs of value/extent -- the smaller ratio is the")
    print("   reading in which the field is a length")
    for off, nm in ((1, "slot+1 (hypothesised Cd)"), (2, "slot+2 (hypothesised depth)")):
        raw, norm = [], []
        for _u, _l, nums, sz, _c in verified:
            for axis, base in ((0, 0), (1, 6), (2, 12)):
                for b in (base, base + 3):
                    v = nums[b + off]
                    if v > 1e-9:
                        raw.append(v)
                        if sz[axis] > 1e-9:
                            norm.append(v / sz[axis])
        print(f"   {nm:<28} raw {spread(raw):8.3f}   /extent {spread(norm):8.3f}   n={len(raw)}")

    # range of the two slots over the verified cohort, since the corpus-wide range of the
    # hypothesised Cd slots ran to 51.8 and that has to be attributed
    for off, nm in ((1, "slot+1"), (2, "slot+2")):
        vals = [nums[b + off] for _u, _l, nums, _s, _c in verified
                for b in (0, 3, 6, 9, 12, 15)]
        vals.sort()
        over1 = sum(1 for v in vals if v > 1.0)
        print(f"   {nm} over verified cohort: min {vals[0]:.5g} max {vals[-1]:.5g} "
              f"median {vals[len(vals)//2]:.5g}   values > 1.0: {over1} of {len(vals)}")

    # where do the corpus-wide Cd-slot outliers live?
    big = []
    for url, label, nums in cubes:
        m = max(nums[k] for k in (1, 4, 7, 10, 13, 16))
        if m > 1.05:
            big.append((m, url, label))
    big.sort(reverse=True)
    print(f"   corpus-wide cube lines whose slot+1 family exceeds 1.05: {len(big)} of {len(cubes)}")
    for m, url, label in big[:8]:
        print(f"      max {m:9.4g}  {url} [{label}]")

    # ---- which member of a face pair is the + face? -----------------------------------
    # Nothing in the cube payload labels a sign. The only handle the vertex data offers is
    # WHERE ALONG THE AXIS THE GEOMETRY BUNCHES UP: skew = (vertex centroid - box centre) /
    # extent. If the length field of a face triple is any kind of "how far back does the
    # surface sit from this face of the box", then the face on the sparse side of the part
    # carries the larger value, and the sign of (slot_a - slot_b) should track -sign(skew)
    # consistently across parts. If the association is near 50/50 the question is not
    # settled by this data and must not be answered by preference (05 SS4).
    print()
    print("face-pair ordering probe: sign of (first-of-pair minus second-of-pair) against the")
    print("   sign of the vertex-centroid skew, over the verified cohort. |skew| > 0.05 only,")
    print("   since a symmetric part carries no information about the ordering.")
    for off, nm in ((1, "slot+1 (coefficient)"), (2, "slot+2 (length)"), (0, "slot+0 (area)")):
        agree = disagree = tied = 0
        for url, _l, nums, sz, _c in verified:
            sk = skewof.get(url)
            if sk is None:
                continue
            for axis, base in ((0, 0), (1, 6), (2, 12)):
                if abs(sk[axis]) <= 0.05:
                    continue
                d = nums[base + off] - nums[base + 3 + off]
                if abs(d) <= 1e-3 * max(abs(nums[base + off]), abs(nums[base + 3 + off]), 1e-12):
                    tied += 1
                elif (d > 0) == (sk[axis] < 0):
                    agree += 1
                else:
                    disagree += 1
        tot = agree + disagree
        pct = 100.0 * agree / tot if tot else float("nan")
        print(f"   {nm:<22} first-larger-on-sparse-side {agree}/{tot} ({pct:.1f}%), "
              f"pair-equal {tied}")

    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv))
