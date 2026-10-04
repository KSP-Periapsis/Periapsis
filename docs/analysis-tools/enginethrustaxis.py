"""enginethrustaxis.py -- cross-check engine thrust-transform rotation against attach-node
direction, for 18-engine-part-data.md SS10.

Reads two inputs, neither of them hardcoded:

  1. a GameData root of a reference install (the .cfg side), and
  2. the tab-separated object-transform dump produced by muprobe's `xforms` mode (the .mu side):

        dotnet run -c Release --project analysis-tools/muprobe -- <GameData> xforms "*" > xforms.tsv
        python3 analysis-tools/enginethrustaxis.py <GameData> xforms.tsv

What it does:

  * finds every engine part the same way enginecfgscan.py does -- an active, line-anchored
    MODULE { name = ModuleEngines(FX) } block, corpus-wide, not by directory name;
  * resolves each engine part to its .mu model file(s) via MODEL { model = <GameData-rooted
    extensionless path> } or the older top-level `mesh = <file>.mu` key (doc 02 SS1);
  * reads thrustVectorTransformName out of the ModuleEngines(FX) block and
    gimbalTransformName out of the ModuleGimbal block -- brace-depth-aware, per block, never
    a flat grep over the file;
  * reads node_stack_bottom / node_stack_top / node_attach (position triple, direction
    triple, optional size class -- doc 01 SS7.1);
  * looks the named transform up in the muprobe dump and compares its composed rotation's
    axes against the node direction.

Prints a per-engine table then aggregate counts, always with denominators.
"""
import math
import os
import re
import sys
from collections import Counter

ENGINE_RE = re.compile(r"(?m)^[ \t]*name[ \t]*=[ \t]*ModuleEngines(FX)?[ \t]*\r?$")


def find_cfgs(root_dir):
    out = []
    for root, _dirs, fnames in os.walk(root_dir):
        for fn in fnames:
            if fn.lower().endswith(".cfg"):
                out.append(os.path.join(root, fn))
    return out


def blocks(text, node_word, module_name=None):
    """Every `<node_word> { ... }` body, brace-depth-aware. If module_name is given, keep
    only bodies whose own top-level `name =` matches it (active, i.e. not commented out)."""
    out = []
    n = len(text)
    open_re = re.compile(node_word + r"\s*\{")
    name_re = (re.compile(r"(?m)^[ \t]*name[ \t]*=[ \t]*" + re.escape(module_name) + r"[ \t]*\r?$")
               if module_name else None)
    i = 0
    while True:
        m = open_re.search(text, i)
        if not m:
            break
        start = m.end() - 1
        depth, j = 1, start + 1
        while j < n and depth > 0:
            if text[j] == "{":
                depth += 1
            elif text[j] == "}":
                depth -= 1
            j += 1
        body = text[start + 1: j - 1]
        if name_re is None or name_re.search(body):
            out.append(body)
        i = j
    return out


def key(text, k):
    """Value of an active (uncommented) `k = value` line; None if absent."""
    m = re.search(r"(?m)^[ \t]*" + re.escape(k) + r"[ \t]*=[ \t]*(.*?)[ \t]*(?://.*)?\r?$", text)
    return m.group(1).strip() if m else None


def numbers(v):
    if v is None:
        return None
    try:
        return [float(x) for x in v.replace(",", " ").split()]
    except ValueError:
        return None


# ---- quaternion helpers, same convention as muprobe's Xform.cs (x,y,z,w; Hamilton) -------
def qrot(q, v):
    x, y, z, w = q
    tx = 2 * (y * v[2] - z * v[1])
    ty = 2 * (z * v[0] - x * v[2])
    tz = 2 * (x * v[1] - y * v[0])
    return (v[0] + w * tx + (y * tz - z * ty),
            v[1] + w * ty + (z * tx - x * tz),
            v[2] + w * tz + (x * ty - y * tx))


def dot(a, b):
    return a[0] * b[0] + a[1] * b[1] + a[2] * b[2]


def norm(v):
    m = math.sqrt(dot(v, v))
    return (v[0] / m, v[1] / m, v[2] / m) if m > 1e-12 else (0.0, 0.0, 0.0)


