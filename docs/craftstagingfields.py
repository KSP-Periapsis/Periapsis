"""craftstagingfields.py -- census and hypothesis tests for the six per-part staging fields
(istg, resPri-adjacent dstg, sidx, sqor, sepI, attm) documented in
01-config-container-format.md SS12.6.2.

Every claim in SS12.6.2 is reproduced by one of the modes below. Nothing here reads a loader;
the predictions are built only from connectivity already specified in SS3.4 / SS7.1 / SS12.6
(`link`, `attN`, `srfN`, `sym`) plus the `MODULE { name = ... }` list each `.craft` PART already
carries.

Modes:
    census    field presence, value distributions, exact key emission order, tree sanity
    attm      attach-mode test (three independent framings, see SS12.6.2)
    dstg      decoupler-segment-ordinal prediction
    sep       sepI prediction (decoupler/clamp anchor + docking-node increment)
    icons     sqor "active in stage" test and sidx per-stage ordering test
    istg      stage-index structure and the activation-direction argument
    dump SUB  per-part table for every craft whose path contains SUB
    all       everything except dump

Never hardcodes an install path -- takes the reference install root as its first argument
(the directory containing Ships/).

Usage:
    python3 craftstagingfields.py <path-to-reference-install> [mode] [arg]
"""
import collections
import os
import re
import sys

FIELDS = ("istg", "dstg", "sidx", "sqor", "sepI", "attm")

# Parts that jettison the sub-assembly hanging below them when their stage fires.
# Derived, not assumed: the `dstg` mode's parity table isolates exactly this set (modules that
# occur only on odd-`dstg` parts), and adding or removing any member degrades the fit (SS12.6.2).
DECOUPLERS = frozenset({"ModuleDecouple", "ModuleAnchoredDecoupler"})

# Detaches itself rather than a sub-assembly. Anchors sepI on the carrying part only.
SELF_RELEASE = frozenset({"LaunchClamp"})

# Cuts the craft into separately-controllable pieces without being a staged separation.
DOCKING = frozenset({"ModuleDockingNode", "ModuleGrappleNode"})

# Shroud/bay parts that enclose a sub-assembly. They count as segment boundaries for `dstg`
# but NOT as separation anchors for `sepI` -- see the falsification note in SS12.6.2.
FAIRINGS = frozenset({"ModuleProceduralFairing", "ModuleServiceModule"})

# Modules that give the part something to do when its stage is activated.
STAGE_ACTIONS = frozenset(
    DECOUPLERS | SELF_RELEASE | FAIRINGS
    | {"ModuleEngines", "ModuleEnginesFX", "MultiModeEngine", "ModuleParachute"}
)


# ------------------------------------------------------------------ corpus reading

def find_craft_files(install_root, subtree=None):
    """Every `.craft` file under the install root (the whole corpus, not just Ships/).

    `subtree` restricts to paths containing that fragment, e.g. "Ships" for the stock
    VAB/SPH set only.
    """
    out = []
    for root, _dirs, fnames in os.walk(install_root):
        for fn in sorted(fnames):
            if fn.lower().endswith(".craft"):
                p = os.path.join(root, fn)
                if subtree is None or subtree.lower() in p.lower().replace("\\", "/"):
                    out.append(p)
    return sorted(out)


def area(path):
    """Coarse corpus area label, so anomaly counts can be attributed."""
    q = path.replace("\\", "/").lower()
    if "/contracts/prebuiltcraft/" in q:
        return "GameData PrebuiltCraft (contracts)"
    if "/missions/" in q:
        return "GameData Missions"
    if "/subassemblies/" in q:
        return "save Subassemblies"
    if "/saves/" in q:
        return "save Ships (incl. modded saves)"
    if "/squadexpansion/" in q:
        return "GameData expansion Ships"
    if "/tutorials/" in q:
        return "GameData Tutorials"
    return "stock Ships/VAB + Ships/SPH"


