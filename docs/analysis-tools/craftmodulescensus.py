"""craftmodulescensus.py -- per-MODULE key census over stock .craft files for plan 075.

Scans every .craft file under a reference install's Ships/ directory and reports, with
denominators:

  - For MODULE blocks named ModuleDeployableSolarPanel, ModuleDeployableAntenna,
    ModuleDeployableRadiator: every key and its value distribution.
  - For MODULE blocks named ModuleEngines, ModuleEnginesFX: every key and its value
    distribution (thrust-limit key in particular).
  - For instance RESOURCE nodes: every key, and how often amount < maxAmount.

Never hardcodes an install path -- takes the reference install root as its one required
argument (the directory containing Ships/).

Usage:
    python3 craftmodulescensus.py <path-to-reference-install>
"""
import collections
import os
import re
import sys

DEPLOYABLE_MODULES = frozenset({
    "ModuleDeployableSolarPanel",
    "ModuleDeployableAntenna",
    "ModuleDeployableRadiator",
})

ENGINE_MODULES = frozenset({
    "ModuleEngines",
    "ModuleEnginesFX",
})

ALL_TARGET_MODULES = DEPLOYABLE_MODULES | ENGINE_MODULES


# ------------------------------------------------------------------ corpus reading

def find_craft_files(install_root):
    """Every .craft file under Ships/ within the install root."""
    out = []
    ships_dir = os.path.join(install_root, "Ships")
    if not os.path.isdir(ships_dir):
        return out
    for root, _dirs, fnames in os.walk(ships_dir):
        for fn in fnames:
            if fn.lower().endswith(".craft"):
                out.append(os.path.join(root, fn))
    return sorted(out)


def extract_node_bodies(text, node_name):
    """Brace-depth extraction of every top-level node with the given name.

    Returns list of (name_field_or_None, body_text) tuples.
    Handles MODULE { name = Foo ... } and RESOURCE { name = Bar ... }.
    """
    out = []
    pattern = re.compile(
        r"(?m)^[ \t]*" + re.escape(node_name) + r"[ \t]*\r?\n[ \t]*\{",
    )
    for m in pattern.finditer(text):
        brace_start = m.end() - 1
        depth = 1
        j = brace_start + 1
        n = len(text)
        while j < n and depth > 0:
            if text[j] == "{":
                depth += 1
            elif text[j] == "}":
                depth -= 1
            j += 1
        body = text[brace_start + 1:j - 1]
        name_m = re.search(r"(?m)^[ \t]*name[ \t]*=[ \t]*(\S+)", body)
        out.append((name_m.group(1) if name_m else None, body))
    return out


def parse_pairs(body):
    """Extract all key=value pairs from a node body (top-level only, not nested nodes)."""
    pairs = []
    for line in body.splitlines():
        stripped = line.strip()
        if stripped.startswith("//") or not stripped:
            continue
        m = re.match(r"(\w+)\s*=\s*(.*)", stripped)
        if m:
            key = m.group(1)
            val = m.group(2).strip()
            pairs.append((key, val))
    return pairs


def split_parts(text):
    """Yield the raw body of each depth-0 PART node."""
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


# ------------------------------------------------------------------ analysis

def analyse():
    if len(sys.argv) != 2:
        print(__doc__)
        sys.exit(1)

    install_root = sys.argv[1]
    files = find_craft_files(install_root)
    if not files:
        print("no .craft files found under", os.path.join(install_root, "Ships"))
        sys.exit(2)

    print("craft files scanned:", len(files))

    total_parts = 0
    parts_with_any_target_module = 0

    # module_name -> key -> Counter(value)
    module_keys = collections.defaultdict(lambda: collections.defaultdict(lambda: collections.Counter()))
    # module_name -> part count
    module_part_count = collections.Counter()

    # RESOURCE census
    resource_key_values = collections.defaultdict(lambda: collections.Counter())
    resource_part_count = 0
    resource_parts_partial = 0  # amount < maxAmount
    resource_nodes_total = 0

    for f in files:
        text = open(f, encoding="utf-8", errors="replace").read()
        for part_body in split_parts(text):
            total_parts += 1
            part_has_target = False

            for target in ALL_TARGET_MODULES:
                for mod_name, mod_body in extract_node_bodies(part_body, "MODULE"):
                    if mod_name != target:
                        continue
                    part_has_target = True
                    module_part_count[target] += 1
                    for key, val in parse_pairs(mod_body):
                        module_keys[target][key][val] += 1

            if part_has_target:
                parts_with_any_target_module += 1

            for res_name, res_body in extract_node_bodies(part_body, "RESOURCE"):
                if res_name is None:
                    continue
                resource_nodes_total += 1
                resource_part_count += 1
                pairs = parse_pairs(res_body)
                amount = None
                max_amount = None
                for key, val in pairs:
                    resource_key_values[key][val] += 1
                    if key == "amount":
                        try:
                            amount = float(val)
                        except ValueError:
                            pass
                    elif key == "maxAmount":
                        try:
                            max_amount = float(val)
                        except ValueError:
                            pass
                if amount is not None and max_amount is not None and amount < max_amount:
                    resource_parts_partial += 1

    print("total PART blocks:", total_parts)
    print("parts with at least one target MODULE:", parts_with_any_target_module)
    print()

    for mod_name in sorted(ALL_TARGET_MODULES):
        count = module_part_count.get(mod_name, 0)
        print("=== %s  (%d parts, %.1f%% of %d) ===" % (
            mod_name, count,
            100.0 * count / total_parts if total_parts else 0,
            total_parts))
        if count == 0:
            print("  (not found in corpus)")
            print()
            continue
        for key in sorted(module_keys[mod_name].keys()):
            vals = module_keys[mod_name][key]
            total_val = sum(vals.values())
            print("  key %-30s  (%d values)" % (key, total_val))
            for val, cnt in vals.most_common(20):
                print("    %-40s %d" % (repr(val), cnt))
        print()

    print("=== RESOURCE nodes  (%d nodes across %d part-instances) ===" % (
        resource_nodes_total, resource_part_count))
    print("  parts with amount < maxAmount: %d of %d" % (
        resource_parts_partial, resource_part_count))
    for key in sorted(resource_key_values.keys()):
        vals = resource_key_values[key]
        total_val = sum(vals.values())
        unique = len(vals)
        print("  key %-20s  (%d values, %d unique)" % (key, total_val, unique))
        if unique <= 30:
            for val, cnt in vals.most_common(30):
                print("    %-40s %d" % (repr(val), cnt))
        else:
            for val, cnt in vals.most_common(15):
                print("    %-40s %d" % (repr(val), cnt))
            print("    ... (%d more unique values)" % (unique - 15))
    print()


if __name__ == "__main__":
    analyse()
