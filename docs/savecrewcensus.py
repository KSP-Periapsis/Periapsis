"""savecrewcensus.py -- census of crew data in save files, for 01-config-container-format.md SS12.9.

Periapsis plan 071a step 1. Over every .sfs under the install's saves/ tree:
  - where ROSTER nodes sit (node path) and how many KERBAL children they hold,
  - which pairs and child nodes a KERBAL carries, with "N of M KERBAL" denominators and the value
    distributions of the enumerated keys (gender, type, trait, state, suit),
  - PART `crew = <name>` lines: how many PART nodes carry them, per-part counts,
  - VESSEL `type` values, and for `type = EVA` vessels: PART count and PART names,
  - two falsification tests, both on bytes only:
      (a) every `crew =` name resolves to a KERBAL `name` in the same file's ROSTER;
      (b) a KERBAL whose state is Assigned is aboard exactly one PART somewhere in the file, and a
          KERBAL that is aboard is Assigned (state <-> occupancy).

Reads only the shipped save bytes. Takes the install root as its one argument; never hardcodes it.

Usage:
    python savecrewcensus.py <path-to-install-root>
"""
import os
import sys
from collections import Counter, defaultdict


class Node:
    __slots__ = ("name", "pairs", "children")

    def __init__(self, name):
        self.name = name
        self.pairs = []
        self.children = []

    def values(self, key):
        return [v for k, v in self.pairs if k == key]


def parse(path):
    """Parse a config file into a root Node, per 01 SS2: pairs split at the first '=', '//' stripped from values."""
    root = Node("<root>")
    stack = [root]
    pending = None
    with open(path, encoding="utf-8-sig", errors="replace") as f:
        for raw in f:
            line = raw.strip()
            if not line:
                continue
            if "=" in line:
                key, value = line.split("=", 1)
                if "//" in value:
                    value = value.split("//", 1)[0]
                stack[-1].pairs.append((key.strip(), value.strip()))
                continue
            code = line.split("//", 1)[0].strip()
            for token in code.replace("{", " { ").replace("}", " } ").split():
                if token == "{":
                    node = Node(pending or "")
                    stack[-1].children.append(node)
                    stack.append(node)
                    pending = None
                elif token == "}":
                    if len(stack) > 1:
                        stack.pop()
                else:
                    pending = token
    return root


def walk(node, path=()):
    yield node, path
    for child in node.children:
        yield from walk(child, path + (child.name,))


def main(root):
    saves = []
    for dirpath, _, files in os.walk(os.path.join(root, "saves")):
        for fn in files:
            if fn.lower().endswith(".sfs"):
                saves.append(os.path.join(dirpath, fn))
    saves.sort()

    roster_paths = Counter()
    files_with_roster = 0
    kerbal_count = 0
    kerbal_pairs = Counter()
    kerbal_children = Counter()
    enums = defaultdict(Counter)
    part_count = 0
    parts_with_crew = 0
    crew_per_part = Counter()
    vessel_types = Counter()
    eva_parts = Counter()
    eva_part_counts = Counter()
    crew_lines = 0
    crew_resolved = 0
    assigned_total = 0
    assigned_aboard_once = 0
    aboard_total = 0
    aboard_assigned = 0
    state_when_aboard = Counter()

    for path in saves:
        tree = parse(path)
        rosters = [(n, p) for n, p in walk(tree) if n.name == "ROSTER"]
        if rosters:
            files_with_roster += 1
        names = {}
        for node, p in rosters:
            roster_paths["/".join(p)] += 1
            for k in node.children:
                if k.name != "KERBAL":
                    continue
                kerbal_count += 1
                for key in {kk for kk, _ in k.pairs}:
                    kerbal_pairs[key] += 1
                for child in {c.name for c in k.children}:
                    kerbal_children[child] += 1
                for key in ("gender", "type", "trait", "state", "suit"):
                    for v in k.values(key)[:1]:
                        enums[key][v] += 1
                nm = k.values("name")
                if nm:
                    names[nm[0]] = k.values("state")[0] if k.values("state") else None

        aboard = Counter()
        for node, p in walk(tree):
            if node.name == "VESSEL":
                types = node.values("type")
                vessel_types[types[0] if types else "(none)"] += 1
                parts = [c for c in node.children if c.name == "PART"]
                if types and types[0] == "EVA":
                    eva_part_counts[len(parts)] += 1
                    for part in parts:
                        eva_parts[(part.values("name") or ["?"])[0]] += 1
                for part in parts:
                    part_count += 1
                    crew = part.values("crew")
                    if crew:
                        parts_with_crew += 1
                    crew_per_part[len(crew)] += 1
                    for c in crew:
                        crew_lines += 1
                        aboard[c] += 1
                        if c in names:
                            crew_resolved += 1

        for nm, state in names.items():
            if state == "Assigned":
                assigned_total += 1
                if aboard.get(nm, 0) == 1:
                    assigned_aboard_once += 1
        for nm, n in aboard.items():
            aboard_total += 1
            state = names.get(nm)
            state_when_aboard[state] += 1
            if state == "Assigned":
                aboard_assigned += 1

    print(f"save files: {len(saves)}; with a ROSTER node: {files_with_roster}")
    for p, n in roster_paths.most_common():
        print(f"   ROSTER at {p}: {n}")
    print(f"\nKERBAL nodes: {kerbal_count}")
    print("pairs (KERBAL nodes carrying the key, of all KERBAL):")
    for k, n in kerbal_pairs.most_common():
        print(f"   {k}: {n} of {kerbal_count}")
    print("child nodes:")
    for k, n in kerbal_children.most_common():
        print(f"   {k}: {n} of {kerbal_count}")
    for key, counter in enums.items():
        print(f"values of {key}: {dict(counter.most_common())}")
    print(f"\nPART nodes in VESSELs: {part_count}; with at least one crew line: {parts_with_crew}")
    print(f"crew lines per PART: {dict(sorted(crew_per_part.items()))}")
    print(f"VESSEL type values: {dict(vessel_types.most_common())}")
    print(f"EVA vessels by PART count: {dict(eva_part_counts)}; their PART names: {dict(eva_parts.most_common())}")
    print(f"\n(a) crew lines resolving to a ROSTER KERBAL name in the same file: {crew_resolved} of {crew_lines}")
    print(f"(b) Assigned KERBALs aboard exactly one PART: {assigned_aboard_once} of {assigned_total}; "
          f"crew names aboard whose KERBAL state is Assigned: {aboard_assigned} of {aboard_total}; "
          f"state of aboard names: {dict(state_when_aboard.most_common())}")


if __name__ == "__main__":
    if len(sys.argv) != 2:
        print(__doc__)
        sys.exit(2)
    main(sys.argv[1])