def split_parts(text):
    """Yield the raw body of each depth-0 PART node.

    Brace counting, not a regex: SS2.4 warns that braces are tokens, not lines.
    """
    lines = text.splitlines()
    i, n = 0, len(lines)
    while i < n:
        if lines[i].strip() == "PART":
            j = i + 1
            while j < n and lines[j].strip() == "":
                j += 1
            if j < n and lines[j].strip().startswith("{"):
                depth, body, k = 0, [], j
                while k < n:
                    depth += lines[k].count("{") - lines[k].count("}")
                    body.append(lines[k])
                    k += 1
                    if depth == 0:
                        break
                yield "\n".join(body)
                i = k
                continue
        i += 1


def pair(body, key):
    m = re.search(r"(?m)^[ \t]*%s[ \t]*=[ \t]*(.*?)[ \t]*$" % re.escape(key), body)
    return m.group(1) if m else None


def pairs(body, key):
    return re.findall(r"(?m)^[ \t]*%s[ \t]*=[ \t]*(.*?)[ \t]*$" % re.escape(key), body)


def parse_craft(path):
    text = open(path, encoding="utf-8", errors="replace").read()
    parts = []
    for body in split_parts(text):
        p = {
            "id": pair(body, "part"),
            # `name` directly inside a MODULE node; RESOURCE nodes also use `name`, hence the anchor.
            "modules": set(re.findall(
                r"(?ms)^[ \t]*MODULE[ \t]*\r?\n[ \t]*\{[ \t]*\r?\n[ \t]*name[ \t]*=[ \t]*(\S+)", body)),
            "link": pairs(body, "link"),
            "srfN": pairs(body, "srfN"),
            "attN": pairs(body, "attN"),
            "sym": pairs(body, "sym"),
            "order": [m.group(1) for m in re.finditer(r"(?m)^[ \t]*(\w+)[ \t]*=", body)],
            "body": body,
        }
        for f in FIELDS:
            v = pair(body, f)
            p[f] = int(v) if v is not None and re.fullmatch(r"-?\d+", v) else None
        parts.append(p)
    by_id = {p["id"]: p for p in parts}
    return parts, by_id


def hosts(lines):
    """Part ids named on the far side of `attN` / `srfN` lines (drops the offset suffix)."""
    return {s.split(",")[-1].strip().split("|")[0].strip() for s in lines}


def link_parents(parts, by_id):
    """Parent per `link` direction only: a part lists its children, never its parent."""
    par = {}
    for p in parts:
        for c in p["link"]:
            if c in by_id and c not in par:
                par[c] = p["id"]
    return par


def rooted_tree(parts, by_id):
    """Undirected connectivity, oriented by breadth-first search from the FIRST PART node.

    The first PART is the root: it is the `link`-tree root in 58 of 59 files, and rooting
    there rather than at the `link` root is what makes `dstg` and `sepI` come out (SS12.6.2).
    """
    adj = collections.defaultdict(set)
    for p in parts:
        for c in p["link"]:
            if c in by_id:
                adj[p["id"]].add(c); adj[c].add(p["id"])
        for h in hosts(p["srfN"]):
            if h in by_id and h != p["id"]:
                adj[p["id"]].add(h); adj[h].add(p["id"])
    root = parts[0]["id"]
    par, order, seen = {root: None}, [root], {root}
    dq = collections.deque([root])
    while dq:
        u = dq.popleft()
        for v in sorted(adj[u]):
            if v not in seen:
                seen.add(v); par[v] = u; order.append(v); dq.append(v)
    return par, order, len(seen)


# ------------------------------------------------------------------ predictions

def predict_dstg(parts, by_id, par, order):
    out = {}
    for u in order:
        p, q = by_id[u], par[u]
        self_dec = 1 if p["modules"] & (DECOUPLERS | FAIRINGS) else 0
        if q is None:
            out[u] = self_dec
        else:
            out[u] = out[q] + (1 if by_id[q]["modules"] & (DECOUPLERS | FAIRINGS) else 0) + self_dec
    return out


def predict_sepI(parts, by_id, par, order):
    out = {}
    for u in order:
        p, q = by_id[u], par[u]
        if q is None:
            out[u] = p["istg"]
        elif p["modules"] & (DECOUPLERS | SELF_RELEASE):
            out[u] = p["istg"]
        elif p["modules"] & DOCKING:
            out[u] = out[q] + 1
        else:
            out[u] = out[q]
    return out


# ------------------------------------------------------------------ modes

