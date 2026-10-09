"""intakecensus.py -- air-intake and air-breathing engine census over part configs for plan 091.

Scans every .cfg under a GameData directory, parses PART nodes (recursive brace parser, nested
nodes kept), and reports with denominators:

  - Every PART carrying ModuleResourceIntake: each key of that module with its value, and the
    part-level RESOURCE nodes (name, amount, maxAmount) on the same part.
  - Every engine module (ModuleEngines / ModuleEnginesFX) whose PROPELLANT list names IntakeAir:
    its keys (maxThrust, useVelCurve, useAtmCurve, atmChangeFlow, ...), its PROPELLANT ratios, and
    the full key lists of its atmosphereCurve / velCurve / atmCurve nodes.
  - Distributions of every ModuleResourceIntake key across the live set.

Parts under a directory named zDeprecated are reported separately ("deprecated") so the live set's
denominators are clean. ModuleManager patch nodes (@PART, +PART) are not parts and are ignored.

Never hardcodes an install path -- takes the GameData directory as its one required argument.

Usage:
    python intakecensus.py <path-to-GameData>
"""
import collections
import os
import sys


def tokenize(text):
    out = []
    for raw in text.splitlines():
        line = raw.split("//", 1)[0].strip()
        if not line:
            continue
        # Split braces that share a line with other content.
        buf = ""
        for ch in line:
            if ch in "{}":
                if buf.strip():
                    out.append(buf.strip())
                out.append(ch)
                buf = ""
            else:
                buf += ch
        if buf.strip():
            out.append(buf.strip())
    return out


def parse(tokens, i=0):
    """Return (node, next_index). node = {'values': [(k, v)], 'nodes': [(name, node)]}."""
    node = {"values": [], "nodes": []}
    pending_name = None
    while i < len(tokens):
        t = tokens[i]
        if t == "{":
            child, i = parse(tokens, i + 1)
            node["nodes"].append((pending_name or "", child))
            pending_name = None
            continue
        if t == "}":
            return node, i + 1
        if "=" in t:
            k, v = t.split("=", 1)
            node["values"].append((k.strip(), v.strip()))
            pending_name = None
        else:
            pending_name = t
        i += 1
    return node, i


def value(node, key):
    for k, v in node["values"]:
        if k == key:
            return v
    return None


def values(node, key):
    return [v for k, v in node["values"] if k == key]


def children(node, name):
    return [c for n, c in node["nodes"] if n == name]


def main():
    if len(sys.argv) != 2:
        print(__doc__)
        sys.exit(2)
    root = sys.argv[1]
    intakes = []      # (deprecated, partName, file, module, resources)
    engines = []      # (deprecated, partName, file, module)
    parts_total = collections.Counter()
    for dirpath, _, files in os.walk(root):
        deprecated = "zDeprecated" in dirpath.split(os.sep)
        for f in files:
            if not f.lower().endswith(".cfg"):
                continue
            path = os.path.join(dirpath, f)
            try:
                text = open(path, encoding="utf-8-sig", errors="replace").read()
            except OSError:
                continue
            top, _ = parse(tokenize(text))
            for name, part in top["nodes"]:
                if name != "PART":
                    continue
                parts_total["deprecated" if deprecated else "live"] += 1
                pname = value(part, "name") or "?"
                rel = os.path.relpath(path, root)
                for mod in children(part, "MODULE"):
                    mname = value(mod, "name")
                    if mname == "ModuleResourceIntake":
                        res = [(value(r, "name"), value(r, "amount"), value(r, "maxAmount"))
                               for r in children(part, "RESOURCE")]
                        intakes.append((deprecated, pname, rel, mod, res))
                    if mname in ("ModuleEngines", "ModuleEnginesFX"):
                        props = [value(p, "name") for p in children(mod, "PROPELLANT")]
                        if "IntakeAir" in props:
                            engines.append((deprecated, pname, rel, mod))

    print("PART nodes: live %d, deprecated %d" % (parts_total["live"], parts_total["deprecated"]))
    live_intakes = [x for x in intakes if not x[0]]
    print("\n== ModuleResourceIntake: %d live parts, %d deprecated ==" % (len(live_intakes), len(intakes) - len(live_intakes)))
    keydist = collections.defaultdict(collections.Counter)
    for dep, pname, rel, mod, res in intakes:
        tag = " (deprecated)" if dep else ""
        print("\n-- %s%s  [%s]" % (pname, tag, rel))
        for k, v in mod["values"]:
            print("   %s = %s" % (k, v))
            if not dep:
                keydist[k][v] += 1
        for n, c in mod["nodes"]:
            print("   node %s: %s" % (n, "; ".join("%s=%s" % kv for kv in c["values"])))
        for r in res:
            print("   RESOURCE name=%s amount=%s maxAmount=%s" % r)
    print("\n== ModuleResourceIntake key distributions over %d live parts ==" % len(live_intakes))
    for k in sorted(keydist):
        total = sum(keydist[k].values())
        print("  %-24s present on %d/%d: %s" % (k, total, len(live_intakes),
              ", ".join("%s x%d" % (v, n) for v, n in keydist[k].most_common())))

    live_eng = [x for x in engines if not x[0]]
    print("\n== Engine modules burning IntakeAir: %d live, %d deprecated ==" % (len(live_eng), len(engines) - len(live_eng)))
    for dep, pname, rel, mod in engines:
        tag = " (deprecated)" if dep else ""
        print("\n-- %s%s  [%s]  module=%s engineID=%s" % (pname, tag, rel, value(mod, "name"), value(mod, "engineID")))
        for k in ("maxThrust", "minThrust", "useVelCurve", "useAtmCurve", "atmChangeFlow",
                  "useEngineResponseTime", "engineAccelerationSpeed", "engineDecelerationSpeed",
                  "flameoutEffectName", "EngineType", "engineType", "throttleLocked"):
            v = value(mod, k)
            if v is not None:
                print("   %s = %s" % (k, v))
        for p in children(mod, "PROPELLANT"):
            print("   PROPELLANT %s" % "; ".join("%s=%s" % kv for kv in p["values"]))
        for curve in ("atmosphereCurve", "velCurve", "atmCurve", "thrustVelocityCurve"):
            for c in children(mod, curve):
                print("   %s:" % curve)
                for key in values(c, "key"):
                    print("      key = %s" % key)


if __name__ == "__main__":
    main()
