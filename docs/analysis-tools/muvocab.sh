#!/usr/bin/env bash
# POSIX twin of muvocab.ps1 (ADR-015). Same output; runs the logic through python3 (no PowerShell needed).
# Usage: muvocab.sh <Root> [OutDir]   (OutDir is unused by the .ps1 too)
# Rows with equal counts are tie-broken by name; keys are counted case-insensitively like the .ps1's hashtables.
set -eu
[ $# -ge 1 ] || { echo "usage: $0 <Root> [OutDir]" >&2; exit 2; }
exec python3 - "$@" <<'PY'
import sys, os, re, struct
root = sys.argv[1]
files = sorted(os.path.join(d, n) for d, _, fs in os.walk(root) for n in fs if n.lower().endswith('.mu'))
print("files: %d" % len(files))
class CI(dict):
    def bump(self, k):
        e = self.get(k.lower())
        if e: e[1] += 1
        else: self[k.lower()] = [k, 1]
    def rows(self): return sorted(self.values(), key=lambda e: (-e[1], e[0]))
shaders, props, textures, tags, by_ver = CI(), CI(), CI(), CI(), CI()
sh_re = re.compile(r'[A-Za-z0-9_]+/[A-Za-z0-9_/ ()\-]+', re.I)
tex_re = re.compile(r'.*\.(png|mbm|dds|tga|jpg)', re.I | re.S)
tex2_re = re.compile(r'.*\.(png|mbm|dds|tga|jpg|jpeg|truecolor)', re.I | re.S)
prop_re = re.compile(r'_[A-Za-z][A-Za-z0-9_]*', re.I)
tagset = {'untagged', 'ladder', 'icon', 'editoronly', 'maincamera', 'player', 'gamecontroller', 'respawn', 'finish'}
for f in files:
    b = open(f, 'rb').read()
    ver = struct.unpack_from('<I', b, 4)[0]
    o = 8
    while o < len(b):
        ln = b[o]
        if ln < 2 or ln > 127 or o + 1 + ln > len(b): o += 1; continue
        seg = b[o+1:o+1+ln]
        if any(c < 0x20 or c > 0x7E for c in seg): o += 1; continue
        s = seg.decode('ascii')
        if sh_re.fullmatch(s) and not tex_re.fullmatch(s):
            shaders.bump(s); by_ver.bump("%d\t%s" % (ver, s))
        elif prop_re.fullmatch(s): props.bump(s)
        elif tex2_re.fullmatch(s): textures.bump(s[s.rfind('.'):].lower())
        elif s.lower() in tagset: tags.bump(s)
        o += 1 + ln
def sect(title, d):
    print("\n=== %s ===" % title)
    for k, v in d.rows(): print("{:>6}  {}".format(v, k))
sect("SHADER NAMES (distinct: %d)" % len(shaders), shaders)
sect("MATERIAL PROPERTY NAMES (distinct: %d)" % len(props), props)
sect("TEXTURE FILE EXTENSIONS REFERENCED", textures)
sect("UNITY TAG STRINGS", tags)
print("\n=== SHADER NAME PRESENCE BY FORMAT VERSION ===")
for k, v in sorted(by_ver.values(), key=lambda e: (e[0].lower(), e[0])): print("{:>6}  ver {}".format(v, k))
PY
