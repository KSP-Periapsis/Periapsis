"""craftsymmetrygeometry.py -- geometric census of `.craft` symmetry groups, for
01-config-container-format.md SS12.6.3.

SS12.6.1 establishes *that* `sym` lines form a fully-connected symmetry-group reference set and that
`symMethod` records Mirror/Radial per part. It says nothing about the geometry: given a group `sym` says
belongs together, what is the actual relationship between members' `pos` / `rot` values? This script answers
that with corpus measurements, not assumption:

  groups   build symmetry groups by union-find over `sym` lines; check the fully-connected-reference-set
           property holds exactly (not just pairwise); check symMethod consistency within a group; test
           whether group members share one immediate parent (via the same `link` connectivity oracle
           SS12.6.2.3 uses), broken out by Mirror vs Radial; report the legal group-size distribution by
           symMethod.
  frame    the parent-relative vs vessel-relative question, for every Mirror-majority size-2 group in the
           corpus (common parent or not -- `groups` mode shows most do NOT share one). Tests candidate
           reflection planes -- perpendicular to X/Y/Z, through either the shared origin or the first PART's
           own coordinate on that axis -- two ways: (a) directly on the RAW stored `pos` values (the
           "as-stored" frame) and (b) on `pos`/`rot` COMPOSED up the part tree from the first PART under the
           standard parent-then-child Unity-style transform convention (worldPos = parentPos + parentRot *
           localPos, worldRot = parentRot * localRot) -- the "composed/root" frame. Each file gets its own
           winning axis (a craft mirrors across whichever axis its own root-anchored plane fits), then the
           two frames are compared corpus-wide on equal footing. For `rot`, brute-forces every
           sign-pattern x component-permutation (384 candidates) separately for each winning axis value
           found in the corpus, reports the best per axis, and characterises what's left over by the
           relative-rotation angle between the predicted and actual quaternion (a spread would mean "no
           formula"; a spike at one value means a discrete ambiguity, not a wrong formula).
  radial   for Radial-majority groups, tests candidate rotation axes (the three local basis axes) by which
           axis keeps each member's coordinate along that axis nearly constant relative to the in-plane
           radius (a radial arrangement is planar perpendicular to its axis). Once an axis is chosen (per
           group), sorts members by angular position around the group centroid and checks the angular gaps
           against 360/N, then checks consecutive members' relative rotation (by quaternion) against the
           same 360/N step about the same axis, broken out by group size N.
  type     cross-tabulates `frame`'s per-file Mirror axis and `radial`'s per-group Radial axis
           against the craft's own file-scope `type` header (VAB/SPH -- outside any PART node, read
           separately from `parse_craft`'s per-part fields). Also spot-checks the SS12.6.1 `mir`
           outliers (`mir != 1,1,1`) that fall inside a Mirror pair tested here, against that pair's
           own rot formula from `frame`.
  all      everything above.

Never hardcodes an install path -- takes the reference install root as its first argument (the directory
containing Ships/). Uses only the stock `Ships/**/*.craft` corpus by default -- the audited 59-file / 2,578
part corpus SS12.6.1 used -- matching craftsymmetrycensus.py's scope. Pass `--all-corpus` as the last
argument to widen to every `.craft` file under the install root (the 220-file corpus SS12.6.2 used), the
same widening craftstagingfields.py supports via `subtree=`.

The connectivity oracle (directed `link` inverted to find each part's parent; BFS from the first `PART` node
over the undirected `link` + `srfN`-host graph to fill in parts `link` alone doesn't reach) is the same one
SS12.6.2.3 / craftstagingfields.py uses -- reimplemented here rather than imported, matching this project's
convention of self-contained analysis scripts.

Usage:
    python3 craftsymmetrygeometry.py <path-to-reference-install> [mode] [--all-corpus]
"""
import collections
import itertools
import math
import os
import re
import sys

# ------------------------------------------------------------------ corpus reading

def find_craft_files(install_root, all_corpus):
    if not all_corpus:
        ships_dir = os.path.join(install_root, "Ships")
        out = []
        for root, _dirs, fnames in os.walk(ships_dir):
            for fn in sorted(fnames):
                if fn.lower().endswith(".craft"):
                    out.append(os.path.join(root, fn))
        return sorted(out)
    out = []
    for root, _dirs, fnames in os.walk(install_root):
        for fn in sorted(fnames):
            if fn.lower().endswith(".craft"):
                out.append(os.path.join(root, fn))
    return sorted(out)


def split_parts(text):
    """Yield the raw body of each depth-0 PART node. Brace counting, not a regex (SS2.4)."""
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