def fmt(v):
    return "(" + ",".join(f"{c:+.3f}" for c in v) + ")"


# ---- muprobe xforms dump -----------------------------------------------------------------
class Obj:
    __slots__ = ("path", "depth", "parent", "name", "pos", "rot", "scale", "comp", "ax", "ay", "az",
                 "naked", "ldepth", "lparent", "lcomp", "lz", "cpos")


def chain_of(objs, target):
    """Ancestor chain root..target, reconstructed from the pre-order (depth) sequence."""
    stack = []
    for o in objs:
        del stack[o.depth:]
        stack.append(o)
        if o is target:
            return list(stack)
    return []


def load_xforms(tsv):
    per_file = {}
    exact = {}
    with open(tsv, "r", encoding="utf-8", errors="replace") as fh:
        for line in fh:
            f = line.rstrip("\n").split("\t")
            if f[0] == "FILE":
                exact[f[1]] = (f[4] == "yes")
                per_file.setdefault(f[1], [])
            elif f[0] == "OBJ":
                o = Obj()
                o.path, o.depth, o.parent, o.name = f[1], int(f[2]), f[3], f[4]
                o.pos = tuple(float(x) for x in f[5].split(","))
                o.rot = tuple(float(x) for x in f[6].split(","))
                o.scale = tuple(float(x) for x in f[7].split(","))
                o.comp = tuple(float(x) for x in f[8].split(","))
                o.ax = tuple(float(x) for x in f[9].split(","))
                o.ay = tuple(float(x) for x in f[10].split(","))
                o.az = tuple(float(x) for x in f[11].split(","))
                o.naked = f[12] == "1"
                o.ldepth = int(f[13])
                o.lparent = f[14]
                o.lcomp = tuple(float(x) for x in f[15].split(","))
                o.lz = tuple(float(x) for x in f[16].split(","))
                o.cpos = tuple(float(x) for x in f[17].split(","))
                per_file.setdefault(o.path, []).append(o)
    return per_file, exact