def mode_census(files):
    total = 0
    present = collections.Counter()
    vals = {f: collections.Counter() for f in FIELDS}
    runs = collections.Counter()
    roots = collections.Counter()
    disconnected = 0
    for f in files:
        parts, by = parse_craft(f)
        roots[sum(1 for p in parts if p["id"] not in link_parents(parts, by))] += 1
        _par, _order, nseen = rooted_tree(parts, by)
        if nseen != len(parts):
            disconnected += 1
        for p in parts:
            total += 1
            for k in FIELDS:
                if p[k] is not None:
                    present[k] += 1
                    vals[k][p[k]] += 1
            ks = p["order"]
            if "istg" in ks and "attm" in ks:
                i, j = ks.index("istg"), ks.index("attm")
                runs[tuple(ks[i:j + 1])] += 1
    print("craft files scanned:", len(files))
    print("total PART blocks:", total)
    print("parentless parts per file, by `link` direction:", dict(roots))
    print("files whose connectivity graph is disconnected:", disconnected)
    for k in FIELDS:
        print("  %-5s present %d of %d; top values: %s" % (
            k, present[k], total, ", ".join("%s=%d" % (v, c) for v, c in vals[k].most_common(10))))
    print("contiguous key run from `istg` to `attm`:")
    for seq, c in runs.most_common():
        print("    %d -> %s" % (c, " ".join(seq)))


def mode_attm(files):
    # (a) presence of an srfN line at all
    simple = collections.Counter()
    # (b) unambiguous buckets: exactly one of srfN / attN present
    bucket = collections.Counter()
    bucket_ex = collections.Counter()
    # (c) decisive: how the `link` parent is named on the child side
    dec = collections.Counter()
    dec_ex = collections.Counter()
    for f in files:
        parts, by = parse_craft(f)
        lp = link_parents(parts, by)
        for p in parts:
            simple[(1 if p["srfN"] else 0, p["attm"])] += 1
            key = (bool(p["srfN"]), bool(p["attN"]))
            bucket[(key, p["attm"])] += 1
            if key == (True, False) and p["attm"] != 1:
                bucket_ex[os.path.basename(f)] += 1
            if key == (False, True) and p["attm"] != 0:
                bucket_ex[os.path.basename(f)] += 1
            q = lp.get(p["id"])
            if q is None:
                dec[("root", p["attm"])] += 1
                continue
            insrf, inatt = q in hosts(p["srfN"]), q in hosts(p["attN"])
            kind = ("parent via srfN" if insrf and not inatt else
                    "parent via attN" if inatt and not insrf else
                    "parent in both" if insrf and inatt else "parent in neither")
            dec[(kind, p["attm"])] += 1
            if kind == "parent via srfN" and p["attm"] != 1:
                dec_ex[(os.path.basename(f), "srfN parent, attm=0")] += 1
            if kind == "parent via attN" and p["attm"] != 0:
                dec_ex[(os.path.basename(f), "attN parent, attm=1")] += 1

    print("(a) attm vs `does the part carry any srfN line`  (hasSrfN, attm) -> n")
    for k in sorted(simple):
        print("     ", k, "->", simple[k])
    print("     agree: %d of %d" % (simple[(0, 0)] + simple[(1, 1)], sum(simple.values())))

    print("(b) unambiguous buckets  ((hasSrfN, hasAttN), attm) -> n")
    for k in sorted(bucket, key=str):
        print("     ", k, "->", bucket[k])
    ok = bucket[((True, False), 1)] + bucket[((False, True), 0)]
    allb = ok + bucket[((True, False), 0)] + bucket[((False, True), 1)]
    print("     agree: %d of %d unambiguous parts;  exceptions %s" % (ok, allb, dict(bucket_ex)))

    print("(c) decisive: mode of the edge to the `link` parent  (kind, attm) -> n")
    for k in sorted(dec, key=str):
        print("     ", k, "->", dec[k])
    ok = dec[("parent via srfN", 1)] + dec[("parent via attN", 0)]
    allc = ok + dec[("parent via srfN", 0)] + dec[("parent via attN", 1)]
    print("     agree: %d of %d decidable edges;  exceptions %s" % (ok, allc, dict(dec_ex)))
    print("     roots: %s" % {k[1]: v for k, v in dec.items() if k[0] == "root"})