def parse_vec(s, n):
    if s is None:
        return None
    parts = re.split(r"[,\s]+", s.strip())
    if len(parts) != n:
        return None
    try:
        return tuple(float(x) for x in parts)
    except ValueError:
        return None


def parse_craft(path):
    text = open(path, encoding="utf-8", errors="replace").read()
    parts = []
    for body in split_parts(text):
        p = {
            "id": pair(body, "part"),
            "pos": parse_vec(pair(body, "pos"), 3),
            "rot": parse_vec(pair(body, "rot"), 4),
            "link": pairs(body, "link"),
            "srfN": pairs(body, "srfN"),
            "attN": pairs(body, "attN"),
            "sym": pairs(body, "sym"),
            "symMethod": pair(body, "symMethod"),
            "mir": pair(body, "mir"),
        }
        parts.append(p)
    by_id = {p["id"]: p for p in parts}
    return parts, by_id


def craft_type(path):
    """File-scope `type` header pair (VAB/SPH), read directly since it sits outside any PART node."""
    text = open(path, encoding="utf-8", errors="replace").read()
    m = re.search(r"(?m)^[ \t]*type[ \t]*=[ \t]*(\S+)", text)
    return m.group(1) if m else None


def hosts(lines):
    return {s.split(",")[-1].strip().split("|")[0].strip() for s in lines}


def rooted_tree(parts, by_id):
    """Same oracle as SS12.6.2.3 / craftstagingfields.py: undirected link+srfN connectivity,
    BFS from the first PART node. Returns {child_id: parent_id_or_None}."""
    adj = collections.defaultdict(set)
    for p in parts:
        for c in p["link"]:
            if c in by_id:
                adj[p["id"]].add(c)
                adj[c].add(p["id"])
        for h in hosts(p["srfN"]):
            if h in by_id and h != p["id"]:
                adj[p["id"]].add(h)
                adj[h].add(p["id"])
    root = parts[0]["id"]
    par, seen = {root: None}, {root}
    dq = collections.deque([root])
    while dq:
        u = dq.popleft()
        for v in sorted(adj[u]):
            if v not in seen:
                seen.add(v)
                par[v] = u
                dq.append(v)
    return par


# ------------------------------------------------------------------ quaternion / vector math
# (x, y, z, w) convention throughout, matching the corpus's `rot = x,y,z,w` literal order (SS12.3).

def qmul(a, b):
    ax, ay, az, aw = a
    bx, by, bz, bw = b
    return (
        aw * bx + ax * bw + ay * bz - az * by,
        aw * by - ax * bz + ay * bw + az * bx,
        aw * bz + ax * by - ay * bx + az * bw,
        aw * bw - ax * bx - ay * by - az * bz,
    )


def qrotate(q, v):
    qx, qy, qz, qw = q
    vx, vy, vz = v
    tx = 2 * (qy * vz - qz * vy)
    ty = 2 * (qz * vx - qx * vz)
    tz = 2 * (qx * vy - qy * vx)
    return (
        vx + qw * tx + (qy * tz - qz * ty),
        vy + qw * ty + (qz * tx - qx * tz),
        vz + qw * tz + (qx * ty - qy * tx),
    )


def vadd(a, b):
    return (a[0] + b[0], a[1] + b[1], a[2] + b[2])


def vsub(a, b):
    return (a[0] - b[0], a[1] - b[1], a[2] - b[2])


def vnorm(a):
    n = math.sqrt(sum(c * c for c in a))
    return n


def compose_frame(parts, by_id, par):
    """Global pos/rot per part, composed from the first PART, Unity-style parent-then-child:
    worldPos = parentPos + parentRot * localPos ; worldRot = parentRot * localRot.
    Root part's own stored pos/rot are taken as already global (no parent to compose with)."""
    order = []
    children = collections.defaultdict(list)
    root = None
    for pid, pp in par.items():
        if pp is None:
            root = pid
        else:
            children[pp].append(pid)
    gpos, grot = {}, {}
    p0 = by_id[root]
    gpos[root] = p0["pos"]
    grot[root] = p0["rot"]
    dq = collections.deque([root])
    while dq:
        u = dq.popleft()
        for c in children.get(u, []):
            cp = by_id[c]
            if cp["pos"] is None or cp["rot"] is None or grot[u] is None or gpos[u] is None:
                gpos[c] = cp["pos"]
                grot[c] = cp["rot"]
            else:
                gpos[c] = vadd(gpos[u], qrotate(grot[u], cp["pos"]))
                grot[c] = qmul(grot[u], cp["rot"])
            dq.append(c)
    return gpos, grot


