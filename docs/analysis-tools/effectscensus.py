"""effectscensus.py -- census of part effect declarations (EFFECTS nodes and legacy fx_/sound_ keys), for doc 29.

Reads only the bytes of shipped .cfg files under the given GameData directory. No source code is read, no
install path is hardcoded, and only data literals, keys and numbers are printed.

Parsing follows 01-config-container-format.md sections 2-3 (BOM tolerated, braces are tokens, a pair's value is
cut at the first '//', a line starting with '//' is ignored).

Report sections:
  A  where EFFECTS nodes sit (parent path), parts carrying one / all parts
  B  effect-group names and group sizes
  C  node kinds inside groups, and every key per kind with value shapes
  D  control-curve keys: arity, monotone first field, first-field range
  E  asset references: modelName/prefabName/clip resolution against GameData files
  F  legacy keys on PART (fx_*, sound_*) and fx-related MODULE keys
  G  module keys that name effect groups (e.g. *EffectName) and whether each value names a group on the part

Usage:
    python effectscensus.py <GameData-path> [--list-unresolved]
"""
import collections
import os
import re
import sys


class Node:
    __slots__ = ("name", "pairs", "kids")

    def __init__(self, name):
        self.name = name
        self.pairs = []
        self.kids = []

    def get(self, key):
        for k, v in self.pairs:
            if k == key:
                return v
        return None


def parse(text):
    root = Node("<file>")
    stack = [root]
    pending = None
    for raw in text.splitlines():
        line = raw.strip()
        if not line or line.startswith("//"):
            continue
        if "=" in line:
            key, rest = line.split("=", 1)
            key = key.strip()
            if key:
                stack[-1].pairs.append((key, rest.split("//", 1)[0].strip()))
            pending = None
            continue
        code = line.split("//", 1)[0].strip()
        buf = ""
        for ch in code:
            if ch == "{":
                node = Node(buf.strip() or pending or "<anon>")
                stack[-1].kids.append(node)
                stack.append(node)
                buf = ""
                pending = None
            elif ch == "}":
                buf = ""
                if len(stack) > 1:
                    stack.pop()
            else:
                buf += ch
        if buf.strip():
            pending = buf.strip()
    return root


NUM = re.compile(r"^[-+]?(\d+\.?\d*|\.\d+)([eE][-+]?\d+)?$")


def shape(v):
    toks = [t for t in re.split(r"[\s,]+", v.strip()) if t]
    if not toks:
        return "empty"
    if all(NUM.match(t) for t in toks):
        return "num%d" % len(toks)
    if len(toks) == 1 and toks[0].lower() in ("true", "false"):
        return "bool"
    return "str%d" % len(toks)


def walk(node, path, out):
    for k in node.kids:
        p = path + "/" + k.name
        out.append((p, k))
        walk(k, p, out)


