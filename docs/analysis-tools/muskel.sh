#!/usr/bin/env bash
# POSIX twin of muskel.ps1 (ADR-015). Same output; runs the logic through python3 (no PowerShell needed).
# Usage: muskel.sh <Path>
set -eu
[ $# -ge 1 ] || { echo "usage: $0 <Path>" >&2; exit 2; }
exec python3 - "$@" <<'PY'
import sys, struct
path = sys.argv[1]
b = open(path, 'rb').read()
print("file: %s  (%d bytes)" % (path, len(b)))
print("magic={} version={}".format(*struct.unpack_from('<II', b, 0)))
def try_str(o):
    if o >= len(b): return None
    ln = b[o]
    if ln < 1 or ln > 127 or o + 1 + ln > len(b): return None
    for i in range(o + 1, o + 1 + ln):
        if b[i] < 0x20 or b[i] > 0x7E: return None
    return b[o+1:o+1+ln].decode('ascii')
def u32(o):
    if o < 0 or o + 4 > len(b): return 'oob'
    return struct.unpack_from('<I', b, o)[0]
o = 8
while o < len(b):
    s = try_str(o)
    if s is not None and len(s) >= 3:
        before = [u32(o - 4*k) for k in range(4, 0, -1)]
        ao = o + 1 + len(s)
        after = [u32(ao + 4*k) for k in range(4)]
        print('0x%04X  [%s]  "%s"  ->  [%s]' % (o, ' '.join(map(str, before)), s, ' '.join(map(str, after))))
        o = ao
        continue
    o += 1
PY