# ------------------------------------------------------------------ symmetry groups

def build_groups(parts, by_id):
    """Union-find over `sym` lines. Returns (groups, not_fully_connected) where `groups` is a list of
    frozensets of part ids, and `not_fully_connected` lists (group, part_id, expected_set, actual_set)
    for any member whose own `sym` list does not equal (group - {member})."""
    parent = {p["id"]: p["id"] for p in parts}

    def find(x):
        while parent[x] != x:
            parent[x] = parent[parent[x]]
            x = parent[x]
        return x

    def union(x, y):
        rx, ry = find(x), find(y)
        if rx != ry:
            parent[ry] = rx

    for p in parts:
        for s in p["sym"]:
            if s in by_id:
                union(p["id"], s)

    members = collections.defaultdict(set)
    for p in parts:
        if p["sym"]:
            members[find(p["id"])].add(p["id"])

    groups = [frozenset(v) for v in members.values() if len(v) > 1]

    not_fully_connected = []
    for g in groups:
        for m in g:
            expected = g - {m}
            actual = {s for s in by_id[m]["sym"] if s in by_id}
            if actual != expected:
                not_fully_connected.append((g, m, expected, actual))
    return groups, not_fully_connected


def group_method(g, by_id):
    """Majority symMethod within a group; returns (winner, is_unanimous, counter)."""
    c = collections.Counter(by_id[m]["symMethod"] for m in g)
    winner = c.most_common(1)[0][0]
    return winner, len(c) == 1, c


# ------------------------------------------------------------------ mode: groups

def mode_groups(files):
    total_groups = 0
    not_fc_total = 0
    size_by_method = collections.Counter()
    mixed_method_groups = 0
    common_parent = collections.Counter()  # (method, "same"/"different") -> n
    not_fc_examples = []
    mixed_examples = []
    diffparent_examples = []

    for f in files:
        parts, by_id = parse_craft(f)
        groups, not_fc = build_groups(parts, by_id)
        if not groups:
            continue
        par = rooted_tree(parts, by_id)
        total_groups += len(groups)
        not_fc_total += len(not_fc)
        for g, m, exp, act in not_fc[:3]:
            not_fc_examples.append((os.path.basename(f), sorted(g), m, sorted(exp), sorted(act)))
        for g in groups:
            method, unanimous, c = group_method(g, by_id)
            size_by_method[(method, len(g))] += 1
            if not unanimous:
                mixed_method_groups += 1
                if len(mixed_examples) < 8:
                    mixed_examples.append((os.path.basename(f), sorted(g), dict(c)))
            parents = {par.get(m) for m in g}
            same = len(parents) == 1
            common_parent[(method, "same parent" if same else "different parents")] += 1
            if not same and len(diffparent_examples) < 8:
                diffparent_examples.append((os.path.basename(f), sorted(g), method,
                                             {m: par.get(m) for m in g}))

    print("total symmetry groups (size >= 2):", total_groups)
    print("members whose own `sym` list != (group - self), i.e. not fully connected:", not_fc_total)
    for x in not_fc_examples[:8]:
        print("     not fully connected:", x)

    print()
    print("group size distribution by winning symMethod ((method, size) -> n groups):")
    for k, v in sorted(size_by_method.items()):
        print("     ", k, "->", v)

    print()
    print("groups with mixed symMethod across members (not unanimous):", mixed_method_groups,
          "of", total_groups)
    for x in mixed_examples:
        print("     mixed:", x)

    print()
    print("common-immediate-parent test, by winning symMethod:")
    for k in sorted(common_parent, key=str):
        print("     ", k, "->", common_parent[k])
    for method in ("Mirror", "Radial"):
        same = common_parent[(method, "same parent")]
        diff = common_parent[(method, "different parents")]
        if same + diff:
            print("     %s: %d of %d groups share one immediate parent" % (method, same, same + diff))
    for x in diffparent_examples:
        print("     different-parent example:", x)


# ------------------------------------------------------------------ mode: frame

AXES = (0, 1, 2)
AXIS_NAME = {0: "X", 1: "Y", 2: "Z"}


def reflects(p1, p2, axis, tol, plane=0.0):
    """Do p1/p2 reflect across the plane perpendicular to `axis` at coordinate `plane`?
    (other two coordinates equal; the axis coordinates are equidistant from `plane`.)"""
    others = [i for i in AXES if i != axis]
    if any(abs(p1[i] - p2[i]) > tol for i in others):
        return False
    return abs((p1[axis] + p2[axis]) - 2 * plane) <= tol