def main():
    if len(sys.argv) < 3:
        print(__doc__)
        sys.exit(2)
    gamedata = sys.argv[1]
    per_file, exact = load_xforms(sys.argv[2])

    engines = []
    for path in find_cfgs(gamedata):
        try:
            text = open(path, "r", encoding="utf-8", errors="replace").read()
        except OSError:
            continue
        if not ENGINE_RE.search(text):
            continue
        eng_blocks = (blocks(text, "MODULE", "ModuleEngines")
                      + blocks(text, "MODULE", "ModuleEnginesFX"))
        if not eng_blocks:
            continue
        part = key(text, "name") or os.path.basename(path)
        models = [key(b, "model") for b in blocks(text, "MODEL")]
        models = [m for m in models if m]
        mesh = key(text, "mesh")
        thrust = [key(b, "thrustVectorTransformName") for b in eng_blocks]
        gimbal = [key(b, "gimbalTransformName") for b in blocks(text, "MODULE", "ModuleGimbal")]
        surfacefx = [key(b, "thrustTransformName") for b in blocks(text, "MODULE", "ModuleSurfaceFX")]
        engines.append(dict(
            cfg=os.path.relpath(path, gamedata).replace("\\", "/"),
            part=part, models=models, mesh=mesh,
            thrust=[t for t in thrust if t], gimbal=[g for g in gimbal if g],
            surfacefx=[s for s in surfacefx if s],
            bottom=numbers(key(text, "node_stack_bottom")),
            top=numbers(key(text, "node_stack_top")),
            attach=numbers(key(text, "node_attach")),
            fx=[(m.group(1), numbers(m.group(2)))
                for m in re.finditer(r"(?m)^[ \t]*fx_([A-Za-z0-9_]+)[ \t]*=[ \t]*"
                                     r"([-0-9.,eE \t]+?)[ \t]*,[ \t]*[A-Za-z]+[ \t]*\r?$", text)],
        ))
    engines.sort(key=lambda e: e["cfg"])
    print(f"engine parts found (active ModuleEngines/ModuleEnginesFX): {len(engines)}\n")

    # ---- resolve each engine to .mu paths present in the muprobe dump --------------------
    resolved, unresolved = 0, []
    for e in engines:
        cands = []
        for m in e["models"]:
            cands.append(m.replace("\\", "/") + ".mu")
        if e["mesh"]:
            # doc 02 SS1 calls this a filename relative to the part's directory; in the
            # shipped corpus the ".mu" extension is sometimes absent from the value.
            d = os.path.dirname(e["cfg"])
            m = e["mesh"] if e["mesh"].lower().endswith(".mu") else e["mesh"] + ".mu"
            cands.append((d + "/" + m).lstrip("/"))
        seen, keep = set(), []
        for c in cands:
            lc = c.lower()
            hit = next((k for k in per_file if k.lower() == lc), None)
            if hit and hit not in seen:
                seen.add(hit)
                keep.append(hit)
        e["mu"] = keep
        if keep:
            resolved += 1
        else:
            unresolved.append(e)
    print(f".cfg -> .mu resolution: {resolved} of {len(engines)} engines resolve to at least one "
          f"shipped .mu file")
    if unresolved:
        print("  unresolved:")
        for e in unresolved:
            print(f"    {e['part']:28s} MODEL={e['models']} mesh={e['mesh']}  ({e['cfg']})")
    print()

    # ---- locate the named thrust / gimbal transform in the model hierarchy ---------------
    axes = {"+X": "ax", "+Y": "ay", "+Z": "az"}
    rows = []
    for e in engines:
        objs = [o for p in e["mu"] for o in per_file.get(p, [])]
        e["objs"] = objs
        e["roots"] = [o for p in e["mu"] for o in per_file.get(p, []) if o.depth == 0]
        tname = e["thrust"][0] if e["thrust"] else None
        e["tobj"] = next((o for o in objs if tname and o.name == tname), None)
        gname = e["gimbal"][0] if e["gimbal"] else None
        e["gobj"] = next((o for o in objs if gname and o.name == gname), None)
        rows.append(e)

    print("=" * 118)
    print(f"{'part':28s} {'thrustVectorTransformName':26s} {'dep':>3s} {'found':5s} "
          f"{'composed -Z':22s} {'node_stack_bottom dir':22s} dot")
    print("=" * 118)
    have_thrust = found_thrust = 0
    dots = []
    for e in rows:
        tname = e["thrust"][0] if e["thrust"] else "-"
        if e["thrust"]:
            have_thrust += 1
        o = e["tobj"]
        if o:
            found_thrust += 1
        negz = tuple(-c for c in o.az) if o else None
        bdir = norm(e["bottom"][3:6]) if e["bottom"] and len(e["bottom"]) >= 6 else None
        d = dot(negz, bdir) if (negz and bdir) else None
        if d is not None:
            dots.append((d, e["part"]))
        cells = (f"{e['part'][:28]:28s} {tname[:26]:26s} {o.depth if o else -1:3d} "
                 f"{'yes' if o else 'NO':5s} {fmt(negz) if negz else '-':22s} "
                 f"{fmt(bdir) if bdir else '(no bottom node)':22s} ")
        print(cells + (f"{d:+.4f}" if d is not None else "-"))
    print()
    print(f"engines declaring thrustVectorTransformName : {have_thrust} of {len(rows)}")
    print(f"  named transform found in the .mu hierarchy: {found_thrust} of {have_thrust}")

    # ---- which authored axis, if any, lines up with the bottom-node direction ------------
    print("\naxis-vs-node agreement, composed rotation (root -> transform), |dot| >= 0.999:")
    for label, attr in list(axes.items()) + [("-Z", "az"), ("-Y", "ay"), ("-X", "ax")]:
        sign = -1.0 if label.startswith("-") else 1.0
        agree = tested = 0
        for e in rows:
            o, b = e["tobj"], e["bottom"]
            if not o or not b or len(b) < 6:
                continue
            tested += 1
            v = tuple(sign * c for c in getattr(o, attr))
            if dot(v, norm(b[3:6])) >= 0.999:
                agree += 1
        print(f"   composed {label} vs node_stack_bottom direction : {agree} of {tested}")

    print("\naxis-vs-node agreement, LOCAL rotation only (ignoring ancestors):")
    for label, idx in (("+X", 0), ("+Y", 1), ("+Z", 2)):
        for sign, sl in ((1.0, "+"), (-1.0, "-")):
            agree = tested = 0
            for e in rows:
                o, b = e["tobj"], e["bottom"]
                if not o or not b or len(b) < 6:
                    continue
                tested += 1
                basis = [0.0, 0.0, 0.0]
                basis[idx] = sign
                v = qrot(o.rot, tuple(basis))
                if dot(v, norm(b[3:6])) >= 0.999:
                    agree += 1
            print(f"   local {sl}{label[1]} vs node_stack_bottom direction : {agree} of {tested}")

    # ---- the engines with no bottom node ------------------------------------------------
    nobottom = [e for e in rows if not e["bottom"]]
    print(f"\nengines with NO node_stack_bottom: {len(nobottom)} of {len(rows)}")
    cnb = Counter(tuple(round(x, 3) + 0.0 for x in e["tobj"].az) for e in nobottom if e["tobj"])
    print("   composed +Z of their thrust transform, rounded to 3dp:")
    for k, v in cnb.most_common():
        print(f"      {k}: {v}")
    print(f"{'part':28s} {'thrust transform':22s} {'dep':>3s} {'composed -Z':22s} "
          f"{'top node dir':20s} {'attach dir':20s}")
    for e in nobottom:
        o = e["tobj"]
        negz = tuple(-c for c in o.az) if o else None
        tdir = norm(e["top"][3:6]) if e["top"] and len(e["top"]) >= 6 else None
        adir = norm(e["attach"][3:6]) if e["attach"] and len(e["attach"]) >= 6 else None
        print(f"{e['part'][:28]:28s} {(e['thrust'][0] if e['thrust'] else '-')[:22]:22s} "
              f"{o.depth if o else -1:3d} {fmt(negz) if negz else '-':22s} "
              f"{fmt(tdir) if tdir else '-':20s} {fmt(adir) if adir else '-':20s}")

    # ---- root-object rotation ------------------------------------------------------------
    print("\nroot-object rotation across every .mu resolved from an engine part:")
    ident = nonident = 0
    nonident_list = []
    for e in rows:
        for o in e["roots"]:
            v = qrot(o.rot, (0.0, 0.0, 1.0))
            if abs(v[2] - 1.0) < 1e-4 and abs(v[0]) < 1e-4 and abs(v[1]) < 1e-4:
                ident += 1
            else:
                nonident += 1
                nonident_list.append((e["part"], o.path, o.rot))
    print(f"   identity rotation : {ident} of {ident + nonident}")
    for p, path, r in nonident_list:
        print(f"   NON-IDENTITY: {p:24s} {path}  rot={r}")

    print("\nroot-object scale across every .mu resolved from an engine part:")
    c = Counter()
    for e in rows:
        for o in e["roots"]:
            c[tuple(round(x, 6) for x in o.scale)] += 1
    for k, v in c.most_common():
        print(f"   {k}: {v}")

    # ---- thrust vs gimbal transform identity --------------------------------------------
    same = both = 0
    for e in rows:
        if e["thrust"] and e["gimbal"]:
            both += 1
            if e["thrust"][0] == e["gimbal"][0]:
                same += 1
    print(f"\nthrustVectorTransformName == gimbalTransformName: {same} of {both} engines that "
          f"declare both")
    samefx = bothfx = 0
    for e in rows:
        if e["thrust"] and e["surfacefx"]:
            bothfx += 1
            if e["thrust"][0] == e["surfacefx"][0]:
                samefx += 1
    print(f"thrustVectorTransformName == ModuleSurfaceFX.thrustTransformName: {samefx} of {bothfx}")

    # ---- named-transform existence census ----------------------------------------------
    gnamed = gfound = 0
    for e in rows:
        if e["gimbal"]:
            gnamed += 1
            if e["gobj"]:
                gfound += 1
    print(f"gimbalTransformName found in the .mu hierarchy: {gfound} of {gnamed}")
    for e in rows:
        if e["gimbal"] and not e["gobj"]:
            print(f"   NOT FOUND: {e['part']:24s} gimbalTransformName={e['gimbal']} mu={e['mu']}")
    print("   engines where thrust and gimbal name the same object:")
    for e in rows:
        if e["thrust"] and e["gimbal"] and e["thrust"][0] == e["gimbal"][0]:
            print(f"      {e['part']:24s} {e['thrust'][0]}")

    # fx anchors restricted to the engines with no bottom node
    nb = [e for e in rows if not e["bottom"]]
    c = Counter()
    for e in nb:
        for _s, v in e["fx"]:
            if v and len(v) >= 6:
                i = max(range(3), key=lambda k: abs(v[k]))
                c[("-" if v[i] < 0 else "+") + "XYZ"[i] if abs(v[i]) > 1e-9 else "origin"] += 1
    print(f"\nfx_* anchor dominant axis, restricted to the {len(nb)} engines with NO "
          f"node_stack_bottom:")
    for k, v in c.most_common():
        print(f"   {k}: {v}")
    print(f"   thrust transform is the model ROOT object (depth 0): "
          f"{sum(1 for e in rows if e['tobj'] and e['tobj'].depth == 0)} of "
          f"{sum(1 for e in rows if e['tobj'])}")

    # ---- depth distribution -------------------------------------------------------------
    print("\ndepth of the thrust transform inside the model hierarchy:")
    for k, v in sorted(Counter(e["tobj"].depth for e in rows if e["tobj"]).items()):
        print(f"   depth {k}: {v}")
    print("\nlocal rotation of the thrust transform, rounded, most common:")
    for k, v in Counter(tuple(round(x, 4) for x in e["tobj"].rot)
                        for e in rows if e["tobj"]).most_common(12):
        print(f"   {k}: {v}")
    print("\nthrust-transform names, most common:")
    for k, v in Counter(e["thrust"][0] for e in rows if e["thrust"]).most_common(20):
        print(f"   {k}: {v}")
    # ---- node direction invariance -------------------------------------------------------
    for k in ("bottom", "top", "attach"):
        c = Counter()
        for e in rows:
            v = e[k]
            if v and len(v) >= 6:
                c[tuple(round(x, 6) for x in norm(v[3:6]))] += 1
        tot = sum(c.values())
        print(f"\nnode_stack_{k} direction (normalised) across engines that have one, {tot} total:"
              if k != "attach" else
              f"\nnode_attach direction (normalised) across engines that have one, {tot} total:")
        for kk, v in c.most_common():
            print(f"   {kk}: {v}")

    # ---- composed / local axis distributions --------------------------------------------
    for label, attr in (("composed +Z", "az"), ("composed +Y", "ay"), ("composed +X", "ax")):
        c = Counter(tuple(round(x, 3) + 0.0 for x in getattr(e["tobj"], attr))
                    for e in rows if e["tobj"])
        print(f"\n{label} of the thrust transform, rounded to 3dp:")
        for kk, v in c.most_common():
            print(f"   {kk}: {v}")

    # ---- ancestor chains, for inspecting the non-axis-aligned cases ----------------------
    print("\nancestor chains of the thrust transform (root .. transform), local rotations:")
    for e in rows:
        o = e["tobj"]
        if not o:
            continue
        b = e["bottom"]
        d = dot(o.az, norm(b[3:6])) if b and len(b) >= 6 else None
        if d is not None and abs(abs(d) - 1.0) < 1e-3:
            continue        # cleanly axis-aligned with the node; nothing to inspect
        objs = [x for p in e["mu"] for x in per_file.get(p, [])]
        ch = chain_of(objs, o)
        print(f"   {e['part']}  (dot={d if d is None else round(d, 4)}, depth={o.depth})")
        for x in ch:
            print(f"      d{x.depth:<3d} {x.name[:38]:38s} rot={tuple(round(c, 4) for c in x.rot)}")

    # ---- position oracle: where does the thrust transform actually sit? -----------------
    print("\nthrust-transform position vs node_stack_bottom position (part-local frame):")
    print(f"{'part':26s} {'local pos':26s} {'composed pos (rule A)':30s} {'bottom node pos':22s} "
          f"{'muScale':8s}")
    near_local = near_comp = tested_pos = 0
    for e in rows:
        o = e["tobj"]
        b = e["bottom"]
        if not o or not b:
            continue
        tested_pos += 1
        bp = tuple(b[0:3])
        sc = e.get("cfgscale", 1.0)
        dl = math.dist([c * sc for c in o.pos], bp)
        dc = math.dist([c * sc for c in o.cpos], bp)
        if dl < 0.6:
            near_local += 1
        if dc < 0.6:
            near_comp += 1
        print(f"{e['part'][:26]:26s} {fmt(o.pos):26s} {fmt(o.cpos):30s} {fmt(bp):22s} {sc:8.3f}")
    print(f"  within 0.6 m of the bottom node -- LOCAL position: {near_local} of {tested_pos}")
    print(f"  within 0.6 m of the bottom node -- rule-A composed position: {near_comp} of {tested_pos}")
    print("  (the 0.6 m threshold is confounded by cfg `rescaleFactor` / MODEL `scale` on the "
          "older parts; the magnitude comparison below is not)")
    # The root object's own position is itself authoring-scene placement (see the root-position
    # census below), so it must be subtracted before the composed position means anything.
    far_comp = far_local = 0
    worst = []
    for e in rows:
        o, b = e["tobj"], e["bottom"]
        if not o or not b:
            continue
        root = e["roots"][0] if e["roots"] else None
        rel = tuple(o.cpos[i] - (root.pos[i] if root else 0.0) for i in range(3))
        span = max(abs(x) for x in b[0:3]) + 1e-9
        dc = math.dist(rel, (0, 0, 0))
        if dc > 5 * span:
            far_comp += 1
            worst.append((dc / span, e["part"], rel, span))
        if math.dist(o.pos, (0, 0, 0)) > 5 * span:
            far_local += 1
    print("  further from the model root than 5x the bottom node's own offset "
          "(root position subtracted) --")
    print(f"     rule-A composed position: {far_comp} of {tested_pos}")
    print(f"     raw LOCAL position      : {far_local} of {tested_pos}")
    for r, p, v, span in sorted(worst, reverse=True)[:10]:
        print(f"       {p:24s} composed {fmt(v)}  vs bottom-node offset {span:.3f}  ({r:.0f}x)")

    # ---- hierarchy-free oracle: legacy fx_* exhaust anchors (doc 01 SS7.2) ---------------
    print("\nlegacy fx_* exhaust anchors on engine parts (position triple, then direction "
          "triple, both part-local -- doc 01 SS7.2):")
    axis_names = ("X", "Y", "Z")
    pos_axis, dir_vec = Counter(), Counter()
    nfx = nparts = 0
    for e in rows:
        if e["fx"]:
            nparts += 1
        for _sfx, v in e["fx"]:
            if not v or len(v) < 6:
                continue
            nfx += 1
            i = max(range(3), key=lambda k: abs(v[k]))
            pos_axis[("-" if v[i] < 0 else "+") + axis_names[i] if abs(v[i]) > 1e-9 else "origin"] += 1
            dir_vec[tuple(round(x, 4) for x in v[3:6])] += 1
    print(f"   {nfx} fx_* entries on {nparts} of {len(rows)} engine parts")
    print("   dominant axis of the anchor POSITION:")
    for k, v in pos_axis.most_common():
        print(f"      {k}: {v}")
    print("   the DIRECTION triple:")
    for k, v in dir_vec.most_common():
        print(f"      {k}: {v}")

    # ---- root object position, the other half of task 5 ---------------------------------
    print("\nroot-object POSITION across every .mu resolved from an engine part:")
    zero = nonzero = 0
    examples = []
    for e in rows:
        for o in e["roots"]:
            if max(abs(x) for x in o.pos) < 1e-6:
                zero += 1
            else:
                nonzero += 1
                if len(examples) < 12:
                    examples.append((e["part"], o.path, o.pos))
    print(f"   exactly (0,0,0): {zero} of {zero + nonzero}")
    for p, path, v in examples:
        print(f"   non-zero: {p:22s} {fmt(v):26s} {path}")

    nonexact = sorted({p for e in rows for p in e["mu"] if not exact.get(p, False)})
    print(f"\nresolved .mu files not byte-exact under the walker: {len(nonexact)}")
    for p in nonexact:
        print(f"   {p}")


if __name__ == "__main__":
    main()
