"""ecmodulecensus.py -- electric-charge key census over part configs for plan 076.

Scans every .cfg under a GameData directory, parses PART nodes (recursive brace parser, nested
nodes kept), and reports with denominators:

  - Per target MODULE (solar panels, generators, command, reaction wheels, lights, data transmitters,
    active radiators, resource converters): how many PARTs carry it, every top-level key with its
    value distribution, and every nested node name with its keys and value distributions.
  - Engine PROPELLANT nodes naming ElectricCharge (ratio distribution), per engine module name.
  - Part-level RESOURCE nodes named ElectricCharge (amount / maxAmount distributions).

Parts under a directory named zDeprecated are counted separately ("deprecated") so the live set's
denominators are clean. ModuleManager patch nodes (@PART, +PART) are not parts and are ignored.

Never hardcodes an install path -- takes the GameData directory as its one required argument.

Usage:
    python ecmodulecensus.py <path-to-GameData> [--values N]
"""
import collections
import os
import re
import sys

POWERISH_KEY = re.compile(r"(power|charge|electric|^ec|resourceAmount|resourceCost|consumption)", re.I)

TARGET_MODULES = [
    "ModuleDeployableSolarPanel",
    "ModuleSolarPanel",
    "ModuleGenerator",
    "ModuleCommand",
    "ModuleReactionWheel",
    "ModuleLight",
    "ModuleColorChanger",
    "ModuleDataTransmitter",
    "ModuleActiveRadiator",
    "ModuleResourceConverter",
    "ModuleResourceHarvester",
    "ModuleWheelMotor",
    "ModuleWheelMotorSteering",
    "ModuleScienceConverter",
    "ModuleScienceLab",
    "ModuleScienceExperiment",
    "ModuleAlternator",
    "ModuleSAS",
    "ModuleDockingNode",
]
ENGINE_MODULES = ["ModuleEngines", "ModuleEnginesFX", "ModuleEnginesRF"]


# ------------------------------------------------------------------ parsing

class Node:
    __slots__ = ("name", "pairs", "children")

    def __init__(self, name):
        self.name = name
        self.pairs = []      # (key, value) in order
        self.children = []   # Node

    def values(self, key):
        return [v for k, v in self.pairs if k == key]

    def first(self, key):
        vals = self.values(key)
        return vals[0] if vals else None


def strip_comment(line):
    i = line.find("//")
    return line if i < 0 else line[:i]


def parse_cfg(text):
    """Return a root Node. Handles 'NAME {' on one line or 'NAME' then '{', and '}' anywhere."""
    root = Node("<root>")
    stack = [root]
    pending = None
    for raw in text.splitlines():
        line = strip_comment(raw).strip()
        while line:
            if line.startswith("{"):
                node = Node(pending if pending is not None else "")
                stack[-1].children.append(node)
                stack.append(node)
                pending = None
                line = line[1:].strip()
                continue
            if line.startswith("}"):
                if len(stack) > 1:
                    stack.pop()
                pending = None
                line = line[1:].strip()
                continue
            brace = min([i for i in (line.find("{"), line.find("}")) if i >= 0], default=-1)
            head = line if brace < 0 else line[:brace]
            rest = "" if brace < 0 else line[brace:]
            head = head.strip()
            if head:
                if "=" in head:
                    k, v = head.split("=", 1)
                    stack[-1].pairs.append((k.strip(), v.strip()))
                    pending = None
                else:
                    pending = head
            line = rest.strip()
    return root


def iter_parts(gamedata):
    for dirpath, _dirs, files in os.walk(gamedata):
        for fn in files:
            if not fn.lower().endswith(".cfg"):
                continue
            path = os.path.join(dirpath, fn)
            try:
                with open(path, encoding="utf-8-sig", errors="replace") as f:
                    root = parse_cfg(f.read())
            except OSError:
                continue
            deprecated = "zdeprecated" in path.replace("\\", "/").lower()
            for node in root.children:
                if node.name == "PART":
                    yield path, deprecated, node


# ------------------------------------------------------------------ reporting

def fmt_dist(counter, limit):
    items = counter.most_common()
    shown = ", ".join("%s x%d" % (v if v != "" else "''", n) for v, n in items[:limit])
    more = "" if len(items) <= limit else " ... (+%d distinct)" % (len(items) - limit)
    return shown + more


