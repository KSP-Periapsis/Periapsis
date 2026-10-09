"""enginemodecensus.py -- census of engine modes and spool-rate keys, for plan 092.

Reads only the bytes of shipped text files (.cfg, and optionally .craft/.sfs). No source code is read, no
install path is hardcoded, and no free-text game strings are printed: only data literals, keys and numbers.

Parsing follows 01-config-container-format.md sections 2-3 (BOM tolerated, braces are tokens, a pair's value is
cut at the first '//', a line starting with '//' is a comment and is ignored, so only active blocks count).

Report:
  1  parts with a MultiModeEngine module: keys, engineID vs primary/secondaryEngineID agreement
  2  engine modules (ModuleEngines / ModuleEnginesFX): engineAccelerationSpeed / engineDecelerationSpeed
  3  saved MultiModeEngine state in .craft / .sfs (only when the second argument is given)

Usage:
    python enginemodecensus.py <GameData-path> [<path-with-Ships-and-saves>]
"""
import collections
import os
import sys

ENGINE_MODS = ("ModuleEngines", "ModuleEnginesFX")
MM = "MultiModeEngine"


class Node:
    __slots__ = ("name", "pairs", "kids")

    def __init__(self, name):
        self.name = name
        self.pairs = []
        self.kids = []

    def get(self, key):
        for k, v in self.pairs:
            if k == key:
                return v
        return None

    def children(self, name):
        return [c for c in self.kids if c.name == name]


def parse(text):
    root = Node("<file>")
    stack = [root]
    pending = None
    for raw in text.splitlines():
        line = raw.strip()
        if not line or line.startswith("//"):
            continue
        if "=" in line:
            key, rest = line.split("=", 1)
            key = key.strip()
            if key:
                stack[-1].pairs.append((key, rest.split("//", 1)[0].strip()))
            pending = None
            continue
        code = line.split("//", 1)[0].replace(",", " ").strip()
        buf = ""
        for ch in code:
            if ch == "{":
                node = Node(buf.strip() or pending or "<anon>")
                stack[-1].kids.append(node)
                stack.append(node)
                buf = ""
                pending = None
            elif ch == "}":
                buf = ""
                if len(stack) > 1:
                    stack.pop()
            else:
                buf += ch
        if buf.strip():
            pending = buf.strip()
    return root


def read(path):
    return open(path, "rb").read().decode("utf-8-sig", errors="replace")


def walk(node):
    yield node
    for c in node.kids:
        yield from walk(c)


def files_under(root, exts):
    for dp, dn, fn in os.walk(root):
        dn.sort()
        for f in sorted(fn):
            if os.path.splitext(f)[1].lower() in exts:
                yield os.path.join(dp, f)


def hdr(s):
    print("\n" + "=" * 90 + "\n" + s + "\n" + "=" * 90)


def main():
    if len(sys.argv) not in (2, 3):
        print(__doc__)
        sys.exit(2)
    gamedata = os.path.abspath(sys.argv[1])
    parts = []
    for p in files_under(gamedata, (".cfg",)):
        for c in parse(read(p)).kids:
            if c.name == "PART":
                parts.append((os.path.relpath(p, gamedata).replace("\\", "/"), c))
    print("PART nodes in GameData: %d" % len(parts))

    hdr("1. MultiModeEngine")
    mm_parts = [(rel, part) for rel, part in parts if any(m.get("name") == MM for m in part.children("MODULE"))]
    print("parts with %s: %d" % (MM, len(mm_parts)))
    keyc = collections.Counter()
    ids_ok = 0
    for rel, part in mm_parts:
        mm = [m for m in part.children("MODULE") if m.get("name") == MM][0]
        engines = [m for m in part.children("MODULE") if m.get("name") in ENGINE_MODS]
        for k, v in mm.pairs:
            keyc[k] += 1
        ids = [e.get("engineID") for e in engines]
        want = {mm.get("primaryEngineID"), mm.get("secondaryEngineID")}
        ok = len(engines) == 2 and set(ids) == want and None not in want
        ids_ok += 1 if ok else 0
        print("  %-24s engine modules %d  engineIDs %s  primary=%s secondary=%s  ids agree: %s" % (
            part.get("name"), len(engines), ids, mm.get("primaryEngineID"), mm.get("secondaryEngineID"), ok))
        for k in ("carryOverThrottle", "autoSwitchAvailable"):
            if mm.get(k) is not None:
                print("      %s = %s" % (k, mm.get(k)))
        disp = [mm.get(k) for k in ("primaryEngineModeDisplayName", "secondaryEngineModeDisplayName")]
        print("      display names are localisation keys: %s" % all(d and d.startswith("#autoLOC") for d in disp))
    print("engineIDs match primary/secondary exactly: %d/%d" % (ids_ok, len(mm_parts)))
    print("MultiModeEngine keys (count of parts): %s" % dict(sorted(keyc.items())))

    hdr("2. engineAccelerationSpeed / engineDecelerationSpeed")
    acc_n = dec_n = mods_n = 0
    print("%-24s %-14s %-14s %9s %9s" % ("part", "engineID", "engineType", "accel", "decel"))
    for rel, part in sorted(parts, key=lambda x: x[1].get("name") or ""):
        for m in part.children("MODULE"):
            if m.get("name") not in ENGINE_MODS:
                continue
            mods_n += 1
            a, d = m.get("engineAccelerationSpeed"), m.get("engineDecelerationSpeed")
            acc_n += 1 if a is not None else 0
            dec_n += 1 if d is not None else 0
            if a is not None or d is not None:
                print("%-24s %-14s %-14s %9s %9s" % (part.get("name"), m.get("engineID") or "-", m.get("engineType") or "-", a or "-", d or "-"))
    print("engine modules: %d ; with engineAccelerationSpeed: %d ; with engineDecelerationSpeed: %d" % (mods_n, acc_n, dec_n))

    if len(sys.argv) == 3:
        hdr("3. saved MultiModeEngine state (.craft, .sfs)")
        saved = []
        for p in files_under(os.path.abspath(sys.argv[2]), (".craft", ".sfs")):
            for nd in walk(parse(read(p))):
                if nd.name == "MODULE" and nd.get("name") == MM:
                    saved.append(nd)
        print("saved %s modules: %d" % (MM, len(saved)))
        kc = collections.defaultdict(collections.Counter)
        kids = collections.Counter()
        for nd in saved:
            for k, v in nd.pairs:
                kc[k][v] += 1
            for c in nd.kids:
                kids[c.name] += 1
        for k in sorted(kc):
            print("  %-22s %s" % (k, ", ".join("%s x%d" % kv for kv in kc[k].most_common(6))))
        print("child nodes: %s" % dict(kids))


if __name__ == "__main__":
    main()
