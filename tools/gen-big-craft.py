# SPDX-License-Identifier: Apache-2.0
# Copyright 2026 Onack and the Periapsis contributors
"""Plan 391: builds a large test craft (hundreds of parts) from the install's stock crafts.

usage: gen-big-craft.py <install root> <out .craft> [copies=8] [extra craft name=Kerbal 2]

Copies the Kerbal X's parts `copies` times on a grid on the pad (each copy's ids renumbered, its root
surface-attached to the first copy's root), plus one smaller craft, so the result is one vessel of about 600
parts with the stock mix of engines, tanks, decouplers, struts, panels, legs and chutes. Test instrument only.
"""
import os
import re
import sys

install, out = sys.argv[1], sys.argv[2]
copies = int(sys.argv[3]) if len(sys.argv) > 3 else 8
extra = sys.argv[4] if len(sys.argv) > 4 else "Kerbal 2"
vab = os.path.join(install, "Ships", "VAB")


def load(name):
    text = open(os.path.join(vab, name + ".craft"), encoding="utf-8").read()
    head, _, rest = text.partition("\nPART\n")
    parts = ("PART\n" + rest).split("\nPART\n")
    parts = [p if p.startswith("PART\n") else "PART\n" + p for p in parts]
    return head, parts


ID = re.compile(r"([\w.\-]+)_(\d{6,})")


def renumber(block, k):
    return ID.sub(lambda m: f"{m.group(1)}_{int(m.group(2)) + k * 1000003}", block)


head, kx = load("Kerbal X")
_, extra_parts = load(extra)
groups = [(kx, k) for k in range(copies)] + [(extra_parts, copies)]
cols = 3
blocks = []
main_root = None
for gi, (parts, k) in enumerate(groups):
    dx, dz = (k % cols) * 6.0, (k // cols) * 6.0
    first_root = None
    for pi, p in enumerate(parts):
        p = renumber(p, k)
        m = re.search(r"\n\tpart = (\S+)", p)
        pid = m.group(1)
        p = re.sub(r"(\n\tpos = )([^\n]+)", lambda mm: mm.group(1) + ",".join(
            repr(float(v) + d) for v, d in zip(mm.group(2).split(","), (dx, 0.0, dz))), p, count=1)
        if pi == 0:
            first_root = pid
            if gi == 0:
                main_root = pid
            else:
                # surface-attach the copy's root to the first root; its offset from it, in the first root's frame
                p = re.sub(r"\n\tattm = \d", "\n\tattm = 1", p, count=1)
                p = re.sub(r"(\n\tattPos0 = )[^\n]+", lambda mm: mm.group(1) + f"{dx!r},0,{dz!r}", p, count=1)
                p = p.replace("\n\tlink = ", f"\n\tsrfN = srfAttach,{main_root}\n\tlink = ", 1) if "\n\tlink = " in p else p.replace("\n\tEVENTS", f"\n\tsrfN = srfAttach,{main_root}\n\tEVENTS", 1)
        blocks.append((gi, pi, pid, p))

# the first root links every copy's root
roots = [(gi, pid) for gi, pi, pid, _ in blocks if pi == 0 and gi != 0]
out_blocks = []
for gi, pi, pid, p in blocks:
    if gi == 0 and pi == 0:
        p = p.replace("\n\tlink = ", "".join(f"\n\tlink = {r}" for _, r in roots) + "\n\tlink = ", 1)
    out_blocks.append(p.rstrip("\n"))
text = re.sub(r"\nship = [^\n]*", "\nship = Big craft", "\n" + head).lstrip("\n")
text = re.sub(r"description = [^\n]*", "description = plan 391 test craft", text)
text += "\n" + "\n".join(out_blocks) + "\n"
open(out, "w", encoding="utf-8", newline="\n").write(text)
print(len(out_blocks), "parts ->", out)