def mode_dstg(files):
    ok = bad = 0
    fails = collections.Counter(); ex = []
    parity = collections.Counter()
    edges = collections.Counter()
    for f in files:
        parts, by = parse_craft(f)
        par, order, _ = rooted_tree(parts, by)
        pred = predict_dstg(parts, by, par, order)
        for u in order:
            p, q = by[u], par[u]
            isdec = bool(p["modules"] & (DECOUPLERS | FAIRINGS))
            parity[("decoupler" if isdec else "other", "odd" if p["dstg"] % 2 else "even")] += 1
            if q is not None:
                edges[(bool(by[q]["modules"] & (DECOUPLERS | FAIRINGS)), isdec,
                       p["dstg"] - by[q]["dstg"])] += 1
            if pred[u] == p["dstg"]:
                ok += 1
            else:
                bad += 1
                fails[area(f) + " / " + os.path.basename(f)] += 1
                if len(ex) < 8:
                    ex.append((os.path.basename(f), u, "pred", pred[u], "actual", p["dstg"]))
    print("dstg parity vs decoupler-ness:", {"%s/%s" % k: v for k, v in sorted(parity.items())})
    print("parent->child dstg deltas (parentIsDecoupler, childIsDecoupler, delta) -> n")
    for k in sorted(edges):
        print("     ", k, "->", edges[k])
    good = sum(v for (a, b, d), v in edges.items() if d == (1 if a else 0) + (1 if b else 0))
    print("differential rule delta == [parentIsDecoupler] + [childIsDecoupler]: %d of %d edges"
          % (good, sum(edges.values())))
    print("absolute prediction (rooted at the first PART): %d of %d parts" % (ok, ok + bad))
    print("   worst files:", dict(fails.most_common(10)))
    for x in ex:
        print("     ", x)


def mode_sep(files):
    """Two separate claims, deliberately kept apart (SS12.6.2).

    (1) the STRUCTURE of sepI -- it is one value per separation group, propagated down the
        tree, reset at every decoupler/clamp and incremented at every docking node. This is
        root-independent and is measured per edge.
    (2) the VALUE at each anchor -- nominally the anchor's own `istg`, but a cached copy that
        goes stale when staging is edited. Measured as the per-file offset distribution.
    """
    ANCHOR = DECOUPLERS | SELF_RELEASE
    edge = collections.Counter(); edge_ex = collections.Counter()
    dockdelta = collections.Counter()
    absolute = [0, 0]; abs_ex = collections.Counter()
    perfile = collections.Counter(); offsets = collections.Counter(); mixed = []
    rootbase = collections.Counter()
    for f in files:
        parts, by = parse_craft(f)
        par, order, _ = rooted_tree(parts, by)
        pred = predict_sepI(parts, by, par, order)
        rootbase[parts[0]["sepI"] - parts[0]["istg"]] += 1
        for u in order:
            p, q = by[u], par[u]
            if q is not None:
                if p["modules"] & ANCHOR:
                    kind = "anchor (reset)"; want = None
                elif p["modules"] & DOCKING:
                    kind = "docking"; want = by[q]["sepI"] + 1
                    dockdelta[p["sepI"] - by[q]["sepI"]] += 1
                else:
                    kind = "plain (inherit)"; want = by[q]["sepI"]
                if want is not None:
                    edge[(kind, "holds" if p["sepI"] == want else "fails")] += 1
                    if p["sepI"] != want:
                        edge_ex[area(f) + " / " + os.path.basename(f)] += 1
            if pred[u] == p["sepI"]:
                absolute[0] += 1
            else:
                absolute[1] += 1
                abs_ex[area(f) + " / " + os.path.basename(f)] += 1
        ds = collections.Counter()
        for u in order:
            p = by[u]
            if p["modules"] & ANCHOR:
                ds[p["sepI"] - p["istg"]] += 1
                offsets[p["sepI"] - p["istg"]] += 1
        if not ds:
            perfile["no anchor part in the craft"] += 1
        elif len(ds) == 1:
            perfile["one offset for the whole file: %+d" % list(ds)[0]] += 1
        else:
            perfile["mixed offsets within one file"] += 1
            mixed.append((area(f) + " / " + os.path.basename(f), dict(ds)))
    print("(1) structure -- per-edge propagation rule:")
    for k in sorted(edge, key=str):
        print("      %-18s %s -> %d" % (k[0], k[1], edge[k]))
    tot = sum(edge.values()); good = sum(v for k, v in edge.items() if k[1] == "holds")
    print("      holds on %d of %d edges where the rule predicts a value" % (good, tot))
    print("      exceptions by file:", dict(edge_ex.most_common(12)))
    print("      sepI(dockingNode) - sepI(parent):", dict(sorted(dockdelta.items())))
    print("      root part sepI - root part istg:", dict(sorted(rootbase.items())))
    print("(2) value -- sepI(anchor) - istg(anchor):")
    print("      global histogram:", dict(sorted(offsets.items())))
    for k, v in sorted(perfile.items(), key=lambda x: -x[1]):
        print("      %-38s %d" % (k, v))
    for m in mixed:
        print("      mixed:", m)
    print("(3) absolute prediction from the tree alone: %d of %d parts"
          % (absolute[0], absolute[0] + absolute[1]))
    print("      worst files:", dict(abs_ex.most_common(10)))