def qmatch(qa, qb, tol):
    # q and -q represent the same rotation; accept either sign.
    if all(abs(qa[i] - qb[i]) <= tol for i in range(4)):
        return True
    return all(abs(qa[i] + qb[i]) <= tol for i in range(4))


def qangle_deg(qa, qb):
    """Rotation angle (degrees, 0..180) of the quaternion that takes qa to qb: qb * conj(qa)."""
    an = qa if qa[3] >= 0 else tuple(-c for c in qa)
    bn = qb if qb[3] >= 0 else tuple(-c for c in qb)
    conj_a = (-an[0], -an[1], -an[2], an[3])
    rel = qmul(bn, conj_a)
    w = max(-1.0, min(1.0, abs(rel[3])))
    return math.degrees(2 * math.acos(w))


PERMS = list(itertools.permutations(range(4)))
SIGNS = list(itertools.product((1, -1), repeat=4))


def brute_force_rot_formula(pairs):
    """Search every (permutation, sign) pair -- 24 x 16 = 384 candidates -- for the transform of q1's
    components that best predicts q2, up to the quaternion double-cover (q == -q). Returns
    (perm, signs, n_fit)."""
    best = None
    for perm in PERMS:
        for signs in SIGNS:
            n_fit = 0
            for q1, q2 in pairs:
                pred = tuple(signs[i] * q1[perm[i]] for i in range(4))
                if qmatch(pred, q2, 0.02):
                    n_fit += 1
            if best is None or n_fit > best[2]:
                best = (perm, signs, n_fit)
    return best


def apply_formula(perm, signs, q):
    return tuple(signs[i] * q[perm[i]] for i in range(4))


