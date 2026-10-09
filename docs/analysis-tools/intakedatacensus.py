"""intakedatacensus.py -- whole-install census of air-intake data, for 24-air-intake-data.md.

Reads only the bytes of the shipped text files (.cfg, .craft, .sfs, .loadmeta) under the reference-install
root given as the one argument. It never reads any source code, never hardcodes an install path, and
prints no free-text game strings (titles, descriptions): only data literals, keys and numbers.

Parsing follows 01-config-container-format.md section 2-3:
  - BOM tolerated; CR/LF tolerated; braces are tokens (may share a line with a name or each other);
  - on a pair line the key is the text before the first '=' and the value is the text after it, cut at the
    first '//' and trimmed; a non-pair line has any trailing '//' comment stripped before it is read as a name;
  - a line whose first non-blank characters are '//' is a comment line (counted, and counted separately
    when it contains '=', because section 2.2 does not say how the original treats those).

Anomalies counted and reported (the acceptance bar is zero): decode errors, unbalanced braces, a '}' with
nothing open, text before a '}' on the same line, a name that is never followed by '{', a pair whose
value contains a brace, a pair with an empty key.

Report sections:
  0  scope and parse health            5  engine-integrated vs dedicated intake parts
  1  PART population                   6  the IntakeAir resource definition and every IntakeAir reference
  2  every ModuleResourceIntake        7  engine modules whose PROPELLANT list names IntakeAir
  3  key distributions                 8  saved state: .craft and .sfs
  4  machCurve measurements            9  every line containing 'ntake', classified (unexplained = 0 is the bar)

Usage:
    python intakedatacensus.py <path-to-reference-install-root>
"""
import collections
import math
import os
import re
import sys

MODULE_NAME = "ModuleResourceIntake"
RESOURCE_NAME = "IntakeAir"
TEXT_EXT = (".cfg", ".craft", ".sfs", ".loadmeta")


# ---------------------------------------------------------------- parsing (01 sections 2-3)

class Node:
    __slots__ = ("name", "pairs", "kids", "line")

    def __init__(self, name, line):
        self.name = name
        self.pairs = []      # (key, value, line)
        self.kids = []
        self.line = line

    def get(self, key):
        for k, v, _ in self.pairs:
            if k == key:
                return v
        return None

    def all(self, key):
        return [v for k, v, _ in self.pairs if k == key]

    def children(self, name):
        return [c for c in self.kids if c.name == name]


def parse(text, anomalies, tag, tol):
    root = Node("<file>", 0)
    stack = [root]
    pending = None
    stats = collections.Counter()
    all_lines = text.splitlines()
    last_nonblank = max((i for i, l in enumerate(all_lines, 1) if l.strip()), default=0)
    for n, raw in enumerate(all_lines, 1):
        line = raw.strip()
        if not line:
            continue
        if line.startswith("//"):
            stats["comment_lines"] += 1
            if "=" in line:
                stats["comment_lines_with_equals"] += 1
            continue
        if "=" in line:
            key, rest = line.split("=", 1)
            key = key.strip()
            value = rest.split("//", 1)[0].strip()
            if not key:
                tol.append("%s:%d empty key (01 10.3)" % (tag, n))
                continue
            if "{" in value or "}" in value:
                anomalies.append("%s:%d brace inside a pair value" % (tag, n))
            stack[-1].pairs.append((key, value, n))
            stats["pairs"] += 1
            if pending is not None:
                tol.append("%s:%d orphan bare token %r (01 10.3)" % (tag, n, pending))
                pending = None
            continue
        code = line.split("//", 1)[0].replace(",", " ").strip()
        buf = ""
        for ch in code:
            if ch == "{":
                name = buf.strip() or pending
                if not name:
                    anomalies.append("%s:%d '{' without a name" % (tag, n))
                    name = "<anon>"
                node = Node(name, n)
                stack[-1].kids.append(node)
                stack.append(node)
                stats["nodes"] += 1
                buf = ""
                pending = None
            elif ch == "}":
                if buf.strip():
                    anomalies.append("%s:%d text before '}'" % (tag, n))
                buf = ""
                if len(stack) == 1:
                    if n == last_nonblank:
                        tol.append("%s:%d surplus '}' at end of file (01 10.2)" % (tag, n))
                    else:
                        anomalies.append("%s:%d '}' with nothing open" % (tag, n))
                else:
                    stack.pop()
            else:
                buf += ch
        if buf.strip():
            if pending is not None:
                tol.append("%s:%d orphan bare token %r (01 10.3)" % (tag, n, pending))
            pending = buf.strip()
    if pending is not None:
        tol.append("%s: trailing orphan bare token %r (01 10.3)" % (tag, pending))
    if len(stack) != 1:
        anomalies.append("%s: %d node(s) never closed" % (tag, len(stack) - 1))
    return root, stats


