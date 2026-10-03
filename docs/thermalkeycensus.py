"""thermalkeycensus.py -- PART-anchored census of the thermal PART keys, for 09-simulation-core.md SS2.7.1.

Plan 070 step A. Counts, over every top-level PART node in GameData/**/*.cfg:
  - how many PART nodes carry each thermal key as a direct pair (not inside a MODULE or other child),
  - the value distribution (effective value per 01 SS2.2: text after the first '=', cut at the first '//', trimmed),
  - how many of those lines carry a trailing '//' comment, and what the comment text looks like,
  - PART nodes lacking maxTemp, by name.
Also prints the thermal keys of the top-level Physics.cfg (values only).

Reads only the bytes of the shipped .cfg files. Never hardcodes an install path -- takes the
reference-install root as its one argument.

Usage:
    python thermalkeycensus.py <path-to-install-root>
"""
import os
import re
import sys
from collections import Counter, defaultdict

KEYS = ["maxTemp", "skinMaxTemp", "emissiveConstant", "thermalMassModifier",
        "heatConductivity", "heatProduction", "skinInternalConductionMult"]
PHYSICS_KEYS = ["machTemperatureScalar", "machTemperatureVelocityExponent", "thermalMaxIntegrationWarp",
                "analyticLerpRateSkin", "analyticLerpRateInternal", "newtonianConvectionFactorBase",
                "newtonianConvectionFactorTotal", "convectionFactorSplashed"]


def strip_line(raw):
    """(key, value, comment) for a pair line, per 01 SS2.2; None for a non-pair line."""
    if "=" not in raw:
        return None
    key, rest = raw.split("=", 1)
    comment = None
    if "//" in rest:
        rest, comment = rest.split("//", 1)
        comment = comment.strip()
    return key.strip(), rest.strip(), comment


MODULE_KEYS = ["heatProduction"]


def parts_in(path):
    """Yield (part name, {key: [(value, comment)]}) for each top-level PART node in a file.
    Keys in MODULE_KEYS are also collected from depth-2 child nodes, keyed '<child name>.<module name>.<key>'."""
    with open(path, encoding="utf-8-sig", errors="replace") as f:
        lines = f.read().splitlines()
    depth = 0
    in_part = False
    pending = None
    name = None
    pairs = defaultdict(list)
    child = None
    child_name = None
    for raw in lines:
        line = raw.strip()
        # A bare node name, possibly followed by '{' on the same line, possibly with a trailing comment.
        code = line.split("//", 1)[0].strip() if "=" not in line else line
        if "=" not in line:
            opens = code.count("{")
            closes = code.count("}")
            word = code.replace("{", "").replace("}", "").strip()
            if word:
                pending = word
            for _ in range(opens):
                depth += 1
                if depth == 1 and pending == "PART":
                    in_part = True
                    name = None
                    pairs = defaultdict(list)
                if depth == 2 and in_part:
                    child = pending
                    child_name = None
                pending = None
            for _ in range(closes):
                if depth == 1 and in_part:
                    yield name, pairs
                    in_part = False
                depth -= 1
            continue
        parsed = strip_line(raw)
        if parsed is None:
            continue
        key, value, comment = parsed
        if in_part and depth == 2 and key == "name" and child_name is None:
            child_name = value
        if in_part and depth == 2 and key in MODULE_KEYS:
            pairs[f"{child}.{child_name}.{key}"].append((value, comment))
        if in_part and depth == 1:
            if key == "name" and name is None:
                name = value
            if key in KEYS:
                pairs[key].append((value, comment))


def main(root):
    gamedata = os.path.join(root, "GameData")
    part_count = 0
    files_with_part = 0
    have = Counter()
    values = defaultdict(Counter)
    commented = Counter()
    comment_forms = defaultdict(Counter)
    unparseable = Counter()
    multi = Counter()
    lacking_maxtemp = []
    skin_lower = 0
    skin_both = 0
    for dirpath, _, files in os.walk(gamedata):
        for fn in files:
            if not fn.lower().endswith(".cfg"):
                continue
            path = os.path.join(dirpath, fn)
            found = False
            for name, pairs in parts_in(path):
                found = True
                part_count += 1
                for key in KEYS:
                    entries = pairs.get(key)
                    if not entries:
                        continue
                    have[key] += 1
                    if len(entries) > 1:
                        multi[key] += 1
                    value, comment = entries[0]
                    values[key][value] += 1
                    try:
                        float(value)
                    except ValueError:
                        unparseable[key] += 1
                    if comment is not None:
                        commented[key] += 1
                        comment_forms[key][re.sub(r"[0-9.]+", "N", comment)] += 1
                if "maxTemp" not in pairs:
                    lacking_maxtemp.append(name or "(unnamed) " + os.path.relpath(path, root))
                if "maxTemp" in pairs and "skinMaxTemp" in pairs:
                    skin_both += 1
                    try:
                        if float(pairs["skinMaxTemp"][0][0]) < float(pairs["maxTemp"][0][0]):
                            skin_lower += 1
                    except ValueError:
                        pass
            if found:
                files_with_part += 1

    print(f"PART nodes: {part_count} in {files_with_part} files")
    for key in KEYS:
        print(f"\n== {key}: {have[key]} of {part_count} PART nodes; {commented[key]} with a trailing '//' comment; "
              f"{unparseable[key]} unparseable; {multi[key]} with the key more than once")
        for v, n in values[key].most_common(12):
            print(f"   {v!r:>12} x{n}")
        if len(values[key]) > 12:
            print(f"   ... {len(values[key])} distinct values")
        for form, n in comment_forms[key].most_common(5):
            print(f"   comment form {form!r} x{n}")
    module_keys = Counter()
    module_values = defaultdict(Counter)
    for dirpath, _, files in os.walk(gamedata):
        for fn in files:
            if fn.lower().endswith(".cfg"):
                for _, pairs in parts_in(os.path.join(dirpath, fn)):
                    for k, entries in pairs.items():
                        if "." in k:
                            module_keys[k] += 1
                            module_values[k][entries[0][0]] += 1
    print(f"\n== keys inside depth-2 child nodes (child.module-name.key: PART nodes), of {part_count}")
    for k, n in module_keys.most_common():
        print(f"   {k}: {n}; values {dict(module_values[k].most_common(8))}")
    print(f"\nskinMaxTemp and maxTemp both present: {skin_both}; skinMaxTemp lower: {skin_lower}")
    print(f"\nPART nodes lacking maxTemp: {len(lacking_maxtemp)}")
    for n in sorted(lacking_maxtemp):
        print("   " + n)

    physics = os.path.join(root, "Physics.cfg")
    print("\n== Physics.cfg thermal keys")
    if os.path.exists(physics):
        with open(physics, encoding="utf-8-sig", errors="replace") as f:
            for raw in f:
                parsed = strip_line(raw)
                if parsed and parsed[0] in PHYSICS_KEYS:
                    print(f"   {parsed[0]} = {parsed[1]}")
    else:
        print("   (absent)")


if __name__ == "__main__":
    if len(sys.argv) != 2:
        print(__doc__)
        sys.exit(2)
    main(sys.argv[1])
