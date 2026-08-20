"""enginecfgscan.py -- corpus-wide engine-part MODULE census for 18-engine-part-data.md.

Finds every .cfg file under a GameData root carrying an active MODULE { name = ModuleEngines }
or ModuleEnginesFX block (line-anchored, "active" meaning not commented out), then tabulates
ModuleJettison / ModuleGimbal presence, mounting-node topology (node_stack_top/bottom, node_attach),
isFairing/jettisonName/gimbalTransformName value distributions, and ModulePartVariants presence.

Never hardcodes an install path -- takes the GameData root as its one required argument, per
05-reverse-engineering-method.md and 12-moddability.md's tooling requirement.

Usage:
    python3 enginecfgscan.py <path-to-GameData>
"""
import re
import os
import sys
from collections import Counter

ENGINE_RE = re.compile(r"(?m)^[ \t]*name[ \t]*=[ \t]*ModuleEngines(FX)?[ \t]*\r?$")
JETT_RE = re.compile(r"(?m)^[ \t]*name[ \t]*=[ \t]*ModuleJettison[ \t]*\r?$")
GIMB_RE = re.compile(r"(?m)^[ \t]*name[ \t]*=[ \t]*ModuleGimbal[ \t]*\r?$")
GIMB_COMMENTED_RE = re.compile(r"(?m)^[ \t]*//[ \t]*name[ \t]*=[ \t]*ModuleGimbal[ \t]*\r?$")
PARTVARIANTS_RE = re.compile(r"(?m)^[ \t]*name[ \t]*=[ \t]*ModulePartVariants[ \t]*\r?$")
TOP_RE = re.compile(r"(?m)^[ \t]*node_stack_top[ \t]*=")
BOTTOM_RE = re.compile(r"(?m)^[ \t]*node_stack_bottom[ \t]*=")
ATTACH_RE = re.compile(r"(?m)^[ \t]*node_attach[ \t]*=")


def find_cfgs(root_dir):
    out = []
    for root, _dirs, fnames in os.walk(root_dir):
        for fn in fnames:
            if fn.lower().endswith(".cfg"):
                out.append(os.path.join(root, fn))
    return out


def module_blocks(text, module_name):
    """Brace-depth-aware extraction of every MODULE { ... } body whose own `name` field matches."""
    out = []
    i = 0
    n = len(text)
    name_re = re.compile(r"(?m)^[ \t]*name[ \t]*=[ \t]*" + re.escape(module_name) + r"[ \t]*\r?$")
    while True:
        m = re.search(r"MODULE\s*\{", text[i:])
        if not m:
            break
        start = i + m.end() - 1
        depth = 1
        j = start + 1
        while j < n and depth > 0:
            if text[j] == "{":
                depth += 1
            elif text[j] == "}":
                depth -= 1
            j += 1
        body = text[start + 1 : j - 1]
        if name_re.search(body):
            out.append(body)
        i = j
    return out


def main():
    if len(sys.argv) != 2:
        print(__doc__)
        sys.exit(1)
    root_dir = sys.argv[1]

    cfgs = find_cfgs(root_dir)
    engine_files = sorted(f for f in cfgs if ENGINE_RE.search(open(f, encoding="utf-8", errors="replace").read()))
    print("engine files found:", len(engine_files))

    jett_files, gimb_files, gimb_commented_files = [], [], []
    both, jett_only, gimb_only, neither = [], [], [], []
    rows = []
    isfairing_values, jettisonname_values, gimbal_transform_values = {}, {}, {}
    partvariants_count = 0

    for f in engine_files:
        text = open(f, encoding="utf-8", errors="replace").read()
        j = bool(JETT_RE.search(text))
        g = bool(GIMB_RE.search(text))
        gc = bool(GIMB_COMMENTED_RE.search(text))
        top = bool(TOP_RE.search(text))
        bottom = bool(BOTTOM_RE.search(text))
        attach = bool(ATTACH_RE.search(text))
        rows.append((f, j, g, gc, top, bottom, attach))
        if j:
            jett_files.append(f)
        if g:
            gimb_files.append(f)
        if gc and not g:
            gimb_commented_files.append(f)
        if j and g:
            both.append(f)
        if j and not g:
            jett_only.append(f)
        if g and not j:
            gimb_only.append(f)
        if not j and not g:
            neither.append(f)
        if PARTVARIANTS_RE.search(text):
            partvariants_count += 1
        for b in module_blocks(text, "ModuleJettison"):
            m = re.search(r"(?m)^[ \t]*isFairing[ \t]*=[ \t]*(\S+)", b)
            if m:
                isfairing_values[m.group(1)] = isfairing_values.get(m.group(1), 0) + 1
            m = re.search(r"(?m)^[ \t]*jettisonName[ \t]*=[ \t]*(.+)", b)
            if m:
                jn = m.group(1).strip()
                jettisonname_values[jn] = jettisonname_values.get(jn, 0) + 1
        for b in module_blocks(text, "ModuleGimbal"):
            m = re.search(r"(?m)^[ \t]*gimbalTransformName[ \t]*=[ \t]*(\S+)", b)
            if m:
                gimbal_transform_values[m.group(1)] = gimbal_transform_values.get(m.group(1), 0) + 1

    print("jett total", len(jett_files))
    print("gimb total", len(gimb_files))
    print("both", len(both))
    print("jett_only", len(jett_only))
    print("gimb_only", len(gimb_only))
    print("neither", len(neither))
    print("gimb_commented_disabled(not counted in gimb total)", len(gimb_commented_files))
    print("active ModulePartVariants", partvariants_count)

    assert len(jett_only) + len(both) == len(jett_files)
    assert len(gimb_only) + len(both) == len(gimb_files)
    assert len(jett_only) + len(gimb_only) + len(both) + len(neither) == len(engine_files)
    print("cross-checks passed: jett_only+both==jett_total, gimb_only+both==gimb_total, partition sums to total")

    print()
    print("=== neither jett nor gimb ===")
    for f in neither:
        print(" ", f)

    print()
    print("=== gimb commented out (shipped disabled) ===")
    for f in gimb_commented_files:
        print(" ", f)

    print()
    print("=== isFairing value distribution (within ModuleJettison blocks) ===")
    for k, v in sorted(isfairing_values.items(), key=lambda kv: -kv[1]):
        print(f"  {k}: {v}")

    print()
    print("=== jettisonName value distribution ===")
    for k, v in sorted(jettisonname_values.items(), key=lambda kv: -kv[1]):
        print(f"  {k!r}: {v}")

    print()
    print("=== gimbalTransformName value distribution ===")
    for k, v in sorted(gimbal_transform_values.items(), key=lambda kv: -kv[1]):
        print(f"  {k}: {v}")

    print()
    print("=== full per-file table ===")
    print(f"{'jett':>4} {'gimb':>4} {'gimbC':>5} {'top':>3} {'bot':>3} {'att':>3}  file")
    for f, j, g, gc, top, bottom, attach in rows:
        print(f"{int(j):>4} {int(g):>4} {int(gc):>5} {int(top):>3} {int(bottom):>3} {int(attach):>3}  {f}")

    print()
    print("=== mount-topology cross-tab (top/bottom/attach presence) ===")
    c = Counter((top, bottom, attach) for (_f, _j, _g, _gc, top, bottom, attach) in rows)
    for key, count in sorted(c.items(), key=lambda kv: -kv[1]):
        top, bottom, attach = key
        print(f"  top={int(top)} bottom={int(bottom)} attach={int(attach)} : {count}")


if __name__ == "__main__":
    main()