def main():
    if len(sys.argv) < 2:
        print(__doc__)
        sys.exit(1)
    gd = sys.argv[1]
    list_unres = "--list-unresolved" in sys.argv

    # asset index: GameData-relative path without extension -> extensions
    assets = collections.defaultdict(set)
    for dp, _, fns in os.walk(gd):
        for fn in fns:
            stem, ext = os.path.splitext(fn)
            rel = os.path.relpath(os.path.join(dp, stem), gd).replace("\\", "/")
            assets[rel.lower()].add(ext.lower())

    cfgs = []
    for dp, _, fns in os.walk(gd):
        for fn in fns:
            if fn.lower().endswith(".cfg"):
                cfgs.append(os.path.join(dp, fn))
    cfgs.sort()

    parts_total = 0
    parts_with = 0
    eff_parent = collections.Counter()
    eff_per_part = collections.Counter()
    group_names = collections.Counter()
    group_size = collections.Counter()
    group_kinds = collections.Counter()
    kind_count = collections.Counter()
    kind_keys = collections.defaultdict(collections.Counter)
    kind_key_shape = collections.defaultdict(collections.Counter)
    kind_key_vals = collections.defaultdict(collections.Counter)
    pair_in_group = collections.Counter()
    pair_in_effects = collections.Counter()
    nested_in_kind = collections.Counter()
    curve_arity = collections.Counter()
    curve_mono = collections.Counter()
    curve_points = collections.Counter()
    curve_x = collections.defaultdict(lambda: [1e30, -1e30])
    curve_dupx = 0
    refs = collections.Counter()  # (kind,key,value,status)
    legacy_keys = collections.Counter()
    legacy_vals = collections.Counter()
    legacy_parts = 0
    legacy_and_effects = 0
    fxmod_keys = collections.Counter()
    effname_keys = collections.Counter()
    effname_status = collections.Counter()
    effname_unres = []
    eff_modules = collections.Counter()
    style = collections.Counter()
    unnamed_groups = collections.Counter()
    dup_groups = 0
    fx_arity = collections.Counter()
    nodes_total = 0

    CURVE_KEYS = None  # determined empirically: any numeric multi-occurrence key inside a kind node

    for path in cfgs:
        text = open(path, "rb").read().decode("utf-8-sig", errors="replace")
        root = parse(text)
        allnodes = []
        walk(root, "", allnodes)
        for p, n in allnodes:
            if n.name == "EFFECTS":
                eff_parent[p.rsplit("/", 1)[0] or "<top>"] += 1
        for part in [k for k in root.kids if k.name == "PART"]:
            parts_total += 1
            effs = [k for k in part.kids if k.name == "EFFECTS"]
            eff_per_part[len(effs)] += 1
            groups = set()
            if effs:
                parts_with += 1
            for e in effs:
                for k, v in e.pairs:
                    pair_in_effects[k] += 1
                for g in e.kids:
                    groups.add(g.name)
                    group_names[g.name] += 1
                    group_size[len(g.kids)] += 1
                    for k, v in g.pairs:
                        pair_in_group[k] += 1
                    for kn in g.kids:
                        nodes_total += 1
                        kind_count[kn.name] += 1
                        group_kinds[kn.name] += 1
                        for sub in kn.kids:
                            nested_in_kind[(kn.name, sub.name)] += 1
                        perkey = collections.defaultdict(list)
                        for k, v in kn.pairs:
                            kind_keys[kn.name][k] += 1
                            kind_key_shape[(kn.name, k)][shape(v)] += 1
                            if shape(v).startswith("str") or shape(v) == "bool":
                                kind_key_vals[(kn.name, k)][v] += 1
                            perkey[k].append(v)
                        for k, vs in perkey.items():
                            shapes = {shape(v) for v in vs}
                            if all(s.startswith("num") for s in shapes) and ("num2" in shapes or "num4" in shapes or len(vs) > 1) and k not in ("localPosition", "localRotation", "localScale", "localOffset", "localEulerAngles"):
                                ar = tuple(sorted(shapes))
                                curve_arity[(kn.name, k, ar)] += 1
                                xs = [float(re.split(r"[\s,]+", v.strip())[0]) for v in vs]
                                curve_points[len(vs)] += 1
                                mono = all(b > a for a, b in zip(xs, xs[1:]))
                                nondec = all(b >= a for a, b in zip(xs, xs[1:]))
                                curve_mono["strict" if mono else ("nondecreasing" if nondec else "unordered")] += 1
                                if len(set(xs)) != len(xs):
                                    curve_dupx += 1
                                r = curve_x[(kn.name, k)]
                                r[0] = min(r[0], min(xs))
                                r[1] = max(r[1], max(xs))
                        for k in ("modelName", "prefabName", "clip", "model"):
                            v = kn.get(k)
                            if v is None:
                                continue
                            # a clip may be written with its .wav/.ogg extension (doc 29 SS3.2); the index is extension-less
                            stem = re.sub(r"\.(wav|ogg)$", "", v, flags=re.I)
                            exts = assets.get(stem.lower())
                            if exts:
                                st = "GameData:" + ",".join(sorted(exts))
                                if v.lower() in assets and v not in [a for a in []]:
                                    pass
                            else:
                                st = "not-in-GameData"
                            refs[(kn.name, k, v, st)] += 1
            # legacy keys on PART
            lk = [(k, v) for k, v in part.pairs if k.startswith("fx_") or k.startswith("sound_")]
            if lk:
                legacy_parts += 1
                if effs:
                    legacy_and_effects += 1
            for k, v in lk:
                legacy_keys[k] += 1
                legacy_vals[(k.split("_")[0], v)] += 1
            # modules: fx keys, and keys whose value might name an effect group
            for m in part.kids:
                if m.name != "MODULE":
                    continue
                mn = m.get("name")
                for k, v in m.pairs:
                    if k.lower().startswith("fx"):
                        fxmod_keys[(mn, k)] += 1
                    if re.search(r"(effect|Effect)", k) and k != "name":
                        effname_keys[(mn, k)] += 1
                        if v == "":
                            effname_status["empty"] += 1
                        elif v in groups:
                            effname_status["names a group on this part"] += 1
                        else:
                            effname_status["no such group on part"] += 1
                            effname_unres.append((os.path.relpath(path, gd), mn, k, v, bool(effs)))
                if effs:
                    eff_modules[mn] += 1
            # H: declaration style per engine-bearing part; groups no module key names
            engmods = sorted({m.get("name") for m in part.kids if m.name == "MODULE" and m.get("name") in ("ModuleEngines", "ModuleEnginesFX", "ModuleRCS", "ModuleRCSFX")})
            if engmods:
                st = ("EFFECTS" if effs else "") + ("+legacy" if lk else "")
                style[("/".join(engmods), st or "none")] += 1
            named = {v for m in part.kids if m.name == "MODULE" for k, v in m.pairs if re.search(r"[Ee]ffect|^fx", k)}
            named |= {v.split(",")[6].strip() for k, v in lk if k.startswith("fx_") and len(v.split(",")) >= 7}
            named |= {v for k, v in lk if k.startswith("sound_")}
            allg = [g.name for e in effs for g in e.kids]
            if len(allg) != len(set(allg)):
                dup_groups += 1
            for g in set(allg):
                unnamed_groups["named by a module key or legacy value" if g in named else g] += 1
            for k, v in lk:
                if k.startswith("fx_"):
                    fx_arity[len([t for t in v.split(",")])] += 1

    print("A. EFFECTS placement")
    print("  PART nodes: %d; carrying >=1 EFFECTS: %d" % (parts_total, parts_with))
    print("  EFFECTS per PART:", dict(eff_per_part))
    for k, v in eff_parent.most_common():
        print("  parent %-40s %d" % (k, v))
    print("  pairs directly inside EFFECTS:", dict(pair_in_effects) or "none")
    print("B. groups: %d occurrences, %d distinct names" % (sum(group_names.values()), len(group_names)))
    print("  pairs directly inside a group:", dict(pair_in_group) or "none")
    print("  kind-nodes per group:", sorted(group_size.items()))
    for k, v in group_names.most_common():
        print("    %-32s %d" % (k, v))
    print("C. kind nodes: %d" % nodes_total)
    for kn, c in kind_count.most_common():
        print("  %s  %d" % (kn, c))
        for k, kc in kind_keys[kn].most_common():
            sh = dict(kind_key_shape[(kn, k)])
            vals = kind_key_vals.get((kn, k))
            vs = ""
            if vals and k not in ("modelName", "prefabName", "clip", "transformName"):
                vs = "  vals=" + ", ".join("%s:%d" % x for x in vals.most_common(12))
            print("      %-22s %4d  %s%s" % (k, kc, sh, vs))
    print("  nested nodes inside kinds:", dict(nested_in_kind) or "none")
    print("D. curves (keys repeated or numeric pairs)")
    for k, v in sorted(curve_arity.items()):
        print("  %-60s %d  xrange=%s" % (k, v, curve_x[(k[0], k[1])]))
    print("  points per curve:", sorted(curve_points.items()))
    print("  first-field order:", dict(curve_mono), " curves with duplicate x:", curve_dupx)
    print("E. asset references")
    st = collections.Counter()
    for (kn, k, v, s), c in sorted(refs.items()):
        st[(k, s.split(":")[0])] += c
    for k, v in sorted(st.items()):
        print("  %-30s %d" % (k, v))
    dist = collections.Counter((k, s.split(":")[0]) for (kn, k, v, s) in refs)
    print("  distinct values:", dict(dist))
    print("  extension of resolved targets:", dict(collections.Counter((k, s) for (kn, k, v, s) in refs if s != "not-in-GameData")))
    if list_unres:
        for (kn, k, v, s), c in sorted(refs.items()):
            print("    %-24s %-10s %-50s %-24s %d" % (kn, k, v, s, c))
    print("F. legacy PART keys: parts=%d (of which also EFFECTS: %d)" % (legacy_parts, legacy_and_effects))
    for k, v in sorted(legacy_keys.items()):
        print("  %-36s %d" % (k, v))
    for k, v in sorted(legacy_vals.items()):
        print("    value %-48s %d" % (k, v))
    print("  fx keys in MODULE:")
    for k, v in sorted(fxmod_keys.items()):
        print("    %-60s %d" % (k, v))
    print("G. module keys naming effects:")
    for k, v in sorted(effname_keys.items()):
        print("    %-60s %d" % (k, v))
    print("  status:", dict(effname_status))
    for x in effname_unres:
        print("    unresolved:", x)
    print("H. engine/RCS module set vs declaration style:")
    for k, v in sorted(style.items()):
        print("    %-70s %d" % (k, v))
    print("  parts with a duplicated group name:", dup_groups)
    print("  groups (per part, distinct) and whether anything on the part names them:")
    for k, v in unnamed_groups.most_common():
        print("    %-40s %d" % (k, v))
    print("  fx_ value field counts:", dict(fx_arity))
    print("  modules on parts with EFFECTS:", eff_modules.most_common(40))


if __name__ == "__main__":
    main()