def walk(node, path=()):
    """Yield (node, path-of-names-including-node)."""
    p = path + (node.name,)
    yield node, p
    for c in node.kids:
        yield from walk(c, p)


def read_text(path, nonutf8, rel):
    data = open(path, "rb").read()
    try:
        return data.decode("utf-8-sig")
    except UnicodeDecodeError as e:
        nonutf8.append("%s: first non-UTF-8 byte at offset %d" % (rel, e.start))
        return data.decode("utf-8-sig", errors="replace")


def shape(v):
    if v is None:
        return "absent"
    if re.fullmatch(r"-?\d+", v):
        return "int"
    if re.fullmatch(r"-?(\d+\.\d*|\.\d+|\d+)([eE][-+]?\d+)?", v):
        return "float"
    if v.lower() in ("true", "false"):
        return "bool:" + v
    return "string"


def hdr(s):
    print("\n" + "=" * 100 + "\n" + s + "\n" + "=" * 100)


def pct(a, b):
    return "%d/%d" % (a, b)


# ---------------------------------------------------------------- main

def main():
    if len(sys.argv) != 2:
        print(__doc__)
        sys.exit(2)
    root = os.path.abspath(sys.argv[1])
    anomalies = []                                  # bar = 0 (outside the documented tolerances)
    tolerated = []                                  # the closed list in 01 10.3
    generated = []                                  # anomalies inside the game-written cache file
    nonutf8 = []
    files = collections.defaultdict(list)           # ext -> [(rel, Node)]
    lex = collections.defaultdict(collections.Counter)
    for dp, dn, fn in os.walk(root):
        dn.sort()
        for f in sorted(fn):
            ext = os.path.splitext(f)[1].lower()
            if ext not in TEXT_EXT:
                continue
            path = os.path.join(dp, f)
            rel = os.path.relpath(path, root).replace("\\", "/")
            text = read_text(path, nonutf8, rel)
            sink = generated if rel == "PartDatabase.cfg" else anomalies
            tree, st = parse(text, sink, rel, tolerated)
            files[ext].append((rel, tree))
            lex[ext].update(st)

    # ---------------- 0
    hdr("0. SCOPE AND PARSE HEALTH")
    for ext in TEXT_EXT:
        print("%-9s files %5d   nodes %8d   pairs %9d   comment lines %5d (of which contain '=': %d)" % (
            ext, len(files[ext]), lex[ext]["nodes"], lex[ext]["pairs"],
            lex[ext]["comment_lines"], lex[ext]["comment_lines_with_equals"]))
    outside = sorted(r for r, _ in files[".cfg"] if not r.startswith("GameData/"))
    print(".cfg files under GameData/: %d ; outside it: %s" % (len(files[".cfg"]) - len(outside), outside))
    print("PARSE ANOMALIES (bar = 0): %d" % len(anomalies))
    for a in anomalies[:20]:
        print("   ", a)
    print("documented tolerances hit (01 10.3 closed list): %d" % len(tolerated))
    kinds = collections.Counter("surplus brace at EOF" if "surplus" in t else ("trailing orphan bare token" if "trailing" in t else ("empty key" if "empty key" in t else "orphan bare token")) for t in tolerated)
    print("   by kind: %s" % dict(kinds))
    print("   files: %s" % sorted(set(t.split(":")[0] for t in tolerated)))
    print("files that are not valid UTF-8 (decoded with replacement): %d" % len(nonutf8))
    print("   offsets: %s" % sorted(set(int(x.rsplit(" ", 1)[1]) for x in nonutf8)))
    print("   by top-level folder: %s" % dict(collections.Counter("/".join(x.split(":")[0].split("/")[:2]) for x in nonutf8)))
    print("anomalies inside the game-written PartDatabase.cfg cache (excluded from the bar): %d" % len(generated))

    # ---------------- 1 PART population (cfg)
    hdr("1. PART POPULATION (.cfg files; top-level PART nodes)")
    parts = []   # (rel, deprecated, part Node)
    mm_nodes = collections.Counter()
    top_names = collections.Counter()
    for rel, tree in files[".cfg"]:
        if not rel.startswith("GameData/"):
            continue
        dep = "zDeprecated" in rel.split("/")
        for c in tree.kids:
            top_names[c.name] += 1
            if c.name and c.name[0] in "@+!%-":
                mm_nodes[c.name.split("[")[0]] += 1
            if c.name == "PART":
                parts.append((rel, dep, c))
    live = [p for p in parts if not p[1]]
    print("PART nodes: %d total, %d live, %d under a zDeprecated directory" % (len(parts), len(live), len(parts) - len(live)))
    print("patch-style top-level nodes (@ + ! %% -): %s" % (dict(mm_nodes) or "none"))
    names = collections.Counter(p[2].get("name") for p in parts)
    dups = {k for k, v in names.items() if v > 1}
    dup_split = collections.Counter(tuple(sorted(("deprecated" if p[1] else "live") for p in parts if p[2].get("name") == d)) for d in sorted(dups))
    print("PART names declared more than once: %d (each as: %s)" % (len(dups), dict(dup_split)))
    print("distinct PART names: %d ; with '_' in the name: %d" % (len(names), sum(1 for n in names if n and "_" in n)))

    # ---------------- 2 every intake module
    hdr("2. EVERY ModuleResourceIntake (all PART nodes in .cfg)")
    mod_names_like = collections.Counter()
    intakes = []   # (rel, dep, part, module)
    for rel, dep, part in parts:
        for m in part.children("MODULE"):
            mn = m.get("name")
            if mn and "ntake" in mn.lower():
                mod_names_like[mn] += 1
            if mn == MODULE_NAME:
                intakes.append((rel, dep, part, m))
    print("MODULE names containing 'ntake' (case-insensitive): %s" % dict(mod_names_like))
    live_i = [x for x in intakes if not x[1]]
    print("parts carrying %s: %d (live %d, deprecated %d)" % (MODULE_NAME, len(intakes), len(live_i), len(intakes) - len(live_i)))
    per_part = collections.Counter(x[2].get("name") for x in intakes)
    print("modules per part: %s" % dict(collections.Counter(per_part.values())))
    by_root = collections.Counter(x[0].split("/")[1] if x[0].startswith("GameData/") else "(outside GameData)" for x in intakes)
    print("by GameData top folder: %s" % dict(by_root))
    by_cat = collections.Counter(x[0].split("/")[2] if x[0].startswith("GameData/Squad/") else "-" for x in intakes)
    print("by Squad subfolder: %s" % dict(by_cat))

    ENGINE_MODS = ("ModuleEngines", "ModuleEnginesFX")
    print("\n%-26s %-9s %8s %8s %-10s %-6s %-8s %-30s %s" % (
        "part", "folder", "area", "speed", "resource", "oxy", "transf", "RESOURCE IntakeAir amt/max", "other MODULEs"))
    for rel, dep, part, m in sorted(intakes, key=lambda x: x[2].get("name")):
        res = [(r.get("amount"), r.get("maxAmount")) for r in part.children("RESOURCE") if r.get("name") == RESOURCE_NAME]
        others = [x.get("name") for x in part.children("MODULE") if x.get("name") != MODULE_NAME]
        print("%-26s %-9s %8s %8s %-10s %-6s %-8s %-30s %s" % (
            part.get("name"), rel.split("/")[1] if rel.startswith("GameData/") else "-",
            m.get("area"), m.get("intakeSpeed"), m.get("resourceName"), m.get("checkForOxygen"),
            m.get("intakeTransformName"), res[0] if res else "(none)", ",".join(others)))

    # ---------------- 3 key distributions
    hdr("3. KEY DISTRIBUTIONS OVER THE %d INTAKE MODULES" % len(intakes))
    keyc = collections.defaultdict(collections.Counter)
    shapes = collections.defaultdict(collections.Counter)
    dupkeys = 0
    orders = collections.Counter()
    kidnames = collections.Counter()
    for rel, dep, part, m in intakes:
        seen = collections.Counter(k for k, _, _ in m.pairs)
        dupkeys += sum(1 for v in seen.values() if v > 1)
        orders[tuple(k for k, _, _ in m.pairs)] += 1
        for k, v, _ in m.pairs:
            keyc[k][v] += 1
            shapes[k][shape(v)] += 1
        for c in m.kids:
            kidnames[c.name] += 1
    print("keys repeated within one module: %d" % dupkeys)
    print("child nodes of the module: %s" % dict(kidnames))
    for k in sorted(keyc):
        tot = sum(keyc[k].values())
        vals = sorted(keyc[k].items(), key=lambda kv: (-kv[1], kv[0]))
        print("  %-22s present %s  shapes %s" % (k, pct(tot, len(intakes)), dict(shapes[k])))
        print("      values: %s" % ", ".join("%s x%d" % kv for kv in vals))
    print("\ndistinct key orders (module pair sequence): %d" % len(orders))
    for o, c in orders.most_common():
        print("   x%d: %s" % (c, " ".join(o)))
    num_area = [float(x[3].get("area")) for x in intakes if shape(x[3].get("area")) in ("int", "float")]
    num_spd = [float(x[3].get("intakeSpeed")) for x in intakes if shape(x[3].get("intakeSpeed")) in ("int", "float")]
    print("\narea       numeric on %s; min %g max %g" % (pct(len(num_area), len(intakes)), min(num_area), max(num_area)))
    print("intakeSpeed numeric on %s; min %g max %g" % (pct(len(num_spd), len(intakes)), min(num_spd), max(num_spd)))

    # ---------------- 4 machCurve
    hdr("4. machCurve MEASUREMENTS")
    curves = []
    for rel, dep, part, m in intakes:
        for c in m.children("machCurve"):
            keys = [(v, ln) for k, v, ln in c.pairs if k == "key"]
            other = [k for k, _, _ in c.pairs if k != "key"]
            curves.append((part.get("name"), c, keys, other, [c2.name for c2 in c.kids]))
    print("modules with a machCurve node: %s ; without: %s" % (
        pct(len(curves), len(intakes)),
        ",".join(sorted(p.get("name") for _, _, p, m in intakes if not m.children("machCurve"))) or "none"))
    print("machCurve nodes with non-'key' pairs: %d ; with child nodes: %d" % (
        sum(1 for c in curves if c[3]), sum(1 for c in curves if c[4])))
    arity = collections.Counter()
    asc = 0
    sigs = collections.defaultdict(list)
    first_y = collections.Counter()
    at1 = collections.Counter()
    nonincr_after1 = 0
    tan_eq = 0
    tan_total = 0
    end_zero = 0
    end_total = 0
    match_formula = collections.Counter()
    interior_total = 0
    for pname, c, keys, other, kn in curves:
        rows = []
        for v, ln in keys:
            f = v.split()
            arity[len(f)] += 1
            try:
                rows.append([float(x) for x in f])
            except ValueError:
                anomalies.append("machCurve non-numeric key on %s: %r" % (pname, v))
        xs = [r[0] for r in rows]
        if all(b > a for a, b in zip(xs, xs[1:])):
            asc += 1
        sigs[tuple(tuple(r) for r in rows)].append(pname)
        ys = [r[1] for r in rows]
        # value at x == 1
        v1 = [r[1] for r in rows if r[0] == 1.0]
        at1[tuple(v1)] += 1
        after = [r[1] for r in rows if r[0] >= 1.0]
        if all(b <= a + 1e-12 for a, b in zip(after, after[1:])):
            nonincr_after1 += 1
        for i, r in enumerate(rows):
            if len(r) == 4:
                tan_total += 1
                if r[2] == r[3]:
                    tan_eq += 1
                if i in (0, len(rows) - 1):
                    end_total += 1
                    if r[2] == 0 and r[3] == 0:
                        end_zero += 1
                else:
                    interior_total += 1
                    sp = (rows[i][1] - rows[i - 1][1]) / (rows[i][0] - rows[i - 1][0])
                    sn = (rows[i + 1][1] - rows[i][1]) / (rows[i + 1][0] - rows[i][0])
                    dp = rows[i][0] - rows[i - 1][0]
                    dn = rows[i + 1][0] - rows[i][0]
                    cands = {
                        "equals previous secant": sp, "equals next secant": sn,
                        "mean of the two secants": (sp + sn) / 2,
                        "spacing-weighted mean": (sp * dn + sn * dp) / (dp + dn),
                    }
                    for nm, val in cands.items():
                        if abs(val - r[2]) < 1e-5:
                            match_formula[nm] += 1
                    lo, hi = min(sp, sn), max(sp, sn)
                    if lo - 1e-9 <= r[2] <= hi + 1e-9:
                        match_formula["lies between the two secants"] += 1
    print("keyframe arity: %s" % dict(arity))
    print("x strictly ascending: %s curves" % pct(asc, len(curves)))
    print("y value at x == 1: %s" % dict(at1))
    print("y non-increasing for x >= 1: %s curves" % pct(nonincr_after1, len(curves)))
    print("4-field keyframes: %d ; in-tangent == out-tangent on %s" % (tan_total, pct(tan_eq, tan_total)))
    print("first/last keyframe with explicit tangents both zero: %s" % pct(end_zero, end_total))
    print("interior keyframes with explicit tangents: %d ; tangent explained by: %s" % (interior_total, dict(match_formula) or "none"))
    print("distinct curves: %d" % len(sigs))
    for sig, who in sorted(sigs.items(), key=lambda kv: (-len(kv[1]), kv[1])):
        print("   used by %d part(s): %s" % (len(who), ", ".join(sorted(who))))
        print("      keys: %s" % " | ".join(" ".join(("%g" % x) for x in r) for r in sig))
        xs = [r[0] for r in sig]; ys = [r[1] for r in sig]
        print("      x range %g..%g, y range %g..%g" % (min(xs), max(xs), min(ys), max(ys)))

    # ---------------- 5 host parts
    hdr("5. DEDICATED vs ENGINE-INTEGRATED INTAKE PARTS")
    hosts = collections.Counter()
    for rel, dep, part, m in intakes:
        has_eng = any(x.get("name") in ENGINE_MODS or (x.get("name") or "").startswith("ModuleEngines") for x in part.children("MODULE"))
        hosts["engine-integrated" if has_eng else "dedicated intake"] += 1
        rotor = any((x.get("name") or "").startswith("ModuleRoboticServoRotor") or "Rotor" in (x.get("name") or "") for x in part.children("MODULE"))
        if rotor:
            hosts["(of which also a rotor module)"] += 1
    print(dict(hosts))
    print("intake parts that also declare an attach node named in occludeNode: %s" % pct(
        sum(1 for x in intakes if x[3].get("occludeNode")), len(intakes)))

    # ---------------- 6 IntakeAir resource def and references
    hdr("6. THE %s RESOURCE: definition and every reference by node role" % RESOURCE_NAME)
    defs = []
    for rel, tree in files[".cfg"]:
        if not rel.startswith("GameData/"):
            continue
        for c in tree.kids:
            if c.name == "RESOURCE_DEFINITION" and c.get("name") == RESOURCE_NAME:
                defs.append((rel, c))
    print("RESOURCE_DEFINITION nodes named %s: %d" % (RESOURCE_NAME, len(defs)))
    for rel, d in defs:
        print("   in %s" % rel)
        for k, v, _ in d.pairs:
            if not v.startswith("#autoLOC"):
                print("      %s = %s" % (k, v))
            else:
                print("      %s = <localization reference>" % k)
        for c in d.kids:
            print("      node %s: %s" % (c.name, "; ".join("%s=%s" % (k, v) for k, v, _ in c.pairs)))
    roles = collections.Counter()
    role_parts = collections.defaultdict(set)
    for rel, dep, part in parts:
        for nd, p in walk(part):
            if nd.get("name") == RESOURCE_NAME and nd is not part:
                role = "/".join(p[1:])
                roles[(role, "deprecated" if dep else "live")] += 1
                role_parts[role].add(part.get("name"))
    for (role, st), n in sorted(roles.items()):
        print("   name = %s inside PART/%s  (%s): %d node(s) on %d distinct part(s)" % (RESOURCE_NAME, role, st, n, len(role_parts[role])))
    for rel, dep, part in parts:
        for m in part.children("MODULE"):
            for r in m.children("RESOURCE"):
                if r.get("name") == RESOURCE_NAME:
                    print("   MODULE/RESOURCE on part %s, module %s: %s ; module also has child nodes %s" % (
                        part.get("name"), m.get("name"), "; ".join("%s=%s" % (k, v) for k, v, _ in r.pairs),
                        sorted(set(c.name for c in m.kids))))
    res_amounts = []
    for rel, dep, part, m in intakes:
        for r in part.children("RESOURCE"):
            if r.get("name") == RESOURCE_NAME:
                res_amounts.append((r.get("amount"), r.get("maxAmount")))
    print("intake parts' own %s RESOURCE: %s of %d parts; (amount,maxAmount) distribution: %s" % (
        RESOURCE_NAME, len(res_amounts), len(intakes), dict(collections.Counter(res_amounts))))
    print("amount == maxAmount on every one: %s" % all(a == b for a, b in res_amounts))

    # ---------------- 7 consumers
    hdr("7. MODULES WHOSE PROPELLANT LIST NAMES %s (the consumers)" % RESOURCE_NAME)
    cons = []
    for rel, dep, part in parts:
        for m in part.children("MODULE"):
            for p in m.children("PROPELLANT"):
                if p.get("name") == RESOURCE_NAME:
                    cons.append((rel, dep, part, m, p))
    print("consumer modules: %d (live %d)" % (len(cons), sum(1 for c in cons if not c[1])))
    print("module names: %s" % dict(collections.Counter(c[3].get("name") for c in cons)))
    for key in ("EngineType", "engineType", "useVelCurve", "useAtmCurve", "atmChangeFlow", "throttleLocked"):
        print("  %-14s %s" % (key, dict(collections.Counter(c[3].get(key) for c in cons))))
    print("  PROPELLANT keys on the %s node: %s" % (RESOURCE_NAME, dict(collections.Counter(k for c in cons for k, _, _ in c[4].pairs))))
    print("  ignoreForIsp on the %s node: %s" % (RESOURCE_NAME, dict(collections.Counter(c[4].get("ignoreForIsp") for c in cons))))
    print("  ratio values: %s" % sorted(float(c[4].get("ratio")) for c in cons))
    for nm in ("atmosphereCurve", "velCurve", "atmCurve"):
        print("  modules with a %s node: %s" % (nm, pct(sum(1 for c in cons if c[3].children(nm)), len(cons))))
    print("  consumers whose own part also carries %s: %s" % (MODULE_NAME,
          pct(sum(1 for c in cons if any(x.get("name") == MODULE_NAME for x in c[2].children("MODULE"))), len(cons))))
    other_props = collections.Counter()
    for c in cons:
        for p in c[3].children("PROPELLANT"):
            other_props[p.get("name")] += 1
    print("  every propellant named by those modules: %s" % dict(other_props))
    print("  consumer parts (names): %s" % ", ".join(sorted(set(c[2].get("name") for c in cons))))
    print("\n  %-16s %-14s %10s %7s %-26s %-22s %-22s" % ("part", "engineID", "maxThrust", "ratio", "atmosphereCurve (x:y)", "velCurve x range", "atmCurve x range"))
    for rel, dep, part, m, p in sorted(cons, key=lambda c: (c[2].get("name"), c[3].get("engineID") or "")):
        def ck(name):
            cc = m.children(name)
            return [tuple(float(t) for t in v.split()[:2]) for v in cc[0].all("key")] if cc else []
        ac, vc, tc = ck("atmosphereCurve"), ck("velCurve"), ck("atmCurve")
        print("  %-16s %-14s %10s %7s %-26s %-22s %-22s" % (
            part.get("name"), m.get("engineID") or "(no engineID)", m.get("maxThrust"), p.get("ratio"),
            ",".join("%g:%g" % k for k in ac),
            ("%g..%g (%d keys)" % (vc[0][0], vc[-1][0], len(vc))) if vc else "-",
            ("%g..%g (%d keys)" % (tc[0][0], tc[-1][0], len(tc))) if tc else "-"))
    occ = [(x[2].get("name"), x[3].get("occludeNode")) for x in intakes if x[3].get("occludeNode")]
    for pn, node in occ:
        pp = [x[2] for x in intakes if x[2].get("name") == pn][0]
        print("  occludeNode %r on %s: part declares node_stack_%s: %s ; node_attach: %s" % (
            node, pn, node, pp.get("node_stack_" + node) is not None, pp.get("node_attach") is not None))

    # ---------------- 8 saved state
    hdr("8. SAVED STATE: PART nodes inside .craft and .sfs")
    cfg_names = set(p[2].get("name") for p in parts)                     # every PART name in GameData, live + deprecated
    cfg_names_norm = set(n.replace(".", "_") for n in cfg_names if n)
    cfg_intake_names = set(x[2].get("name") for x in intakes)
    cfg_intake_norm = set(n.replace(".", "_") for n in cfg_intake_names)
    cfg_consumer_norm = set(c[2].get("name").replace(".", "_") for c in cons)

    def base_of(nd):
        pv = nd.get("part") or nd.get("name") or ""
        return pv.rsplit("_", 1)[0] if re.search(r"_\d+$", pv) else pv

    for ext in (".craft", ".sfs"):
        print("\n--- %s ---" % ext)
        groups = collections.defaultdict(list)
        for rel, tree in files[ext]:
            top = rel.split("/")[0] if not rel.startswith("GameData/") else "GameData/" + rel.split("/")[1]
            groups[top].append((rel, tree))
        print("files by top folder: %s" % {k: len(v) for k, v in sorted(groups.items())})
        res_class = collections.Counter()
        unresolved = collections.Counter()
        nparts = 0
        mods = []
        inst_cfg_intake = 0
        inst_cfg_intake_with = 0
        inst_cfg_intake_noflag = []
        per_file_resolvable = collections.Counter()
        file_resolvable = {}
        for rel, tree in files[ext]:
            all_res = True
            for nd, p in walk(tree):
                if nd.name != "PART":
                    continue
                nparts += 1
                base = base_of(nd)
                if base in cfg_names:
                    res_class["exact"] += 1
                elif base.replace(".", "_") in cfg_names_norm:
                    res_class["after mapping '.' to '_'"] += 1
                else:
                    res_class["no PART node of that name in GameData"] += 1
                    unresolved[base] += 1
                    all_res = False
                has_mod = [m for m in nd.children("MODULE") if m.get("name") == MODULE_NAME]
                if base.replace(".", "_") in cfg_intake_norm:
                    inst_cfg_intake += 1
                    if has_mod:
                        inst_cfg_intake_with += 1
                for m in has_mod:
                    mods.append((rel, nd, m, base))
            per_file_resolvable[all_res] += 1
            file_resolvable[rel] = all_res
        print("PART nodes: %d ; name resolution against the GameData PART names: %s" % (nparts, dict(res_class)))
        print("files whose every PART name resolves: %s ; the rest reference %d distinct unresolved names (first: %s)" % (
            pct(per_file_resolvable[True], len(files[ext])), len(unresolved),
            ", ".join(sorted(unresolved)[:6])))
        mod_resolved = [m for m in mods if m[3].replace(".", "_") in cfg_names_norm]
        mod_unres = [m for m in mods if m[3].replace(".", "_") not in cfg_names_norm]
        print("saved %s: %d total ; on a part that resolves: %d ; on an unresolved part: %d (%s)" % (
            MODULE_NAME, len(mods), len(mod_resolved), len(mod_unres), ", ".join(sorted(set(m[3] for m in mod_unres))[:8])))
        print("closure A: PART instances whose (mapped) name is one of the %d .cfg intake parts: %d ; of which carry the saved module: %s" % (
            len(cfg_intake_norm), inst_cfg_intake, pct(inst_cfg_intake_with, inst_cfg_intake)))
        bad = [m for m in mod_resolved if m[3].replace(".", "_") not in cfg_intake_norm]
        print("closure B: saved modules on a RESOLVED part that the .cfg does not give an intake module: %d" % len(bad))
        print("files carrying a saved module: %d" % len(set(m[0] for m in mods)))
        kc = collections.defaultdict(collections.Counter)
        order = collections.Counter()
        kidn = collections.Counter()
        grand = collections.Counter()
        for rel, nd, m, base in mods:
            order[tuple(k for k, _, _ in m.pairs)] += 1
            for k, v, _ in m.pairs:
                kc[k][v] += 1
            for c in m.kids:
                kidn[c.name] += 1
                grand[(c.name, tuple(sorted(g.name for g in c.kids)))] += 1
        print("saved-module key sequences: %s" % dict(order.most_common(6)))
        print("child nodes of a saved module: %s ; their own child nodes: %s" % (dict(kidn) or "none", dict(grand) or "none"))
        for k in sorted(kc):
            print("    %-18s %s" % (k, ", ".join("%s x%d" % kv for kv in kc[k].most_common(8))))
        ia = collections.Counter()
        seen_parts = {}
        for rel, nd, m, base in mods:
            seen_parts[id(nd)] = (nd, base)
        per_part = collections.Counter(id(nd) for rel, nd, m, base in mods)
        print("distinct PART nodes carrying the saved module: %d ; modules per such part: %s" % (
            len(seen_parts), dict(collections.Counter(per_part.values()))))
        multi = collections.Counter(b for (nd, b), n in ((seen_parts[i], c) for i, c in per_part.items()) if n > 1)
        print("   parts with more than one saved module (by part name): %s" % (dict(multi) or "none"))
        for label, want in (("in files where EVERY PART name resolves against GameData", True),
                            ("in files that also reference a name with no GameData PART", False)):
            pp = collections.Counter(id(nd) for rel, nd, m, base in mods if file_resolvable.get(rel) == want)
            nf = len(set(rel for rel, nd, m, base in mods if file_resolvable.get(rel) == want))
            print("   %s: %d files, %d parts, modules per part %s" % (label, nf, len(pp), dict(collections.Counter(pp.values()))))
        for nd, base in seen_parts.values():
            for r in nd.children("RESOURCE"):
                if r.get("name") == RESOURCE_NAME:
                    ia[(r.get("amount"), r.get("maxAmount"))] += 1
        print("those parts' own saved %s RESOURCE nodes (once per part): %d ; (amount,maxAmount): %s" % (RESOURCE_NAME, sum(ia.values()), dict(ia.most_common(6))))
        print("   amount == maxAmount on %s ; amount == 0 on %s ; distinct maxAmount values: %d" % (
            pct(sum(n for (a, b), n in ia.items() if a == b), sum(ia.values())),
            pct(sum(n for (a, b), n in ia.items() if a == "0"), sum(ia.values())),
            len(set(b for (a, b) in ia))))
        ta = collections.defaultdict(collections.Counter)
        for rel, nd, m, base in mods:
            for a in m.children("ACTIONS"):
                for t in a.children("ToggleAction"):
                    for k, v, _ in t.pairs:
                        ta[k][v] += 1
        print("ToggleAction keys in a saved module: %s" % {k: dict(v) for k, v in ta.items()})
        eng = 0
        eng_with_air = 0
        for rel, tree in files[ext]:
            for nd, p in walk(tree):
                if nd.name == "PART" and base_of(nd).replace(".", "_") in cfg_consumer_norm:
                    eng += 1
        print("PART instances of a part whose engine module burns %s: %d" % (RESOURCE_NAME, eng))

    # ---------------- 9 every 'ntake' occurrence, classified
    hdr("9. EVERY OCCURRENCE OF 'ntake' (case-insensitive) IN THE SCANNED FILES, CLASSIFIED")
    cls = collections.Counter()
    unexplained = []
    ref_keys = ("link", "attN", "srfN", "sym", "part")
    for ext in TEXT_EXT:
        for rel, tree in files[ext]:
            for nd, path in walk(tree):
                if nd is not tree and "ntake" in nd.name.lower():
                    cls[("node name", ext, nd.name)] += 1
                for key, val, ln in nd.pairs:
                    if "ntake" not in key.lower() and "ntake" not in val.lower():
                        continue
                    nk = "#autoLOC_*" if key.lower().startswith("#autoloc") else key
                    in_intake_module = (nd.name == "MODULE" and nd.get("name") == MODULE_NAME) or \
                                       (len(path) >= 3 and path[-2] == "MODULE" and nd.name == "machCurve")
                    if rel == "PartDatabase.cfg":
                        c = ("game-written part cache (not shipped data)", ext, nk)
                    elif in_intake_module:
                        c = ("key inside an intake MODULE", ext, nk)
                    elif key == "name" and val == RESOURCE_NAME:
                        c = ("name = %s" % RESOURCE_NAME, ext, path[-1])
                    elif rel.endswith("dictionary.cfg") and nk == "#autoLOC_*":
                        c = ("localization dictionary entry", ext, nk)
                    elif key == "ThermalAnim":
                        c = ("animation-clip name (ThermalAnim)", ext, nk)
                    elif ext in (".craft", ".sfs") and key in ref_keys + ("name", "rTrf"):
                        c = ("part / transform name or part-instance reference", ext, nk)
                    elif ext == ".loadmeta" and key in ("partNames", "partModules"):
                        c = ("craft metadata list", ext, nk)
                    elif key in ("mesh", "model", "name", "TechRequired", "title", "description", "tags", "manufacturer", "author", "category", "tech"):
                        c = ("part identifier or descriptive text", ext, nk)
                    else:
                        c = ("UNEXPLAINED", ext, "%s [%s]" % (nk, "/".join(path[1:]) or "(file scope)"))
                        unexplained.append("%s:%d  %s  =  %s" % (rel, ln, key, val[:60]))
                    cls[c] += 1
    for c, n in sorted(cls.items(), key=lambda kv: (kv[0][0], kv[0][1], kv[0][2])):
        print("  %-52s %-9s %-34s %6d" % (c[0], c[1], c[2][:34], n))
    print("\ncategorised pair/node occurrences: %d ; UNEXPLAINED: %d" % (sum(cls.values()), len(unexplained)))
    for u in unexplained[:30]:
        print("   ", u)
    comment_hits = 0
    for ext in TEXT_EXT:
        for dp, dn, fn in os.walk(root):
            break
    for dp, dn, fn in os.walk(root):
        for f in fn:
            if os.path.splitext(f)[1].lower() in TEXT_EXT:
                p = os.path.join(dp, f)
                for raw in open(p, "rb").read().decode("utf-8-sig", errors="replace").splitlines():
                    s = raw.strip()
                    if s.startswith("//") and "ntake" in s.lower():
                        comment_hits += 1
    print("full-line // comments mentioning 'ntake': %d" % comment_hits)

    # ---------------- 10 the named transform in the model files
    hdr("10. DOES THE MODEL OF EACH INTAKE PART CONTAIN A TRANSFORM NAMED BY intakeTransformName?")
    print("Byte-pattern search (not a container parse): a model-container string is a 7-bit-prefixed ASCII run (02 2), so a")
    print("transform named exactly 'Intake' appears as the bytes 06 'Intake'. 'raw' counts every occurrence of the 6 letters.")
    found_exact = 0
    for rel, dep, part, m in sorted(intakes, key=lambda x: x[2].get("name")):
        want = (m.get("intakeTransformName") or "").encode("ascii")
        pat = bytes([len(want)]) + want
        cands = []
        for md in part.children("MODEL"):
            mv = md.get("model")
            if mv:
                cands.append("GameData/" + mv + ".mu")
        mesh = part.get("mesh")
        if mesh:
            cands.append(os.path.dirname(rel) + "/" + mesh)
        if not cands:
            cands.append(os.path.dirname(rel) + "/model.mu")
        rows = []
        for c in dict.fromkeys(cands):
            p = os.path.join(root, *c.split("/"))
            if os.path.isfile(p):
                data = open(p, "rb").read()
                rows.append((c, data.count(pat), data.count(want)))
            else:
                rows.append((c, None, None))
        if not any(r[1] is not None for r in rows):
            d = os.path.join(root, *os.path.dirname(rel).split("/"))
            sole = [f for f in os.listdir(d) if f.lower().endswith(".mu")]
            if len(sole) == 1:
                data = open(os.path.join(d, sole[0]), "rb").read()
                rows = [("%s/%s (named file absent; sole .mu in the directory)" % (os.path.dirname(rel), sole[0]),
                         data.count(pat), data.count(want))]
        hit = any(r[1] for r in rows)
        found_exact += 1 if hit else 0
        print("  %-18s %s" % (part.get("name"), "; ".join("%s exact=%s raw=%s" % r for r in rows)))
    print("intake parts with at least one exactly-named transform in a model file they reference: %s" % pct(found_exact, len(intakes)))

    print("\nFINAL: parse anomalies %d ; unexplained 'ntake' occurrences %d ; documented tolerances %d" % (
        len(anomalies), len(unexplained), len(tolerated)))


if __name__ == "__main__":
    main()