def mode_icons(files):
    sq = collections.Counter(); sq_ex = collections.Counter()
    cross = collections.Counter()
    contig = [0, 0]; contig_ex = []
    share = collections.Counter(); share_ex = []
    extra = collections.Counter()
    for f in files:
        parts, _ = parse_craft(f)
        for p in parts:
            want = p["istg"] if (p["istg"] >= 0 and (p["modules"] & STAGE_ACTIONS)) else -1
            if want == p["sqor"]:
                sq["as predicted"] += 1
            else:
                sq["mismatch"] += 1
                sq_ex[os.path.basename(f)] += 1
            cross[("sidx>=0" if p["sidx"] >= 0 else "sidx=-1",
                   "sqor>=0" if p["sqor"] >= 0 else "sqor=-1")] += 1
            if p["sidx"] >= 0 and p["sqor"] == -1:
                extra[os.path.basename(f)] += 1
        per = collections.defaultdict(list)
        for p in parts:
            if p["sqor"] >= 0:
                per[p["istg"]].append(p)
        for stage, ps in per.items():
            idxs = sorted({p["sidx"] for p in ps})
            if idxs == list(range(len(idxs))):
                contig[0] += 1
            else:
                contig[1] += 1
                contig_ex.append((os.path.basename(f), stage, idxs))
            byi = collections.defaultdict(list)
            for p in ps:
                byi[p["sidx"]].append(p)
            for i, grp in byi.items():
                if len(grp) == 1:
                    share["singleton"] += 1
                    continue
                ids = {p["id"] for p in grp}
                sib = all(ids - {p["id"]} <= set(p["sym"]) for p in grp)
                share["shared by symmetry siblings" if sib else "shared by NON-siblings"] += 1
                if not sib:
                    share_ex.append((os.path.basename(f), stage, i, sorted(ids)))
    print("sqor == istg when the part carries a stage-action module (else -1):", dict(sq))
    print("   mismatches by file:", dict(sq_ex))
    print("sidx x sqor:", {"%s & %s" % k: v for k, v in sorted(cross.items())})
    print("sidx over parts with sqor>=0: (file,istg) groups contiguous 0..k: %d of %d"
          % (contig[0], contig[0] + contig[1]))
    for x in contig_ex:
        print("     non-contiguous:", x)
    print("sidx sharing within one stage:", dict(share))
    for x in share_ex:
        print("     shared by non-siblings:", x)
    print("parts with sidx>=0 but sqor==-1, by file:", dict(extra))