def main(argv):
    if len(argv) < 2:
        print(__doc__)
        return 2
    gamedata = argv[1]
    limit = 12
    if "--values" in argv:
        limit = int(argv[argv.index("--values") + 1])
    if not os.path.isdir(gamedata):
        print("not a directory: " + gamedata)
        return 2

    totals = collections.Counter()
    # module -> stats
    mod_parts = collections.defaultdict(set)
    mod_instances = collections.Counter()
    mod_keys = collections.defaultdict(lambda: collections.defaultdict(collections.Counter))
    mod_nested = collections.defaultdict(lambda: collections.defaultdict(lambda: collections.defaultdict(collections.Counter)))
    mod_nested_count = collections.defaultdict(collections.Counter)
    ec_prop = collections.defaultdict(collections.Counter)
    ec_prop_parts = collections.defaultdict(list)
    res_amount = collections.Counter()
    res_max = collections.Counter()
    res_parts = 0
    res_partial = 0
    gen_rows = []
    other_parts = collections.defaultdict(set)
    other_hits = collections.defaultdict(collections.Counter)

    for path, deprecated, part in iter_parts(gamedata):
        bucket = "deprecated" if deprecated else "live"
        totals[bucket] += 1
        if deprecated:
            continue
        pname = part.first("name") or "?"
        for res in part.children:
            if res.name == "RESOURCE" and res.first("name") == "ElectricCharge":
                res_parts += 1
                res_amount[res.first("amount") or "(none)"] += 1
                res_max[res.first("maxAmount") or "(none)"] += 1
                try:
                    if float(res.first("amount")) < float(res.first("maxAmount")):
                        res_partial += 1
                except (TypeError, ValueError):
                    pass
        for mod in part.children:
            if mod.name != "MODULE":
                continue
            mname = mod.first("name") or "?"
            if mname not in TARGET_MODULES and mname not in ENGINE_MODULES:
                hits = []
                for k, v in mod.pairs:
                    if v == "ElectricCharge" or POWERISH_KEY.search(k):
                        hits.append("%s=%s" % (k, v))
                for child in mod.children:
                    for k, v in child.pairs:
                        if v == "ElectricCharge" or POWERISH_KEY.search(k):
                            hits.append("[%s] %s=%s" % (child.name, k, v))
                    if any(v == "ElectricCharge" for _k, v in child.pairs):
                        for k, v in child.pairs:
                            if k != "name":
                                hits.append("[%s] %s=%s" % (child.name, k, v))
                if hits:
                    other_parts[mname].add(pname)
                    for h in set(hits):
                        other_hits[mname][h] += 1
            if mname == "ModuleGenerator":
                for out in mod.children:
                    if out.name == "OUTPUT_RESOURCE":
                        gen_rows.append("%s: %s %s/s (isAlwaysActive=%s, isGroundFixture=%s)" % (
                            pname, out.first("name"), out.first("rate"), mod.first("isAlwaysActive"),
                            mod.first("isGroundFixture")))
            if mname in TARGET_MODULES:
                mod_parts[mname].add(pname)
                mod_instances[mname] += 1
                for k, v in mod.pairs:
                    if k != "name":
                        mod_keys[mname][k][v] += 1
                for child in mod.children:
                    mod_nested_count[mname][child.name] += 1
                    for k, v in child.pairs:
                        mod_nested[mname][child.name][k][v] += 1
            if mname in ENGINE_MODULES:
                for prop in mod.children:
                    if prop.name == "PROPELLANT" and prop.first("name") == "ElectricCharge":
                        ec_prop[mname][prop.first("ratio") or "(none)"] += 1
                        ec_prop_parts[mname].append(pname)

    print("PART nodes: live %d, deprecated %d (deprecated excluded below)" % (totals["live"], totals["deprecated"]))
    print()
    for mname in TARGET_MODULES:
        n = len(mod_parts[mname])
        print("== %s: %d parts of %d, %d instances" % (mname, n, totals["live"], mod_instances[mname]))
        if n == 0:
            print()
            continue
        if n <= 8:
            print("  parts: " + ", ".join(sorted(mod_parts[mname])))
        for k, dist in sorted(mod_keys[mname].items()):
            print("  %-28s present %3d/%d : %s" % (k, sum(dist.values()), mod_instances[mname], fmt_dist(dist, limit)))
        for child, cnt in sorted(mod_nested_count[mname].items()):
            print("  [%s] in %d/%d instances" % (child, cnt, mod_instances[mname]))
            for k, dist in sorted(mod_nested[mname][child].items()):
                print("    %-26s present %3d : %s" % (k, sum(dist.values()), fmt_dist(dist, limit)))
        print()

    print("== Other modules naming ElectricCharge or a power-like key (not targeted above)")
    for mname in sorted(other_parts):
        parts = sorted(other_parts[mname])
        print("  %s: %d parts (%s)" % (mname, len(parts), ", ".join(parts[:8]) + (" ..." if len(parts) > 8 else "")))
        print("    " + fmt_dist(other_hits[mname], limit))
    print()
    print("== ModuleGenerator outputs, per part")
    for row in gen_rows:
        print("  " + row)
    print()
    print("== Engine PROPELLANT ElectricCharge")
    for mname in ENGINE_MODULES:
        if ec_prop[mname]:
            print("  %s: %d instances (%s) ratio: %s" % (mname, sum(ec_prop[mname].values()),
                  ", ".join(sorted(set(ec_prop_parts[mname]))), fmt_dist(ec_prop[mname], limit)))
    print()
    print("== Part RESOURCE ElectricCharge: %d nodes over %d live parts" % (res_parts, totals["live"]))
    print("  amount    : " + fmt_dist(res_amount, limit))
    print("  maxAmount : " + fmt_dist(res_max, limit))
    print("  amount < maxAmount: %d of %d" % (res_partial, res_parts))
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv))
