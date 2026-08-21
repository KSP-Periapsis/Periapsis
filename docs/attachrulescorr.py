"""attachrulescorr.py -- structural correlation of the PART `attachRules` 5-tuple against
attach-node presence, for 01-config-container-format.md SS9 item 2.

`attachRules` semantics cannot be read directly from the data (01 SS9 item 2 says so, correctly --
this script does not contradict that). What it CAN do is check whether each of the 5 boolean
positions correlates with a structural fact this project already has fully decoded: whether the
part carries a node_stack_* field and/or a node_attach field (01 SS7.1). A strong, clean one-sided
correlation is evidence toward what a position gates; it is not behavioural confirmation, which is
why every finding below stays at [P], not [C].

Never hardcodes an install path -- takes the GameData root as its one argument.

Usage:
    python3 attachrulescorr.py <path-to-GameData>
"""
import re
import os
import sys
from collections import Counter


def find_cfgs(root_dir):
    out = []
    for root, _dirs, fnames in os.walk(root_dir):
        for fn in fnames:
            if fn.lower().endswith(".cfg"):
                out.append(os.path.join(root, fn))
    return out


def category(text):
    m = re.search(r"(?m)^[ \t]*category[ \t]*=[ \t]*(\S+)", text)
    return m.group(1) if m else None


def main():
    if len(sys.argv) != 2:
        print(__doc__)
        sys.exit(1)
    root_dir = sys.argv[1]

    rows = []
    length_dist = Counter()
    for f in find_cfgs(root_dir):
        text = open(f, encoding="utf-8", errors="replace").read()
        if "attachRules" not in text:
            continue
        matches = list(re.finditer(r"(?m)^[ \t]*attachRules[ \t]*=[ \t]*([0-9,\s]+)", text))
        if not matches:
            continue
        vals = [v.strip() for v in matches[0].group(1).split(",") if v.strip() != ""]
        length_dist[len(vals)] += 1
        if len(vals) != 5:
            continue
        has_top = bool(re.search(r"(?m)^[ \t]*node_stack_top", text))
        has_bottom = bool(re.search(r"(?m)^[ \t]*node_stack_bottom", text))
        has_stack_any = bool(re.search(r"(?m)^[ \t]*node_stack_\w+", text))
        has_attach = bool(re.search(r"(?m)^[ \t]*node_attach", text))
        rows.append((f, tuple(vals), has_top, has_bottom, has_stack_any, has_attach, category(text)))

    print("total files carrying attachRules:", sum(length_dist.values()))
    print("value-count distribution:", dict(length_dist))
    rows5 = [r for r in rows if len(r[1]) == 5]
    print("5-value parts:", len(rows5))
    print()

    print("=== value distribution (5-value parts) ===")
    c = Counter(r[1] for r in rows5)
    for k, v in c.most_common(20):
        print(" ", k, v)
    print()

    print("=== correlation: each position vs structural node presence ===")
    for pos in range(5):
        print(f"position {pos}:")
        for label, idx in [("has_stack_top", 2), ("has_stack_bottom", 3), ("has_stack_any", 4), ("has_attach", 5)]:
            both1 = sum(1 for r in rows5 if r[1][pos] == "1" and r[idx])
            pos1 = sum(1 for r in rows5 if r[1][pos] == "1")
            both0 = sum(1 for r in rows5 if r[1][pos] == "0" and r[idx])
            pos0 = sum(1 for r in rows5 if r[1][pos] == "0")
            print(
                f"    {label}: pos={pos}=1 -> {both1}/{pos1} "
                f"({100 * both1 / pos1 if pos1 else 0:.1f}%); "
                f"pos={pos}=0 -> {both0}/{pos0} ({100 * both0 / pos0 if pos0 else 0:.1f}%)"
            )
    print()

    print("=== position 0 vs position 2 joint distribution (redundancy check) ===")
    print(" ", Counter((r[1][0], r[1][2]) for r in rows5))
    print("=== position 0 vs position 1 joint distribution (independence check) ===")
    print(" ", Counter((r[1][0], r[1][1]) for r in rows5))
    print()

    print("=== position 3 by category ===")
    for k, n in Counter((r[1][3], r[6]) for r in rows5).most_common(20):
        print(" ", k, n)
    print()
    print("=== position 4 by category ===")
    for k, n in Counter((r[1][4], r[6]) for r in rows5).most_common(20):
        print(" ", k, n)


if __name__ == "__main__":
    main()