def mode_istg(files):
    minmax = collections.Counter()
    contig = [0, 0]; gaps = []
    covered = [0, 0]; cov_ex = []
    clamp = collections.Counter(); clamp_ex = []
    eng = [0, 0]; eng_ex = []
    for f in files:
        parts, by = parse_craft(f)
        par, order, _ = rooted_tree(parts, by)
        istgs = [p["istg"] for p in parts]
        mx = max(istgs)
        minmax[(min(istgs), mx)] += 1
        if mx >= 0:
            used = {i for i in istgs if i >= 0}
            if used == set(range(mx + 1)):
                contig[0] += 1
            else:
                contig[1] += 1
                gaps.append((os.path.basename(f), sorted(used), mx))
            active = {p["istg"] for p in parts if p["sqor"] >= 0 and p["istg"] >= 0}
            if active == set(range(mx + 1)):
                covered[0] += 1
            else:
                covered[1] += 1
                cov_ex.append((os.path.basename(f), mx, sorted(active)))
        for p in parts:
            if p["modules"] & SELF_RELEASE:
                clamp["istg == max" if p["istg"] == mx else
                      "istg == max-1" if p["istg"] == mx - 1 else "lower still"] += 1
                if p["istg"] < mx - 1:
                    clamp_ex.append((os.path.basename(f), p["id"], p["istg"], mx))
            if p["modules"] & {"ModuleEngines", "ModuleEnginesFX"}:
                cur = par[p["id"]]
                while cur is not None:
                    if by[cur]["modules"] & DECOUPLERS:
                        if p["istg"] >= by[cur]["istg"]:
                            eng[0] += 1
                        else:
                            eng[1] += 1
                            eng_ex.append((os.path.basename(f), p["id"], p["istg"],
                                           by[cur]["id"], by[cur]["istg"]))
                        break
                    cur = par[cur]
    print("(min istg, max istg) per file:", dict(sorted(minmax.items())))
    print("non-negative istg values form a contiguous 0..max: %d of %d files with any staged part"
          % (contig[0], contig[0] + contig[1]))
    for g in gaps:
        print("     gap:", g)
    print("every stage 0..max holds at least one part with sqor>=0: %d of %d files"
          % (covered[0], covered[0] + covered[1]))
    for c in cov_ex:
        print("     uncovered:", c)
    print("launch clamp istg relative to the craft max:", dict(clamp))
    for c in clamp_ex:
        print("     ", c)
    print("engine istg >= nearest ancestor decoupler istg: %d of %d" % (eng[0], eng[0] + eng[1]))
    for e in eng_ex:
        print("     ", e)


def mode_dump(files, target):
    t = target.lower().replace("\\", "/")
    for f in files:
        if t not in f.lower().replace("\\", "/"):
            continue
        parts, by = parse_craft(f)
        par, order, _ = rooted_tree(parts, by)
        pd, ps = predict_dstg(parts, by, par, order), predict_sepI(parts, by, par, order)
        print("==", f)
        print("%3s %-40s %5s%5s%5s%5s%5s%5s  %5s%5s  %-40s %s"
              % ("#", "part", "istg", "dstg", "sidx", "sqor", "sepI", "attm",
                 "d^", "s^", "parent", "staging modules"))
        for i, u in enumerate(order):
            p = by[u]
            mods = sorted(p["modules"] & (DECOUPLERS | SELF_RELEASE | DOCKING | FAIRINGS))
            print("%3d %-40s %5d%5d%5d%5d%5d%5d  %5d%5d  %-40s %s"
                  % (i, u, p["istg"], p["dstg"], p["sidx"], p["sqor"], p["sepI"], p["attm"],
                     pd[u], ps[u], str(par[u]), ",".join(mods)))


def main():
    if len(sys.argv) < 2:
        print(__doc__)
        sys.exit(1)
    install_root = sys.argv[1]
    mode = sys.argv[2] if len(sys.argv) > 2 else "all"
    subtree = None
    if mode.startswith("subtree="):                     # e.g. subtree=Ships census
        subtree = mode.split("=", 1)[1]
        mode = sys.argv[3] if len(sys.argv) > 3 else "all"
    files = find_craft_files(install_root, subtree)
    if not files:
        print("no .craft files found under", install_root)
        sys.exit(2)
    byarea = collections.Counter(area(f) for f in files)
    print("corpus: %d .craft files -- %s\n" % (len(files), dict(byarea.most_common())))
    if mode == "dump":
        mode_dump(files, sys.argv[-1])
        return
    for name, fn in (("census", mode_census), ("attm", mode_attm), ("dstg", mode_dstg),
                     ("sep", mode_sep), ("icons", mode_icons), ("istg", mode_istg)):
        if mode in (name, "all"):
            print("=== %s ===" % name)
            fn(files)
            print()


if __name__ == "__main__":
    main()