def mode_frame(files, tolerances):
    # Every Mirror-majority size-2 group in the corpus, common parent or not -- the "groups" mode
    # finding that most Mirror pairs do NOT share a parent (370 of 576 stock) means the geometry
    # question can only be answered in a frame common to the whole vessel, so both hypotheses below
    # are tested craft-wide rather than restricted to shared-parent siblings.
    raw_pairs = []   # (p1_pos_raw, p2_pos_raw, p1_rot_raw, p2_rot_raw, root_pos_raw, fname, label)
    comp_pairs = []  # same, but pos/rot composed from the first PART; root's own composed pos == its raw pos
    skipped_missing = 0

    for f in files:
        fname = os.path.basename(f)
        parts, by_id = parse_craft(f)
        groups, _ = build_groups(parts, by_id)
        par = rooted_tree(parts, by_id)
        gpos, grot = compose_frame(parts, by_id, par)
        root_pos_raw = parts[0]["pos"]
        root_id = parts[0]["id"]
        for g in groups:
            if len(g) != 2:
                continue
            method, _, _ = group_method(g, by_id)
            if method != "Mirror":
                continue
            m1, m2 = sorted(g)
            p1, p2 = by_id[m1], by_id[m2]
            if p1["pos"] is None or p2["pos"] is None or p1["rot"] is None or p2["rot"] is None or root_pos_raw is None:
                skipped_missing += 1
                continue
            label = "%s: %s / %s" % (fname, m1, m2)
            raw_pairs.append((p1["pos"], p2["pos"], p1["rot"], p2["rot"], root_pos_raw, fname, label))
            if gpos[m1] is not None and gpos[m2] is not None and grot[m1] is not None and grot[m2] is not None:
                comp_pairs.append((gpos[m1], gpos[m2], grot[m1], grot[m2], gpos[root_id], fname, label))

    print("Mirror size-2 groups usable for the frame test (any parent relationship):", len(raw_pairs))
    print("   skipped (missing pos/rot):", skipped_missing)
    print()

    for tol in tolerances:
        print("=== tolerance %.4g ===" % tol)
        for frame_name, data in (("RAW (as stored)", raw_pairs), ("COMPOSED (root, via parent chain)", comp_pairs)):
            print("  frame:", frame_name, "-- n =", len(data))
            for axis in AXES:
                n_zero = sum(1 for p1, p2, _, _, _root, _fn, _lb in data if reflects(p1, p2, axis, tol, 0.0))
                n_root = sum(1 for p1, p2, _, _, root, _fn, _lb in data if reflects(p1, p2, axis, tol, root[axis]))
                print("     axis %s: offset-0 plane %d of %d ; offset-at-first-PART's-own-coord plane %d of %d"
                      % (AXIS_NAME[axis], n_zero, len(data), n_root, len(data)))
        print()

    # Per-file winning axis (root-anchored plane), then compare RAW vs COMPOSED corpus-wide on equal
    # footing: each frame gets to pick its own best axis per file, at a generous tolerance.
    fit_tol = 0.05

    def score_per_file(pairs_all):
        by_file = collections.defaultdict(list)
        for entry in pairs_all:
            by_file[entry[5]].append(entry)
        total = 0
        axis_choice = {}
        for fname, entries in by_file.items():
            fits = {a: sum(1 for p1, p2, _r1, _r2, root, _fn, _lb in entries
                           if reflects(p1, p2, a, fit_tol, root[a]))
                    for a in AXES}
            best_axis = max(fits, key=fits.get)
            axis_choice[fname] = best_axis
            total += fits[best_axis]
        return total, axis_choice

    raw_total, raw_axis_choice = score_per_file(raw_pairs)
    comp_total, _ = score_per_file(comp_pairs)
    print("per-file best axis, root-anchored plane, tol %.2g:" % fit_tol)
    print("   RAW frame:      %d of %d pos pairs fit" % (raw_total, len(raw_pairs)))
    print("   COMPOSED frame: %d of %d pos pairs fit" % (comp_total, len(comp_pairs)))
    print("   -> parent-relative composition is REFUTED as the storage frame; RAW wins decisively" if
          raw_total > comp_total * 2 else "   -> inconclusive")
    print()

    axis_dist = collections.Counter(raw_axis_choice.values())
    print("per-file winning axis distribution (RAW frame):", {AXIS_NAME[a]: n for a, n in axis_dist.items()})
    print()

    # rot: first, a single formula for the WHOLE corpus, ignoring which axis each file uses --
    # the baseline a reader would reach for before noticing the axis is per-craft (12.6.3.2).
    all_rot_pairs = [(r1, r2) for _p1, _p2, r1, r2, _root, _fn, _lb in raw_pairs]
    best_sign_only = None
    for signs in SIGNS:
        n_fit = sum(1 for q1, q2 in all_rot_pairs if qmatch(tuple(s * c for s, c in zip(signs, q1)), q2, 0.02))
        if best_sign_only is None or n_fit > best_sign_only[1]:
            best_sign_only = (signs, n_fit)
    best_perm_sign = brute_force_rot_formula(all_rot_pairs)
    print("rot: single global formula, axis-agnostic (baseline before conditioning on axis):")
    print("   best of 16 sign-only patterns:            signs=%s -> %d of %d"
          % (best_sign_only[0], best_sign_only[1], len(all_rot_pairs)))
    print("   best of 384 permutation+sign candidates:   perm=%s signs=%s -> %d of %d"
          % (best_perm_sign[0], best_perm_sign[1], best_perm_sign[2], len(all_rot_pairs)))
    print()

    # rot: brute-force the best (permutation, sign) formula separately for each axis value that
    # actually wins somewhere in the corpus, using only the pairs whose file uses that axis.
    by_axis_rot = collections.defaultdict(list)
    for p1, p2, r1, r2, root, fname, lbl in raw_pairs:
        axis = raw_axis_choice.get(fname)
        if axis is not None and reflects(p1, p2, axis, fit_tol, root[axis]):
            by_axis_rot[axis].append((r1, r2))

    print("rot: best (permutation, sign) formula per winning axis (384 candidates each, x,y,z,w indices):")
    formula_by_axis = {}
    for axis, pairs_rot in sorted(by_axis_rot.items()):
        perm, signs, n_fit = brute_force_rot_formula(pairs_rot)
        formula_by_axis[axis] = (perm, signs)
        print("   axis %s (n=%d): perm=%s signs=%s -> %d of %d exact"
              % (AXIS_NAME[axis], len(pairs_rot), perm, signs, n_fit, len(pairs_rot)))

    # apply each axis's own winning formula corpus-wide; characterise the residual by its angle.
    exact = 0
    residual_angles = collections.Counter()
    residual_examples = []
    for p1, p2, r1, r2, root, fname, lbl in raw_pairs:
        axis = raw_axis_choice.get(fname)
        if axis is None or axis not in formula_by_axis:
            continue
        perm, signs = formula_by_axis[axis]
        pred = apply_formula(perm, signs, r1)
        if qmatch(pred, r2, 0.02):
            exact += 1
        else:
            ang = qangle_deg(pred, r2)
            residual_angles[round(ang / 5) * 5] += 1
            if len(residual_examples) < 5:
                residual_examples.append((lbl, round(ang, 1)))
    print()
    print("applying each file's own axis formula corpus-wide: %d of %d exact (tol 0.02)"
          % (exact, len(raw_pairs)))
    print("residual-angle histogram, degrees rounded to nearest 5 (spread = no formula; a spike = a")
    print("discrete ambiguity, e.g. authored parts with N-fold rotational symmetry about their own axis):")
    print("   ", dict(sorted(residual_angles.items())))
    for x in residual_examples:
        print("     residual example:", x)

    return "raw", raw_axis_choice


