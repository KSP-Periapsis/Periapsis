"""craftsymmetrycensus.py -- census of the .craft-only symmetry keys (symMethod, sym, mir)
for 01-config-container-format.md SS12.6.1.

Reads every Ships/**/*.craft file under a reference install and reports:
  * symMethod value distribution, and whether it correlates with actual group membership;
  * the sym-line-count distribution (how many *other* group members each part names);
  * mir value distribution.

Never hardcodes an install path -- takes the reference install root as its one argument
(the directory containing Ships/, not KSP_x64_Data/).

Usage:
    python3 craftsymmetrycensus.py <path-to-reference-install>
"""
import re
import os
import sys
from collections import Counter

PART_RE = re.compile(r"(?ms)^PART\s*\r?\n\s*\{(.*?)\n\}")


def find_craft_files(install_root):
    ships_dir = os.path.join(install_root, "Ships")
    out = []
    for root, _dirs, fnames in os.walk(ships_dir):
        for fn in fnames:
            if fn.lower().endswith(".craft"):
                out.append(os.path.join(root, fn))
    return out


def main():
    if len(sys.argv) != 2:
        print(__doc__)
        sys.exit(1)
    install_root = sys.argv[1]

    craft_files = find_craft_files(install_root)
    print("craft files scanned:", len(craft_files))

    total_parts = 0
    sym_line_counts = Counter()
    symmethod_when_grouped = Counter()
    symmethod_when_ungrouped = Counter()
    mir_vals = Counter()
    largest_group = None

    for f in craft_files:
        text = open(f, encoding="utf-8", errors="replace").read()
        for pm in PART_RE.finditer(text):
            body = pm.group(1)
            total_parts += 1
            sym_lines = re.findall(r"(?m)^\s*sym\s*=\s*(\S+)", body)
            sm = re.search(r"(?m)^\s*symMethod\s*=\s*(\S+)", body)
            mir = re.search(r"(?m)^\s*mir\s*=\s*(\S+)", body)
            sym_line_counts[len(sym_lines)] += 1
            if mir:
                mir_vals[mir.group(1)] += 1
            if sym_lines:
                if sm:
                    symmethod_when_grouped[sm.group(1)] += 1
                if len(sym_lines) > (largest_group[2] if largest_group else -1):
                    name = re.search(r"(?m)^\s*part\s*=\s*(\S+)", body)
                    largest_group = (f, name.group(1) if name else "?", len(sym_lines), sm.group(1) if sm else "?")
            else:
                if sm:
                    symmethod_when_ungrouped[sm.group(1)] += 1

    print("total PART blocks:", total_parts)
    grouped = sum(v for k, v in sym_line_counts.items() if k > 0)
    print(f"parts with >=1 sym line (actually grouped): {grouped} of {total_parts}")
    print("sym-line-count distribution (implied group size = count + 1):", dict(sorted(sym_line_counts.items())))
    print("symMethod when grouped:", dict(symmethod_when_grouped))
    print("symMethod when NOT grouped (persisted anyway):", dict(symmethod_when_ungrouped))
    print("mir value distribution:", dict(mir_vals.most_common()))
    print("largest group found (file, part, sym-line-count, symMethod):", largest_group)


if __name__ == "__main__":
    main()