# ------------------------------------------------------------------ mode: radial

def project(v, axis):
    others = [i for i in AXES if i != axis]
    return (v[others[0]], v[others[1]])


def mode_radial(files):
    """RAW (as-stored) pos/rot, per the `frame` mode's finding that composing through the part tree
    only makes the fit worse -- there is no parent-relative frame to compose through here either."""
    size_dist = collections.Counter()
    axis_wins = collections.Counter()
    common_parent_dist = collections.Counter()
    angle_fit = [0, 0]
    angle_examples = []
    radius_spread = []
    max_angle_dev = 0.0
    angle_devs = []
    rot_fit_by_n = collections.Counter()
    rot_total_by_n = collections.Counter()
    rot_examples = []

    for f in files:
        parts, by_id = parse_craft(f)
        groups, _ = build_groups(parts, by_id)
        par = rooted_tree(parts, by_id)

        for g in groups:
            method, _, _ = group_method(g, by_id)
            if method != "Radial":
                continue
            members = sorted(g)
            n = len(members)
            size_dist[n] += 1
            positions = {m: by_id[m]["pos"] for m in members}
            if any(v is None for v in positions.values()):
                continue
            parents = {par.get(m) for m in members}
            common_parent_dist["same parent" if len(parents) == 1 else "different parents"] += 1
            centroid = tuple(sum(positions[m][i] for m in members) / n for i in AXES)

            # pick the axis (of the 3 basis axes) with the smallest spread of the along-axis
            # coordinate relative to the in-plane radius -- a radial fan is planar.
            best_axis, best_ratio = None, None
            for a in AXES:
                vals = [positions[m][a] - centroid[a] for m in members]
                spread = (max(vals) - min(vals))
                radii = [vnorm(project(vsub(positions[m], centroid), a)) for m in members]
                mean_r = sum(radii) / n if n else 0
                ratio = spread / mean_r if mean_r > 1e-9 else float("inf")
                if best_ratio is None or ratio < best_ratio:
                    best_ratio, best_axis = ratio, a

            axis_wins[AXIS_NAME[best_axis]] += 1

            radii = [vnorm(project(vsub(positions[m], centroid), best_axis)) for m in members]
            mean_r = sum(radii) / n
            if mean_r > 1e-9:
                radius_spread.append((max(radii) - min(radii)) / mean_r)

            thetas = []
            for m in members:
                u, v = project(vsub(positions[m], centroid), best_axis)
                thetas.append((math.degrees(math.atan2(v, u)) % 360.0, m))
            thetas.sort()
            gaps = []
            for i in range(n):
                a0 = thetas[i][0]
                a1 = thetas[(i + 1) % n][0] + (360.0 if i == n - 1 else 0.0)
                gaps.append(a1 - a0)
            expected = 360.0 / n
            group_max_dev = max(abs(gap - expected) for gap in gaps)
            angle_devs.append(group_max_dev)
            max_angle_dev = max(max_angle_dev, group_max_dev)
            fits = group_max_dev <= 15.0
            angle_fit[0 if fits else 1] += 1
            if not fits and len(angle_examples) < 8:
                angle_examples.append((os.path.basename(f), n, [round(t, 1) for t, _ in thetas],
                                        [round(gp, 1) for gp in gaps], round(expected, 1)))

            # rot: relative rotation between angularly-adjacent members should be a rotation of
            # ~expected degrees about best_axis (basis unit vector).
            rots = {m: by_id[m]["rot"] for m in members}
            if not any(v is None for v in rots.values()):
                axis_vec = [0.0, 0.0, 0.0]
                axis_vec[best_axis] = 1.0
                for i in range(n):
                    m0, m1 = thetas[i][1], thetas[(i + 1) % n][1]
                    q0, q1 = rots[m0], rots[m1]
                    q0inv = (-q0[0], -q0[1], -q0[2], q0[3])
                    qrel = qmul(q1, q0inv)
                    w = max(-1.0, min(1.0, abs(qrel[3])))
                    ang = math.degrees(2 * math.acos(w))
                    xyz = qrel[:3]
                    s = vnorm(xyz)
                    if s > 1e-6:
                        axv = tuple(c / s for c in xyz)
                        dot = abs(sum(a * b for a, b in zip(axv, axis_vec)))
                        aligned = dot > 0.9
                    else:
                        aligned = ang < 1.0  # ~zero rotation: axis undefined, treat as aligned
                    ok_angle = abs(ang - expected) <= 15.0 or abs(ang - (360 - expected)) <= 15.0
                    rot_total_by_n[n] += 1
                    if aligned and ok_angle:
                        rot_fit_by_n[n] += 1
                    elif len(rot_examples) < 8:
                        rot_examples.append((os.path.basename(f), n, m0, m1,
                                              round(ang, 1), round(expected, 1), aligned))

    print("Radial group size distribution (winning symMethod == Radial):", dict(sorted(size_dist.items())))
    print("common-immediate-parent test:", dict(common_parent_dist))
    print()
    print("basis-axis wins (smallest along-axis spread relative to in-plane radius):", dict(axis_wins))
    if radius_spread:
        print("in-plane radius spread ((max-min)/mean) across groups: mean=%.6f, worst=%.4f, n=%d"
              % (sum(radius_spread) / len(radius_spread), max(radius_spread), len(radius_spread)))
    print()
    print("pos angular gaps match k*360/N within +-15 deg for every member: %d of %d groups"
          % (angle_fit[0], angle_fit[0] + angle_fit[1]))
    if angle_devs:
        sd = sorted(angle_devs)
        print("   max deviation from exact k*360/N across any group: %.4f deg" % max_angle_dev)
        print("   median deviation: %.6f deg ; p90 deviation: %.6f deg"
              % (sd[len(sd) // 2], sd[int(len(sd) * 0.9)]))
    for x in angle_examples:
        print("     angle mismatch:", x)
    print()
    print("rot: consecutive-member relative rotation matches axis+angle, by group size N:")
    for n in sorted(rot_total_by_n):
        print("     N=%-2d %d of %d edges" % (n, rot_fit_by_n[n], rot_total_by_n[n]))
    total_fit = sum(rot_fit_by_n.values())
    total_all = sum(rot_total_by_n.values())
    print("   total: %d of %d edges" % (total_fit, total_all))
    for x in rot_examples:
        print("     rot mismatch:", x)


# ------------------------------------------------------------------ mode: type
#
# Cross-tabulates the `frame` and `radial` modes' per-file/per-group winning axis against the
# craft's own file-scope `type` header (VAB/SPH, SS12.6 -- outside any PART node, so `parse_craft`
# does not carry it; read separately here via `craft_type`). Also spot-checks the SS12.6.1 `mir`
# outliers (7 corpus-wide `mir = 1,1,-1` parts) against whichever of those 7 fall inside a Mirror
# pair this module already tests, using the exact same per-file axis + rot formula `frame` derives.
# Self-contained (reimplements the axis/formula selection rather than importing `frame`'s locals),
# matching this file's existing connectivity-oracle convention.

def mode_type(files):
    # ---- Mirror: per-file winning axis (root-anchored plane, tol 0.05) x craft type ----
    raw_pairs = []
    for f in files:
        fname = os.path.basename(f)
        parts, by_id = parse_craft(f)
        groups, _ = build_groups(parts, by_id)
        root_pos_raw = parts[0]["pos"]
        for g in groups:
            if len(g) != 2:
                continue
            method, _, _ = group_method(g, by_id)
            if method != "Mirror":
                continue
            m1, m2 = sorted(g)
            p1, p2 = by_id[m1], by_id[m2]
            if p1["pos"] is None or p2["pos"] is None or p1["rot"] is None or p2["rot"] is None or root_pos_raw is None:
                continue
            raw_pairs.append((p1["pos"], p2["pos"], p1["rot"], p2["rot"], root_pos_raw, fname, m1, m2))

    fit_tol = 0.05
    by_file = collections.defaultdict(list)
    for e in raw_pairs:
        by_file[e[5]].append(e)
    axis_choice = {}
    for fname, entries in by_file.items():
        fits = {a: sum(1 for p1, p2, _r1, _r2, root, _fn, _m1, _m2 in entries if reflects(p1, p2, a, fit_tol, root[a]))
                for a in AXES}
        axis_choice[fname] = max(fits, key=fits.get)

    file_types = {os.path.basename(f): craft_type(f) for f in files}
    mirror_breakdown = collections.Counter((AXIS_NAME[axis_choice[fn]], file_types.get(fn)) for fn in axis_choice)
    print("Mirror per-file winning axis x craft type:")
    for k, v in sorted(mirror_breakdown.items()):
        print("  ", k, "->", v)
    print()

    # ---- Radial: per-group winning axis (same selection rule as `radial` mode) x craft type ----
    radial_breakdown = collections.Counter()
    for f in files:
        fname = os.path.basename(f)
        parts, by_id = parse_craft(f)
        groups, _ = build_groups(parts, by_id)
        for g in groups:
            method, _, _ = group_method(g, by_id)
            if method != "Radial":
                continue
            members = sorted(g)
            positions = {m: by_id[m]["pos"] for m in members}
            if any(v is None for v in positions.values()):
                continue
            centroid = tuple(sum(positions[m][i] for m in members) / len(members) for i in AXES)
            best_axis, best_ratio = None, None
            for a in AXES:
                vals = [positions[m][a] - centroid[a] for m in members]
                spread = max(vals) - min(vals)
                radii = [vnorm(project(vsub(positions[m], centroid), a)) for m in members]
                mean_r = sum(radii) / len(members) if radii else 0
                ratio = spread / mean_r if mean_r > 1e-9 else float("inf")
                if best_ratio is None or ratio < best_ratio:
                    best_ratio, best_axis = ratio, a
            radial_breakdown[(AXIS_NAME[best_axis], file_types.get(fname))] += 1
    print("Radial per-group winning axis x craft type:")
    for k, v in sorted(radial_breakdown.items()):
        print("  ", k, "->", v)
    print()

    # ---- mir spot-check: the 7 corpus-wide `mir != 1,1,1` parts (SS12.6.1) that fall inside a
    # Mirror pair tested here, against that pair's own axis + rot formula (same brute force as
    # `frame`'s rot section, reapplied only to the pairs that matter).
    by_axis_rot = collections.defaultdict(list)
    for p1, p2, r1, r2, root, fname, m1, m2 in raw_pairs:
        axis = axis_choice.get(fname)
        if axis is not None and reflects(p1, p2, axis, fit_tol, root[axis]):
            by_axis_rot[axis].append((r1, r2))
    formula_by_axis = {}
    for axis, pr in by_axis_rot.items():
        perm, signs, _n = brute_force_rot_formula(pr)
        formula_by_axis[axis] = (perm, signs)

    mir_by_id = {}
    for f in files:
        _parts, by_id = parse_craft(f)
        for pid, p in by_id.items():
            mir_by_id[pid] = p["mir"]

    print("mir spot-check: SS12.6.1's 7 `mir != 1,1,1` parts, restricted to those inside a Mirror pair tested here:")
    n_total_outliers = sum(1 for v in mir_by_id.values() if v and v.strip() != "1,1,1")
    print("   total mir != 1,1,1 parts corpus-wide:", n_total_outliers)
    for p1, p2, r1, r2, root, fname, m1, m2 in raw_pairs:
        mir1, mir2 = mir_by_id.get(m1), mir_by_id.get(m2)
        if not ((mir1 and mir1.strip() != "1,1,1") or (mir2 and mir2.strip() != "1,1,1")):
            continue
        axis = axis_choice.get(fname)
        perm, signs = formula_by_axis[axis]
        pred = apply_formula(perm, signs, r1)
        match = qmatch(pred, r2, 0.02)
        ang = qangle_deg(pred, r2)
        print("   %s: %s (mir=%s) / %s (mir=%s) -> rot match=%s (residual %.1f deg)"
              % (fname, m1, mir1, m2, mir2, match, ang))


# ------------------------------------------------------------------ main

def main():
    if len(sys.argv) < 2:
        print(__doc__)
        sys.exit(1)
    install_root = sys.argv[1]
    argv = sys.argv[2:]
    all_corpus = "--all-corpus" in argv
    argv = [a for a in argv if a != "--all-corpus"]
    mode = argv[0] if argv else "all"

    files = find_craft_files(install_root, all_corpus)
    if not files:
        print("no .craft files found under", install_root)
        sys.exit(2)
    print("corpus: %d .craft files (%s)\n" % (len(files), "all install" if all_corpus else "stock Ships/**"))

    if mode in ("groups", "all"):
        print("=== groups ===")
        mode_groups(files)
        print()
    if mode in ("frame", "all"):
        print("=== frame ===")
        mode_frame(files, (0.001, 0.01, 0.05, 0.2))
        print()
    if mode in ("radial", "all"):
        print("=== radial ===")
        mode_radial(files)
        print()
    if mode in ("type", "all"):
        print("=== type ===")
        mode_type(files)
        print()


if __name__ == "__main__":
    main()
