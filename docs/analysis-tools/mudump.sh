#!/usr/bin/env bash
# POSIX twin of mudump.ps1 (ADR-015). Same output; runs the logic through python3 (no PowerShell needed).
# Usage: mudump.sh <Path> [Start=0] [End=file length]   (positional, in the .ps1's -Path -Start -End order)
set -eu
[ $# -ge 1 ] || { echo "usage: $0 <Path> [Start] [End]" >&2; exit 2; }
exec python3 - "$@" <<'PY'
import sys, struct, math
from decimal import Decimal, Context, ROUND_HALF_UP
path = sys.argv[1]
start = int(sys.argv[2]) if len(sys.argv) > 2 else 0
b = open(path, 'rb').read()
end = int(sys.argv[3]) if len(sys.argv) > 3 else -1
if end < 0 or end > len(b): end = len(b)
def str_at(o):
    ln = shift = 0; p = o
    while True:
        if p >= len(b): return None
        c = b[p]; p += 1
        ln |= (c & 0x7F) << shift
        if c & 0x80 == 0: break
        shift += 7
        if shift > 21: return None
    if ln < 1 or ln > 128 or p + ln > len(b): return None
    for i in range(p, p + ln):
        if b[i] < 0x20 or b[i] > 0x7E: return None
    return b[p:p+ln].decode('ascii'), (p - o) + ln
def fmt(f):
    # Windows PowerShell 5.1 (.NET Framework) formats a float32 from its 7 significant digits, then applies
    # the 0.###### pattern; mirror that so the output is identical (an exact-value formatter differs in the last digits).
    s = format(Context(prec=7, rounding=ROUND_HALF_UP).create_decimal(Decimal(f)).quantize(Decimal('0.000001'), rounding=ROUND_HALF_UP), 'f').rstrip('0').rstrip('.')
    return '0' if s in ('-0', '') else s
print("{:>8}  {:>12}  {:>16}  {}".format('offset', 'uint32', 'float', 'string?'))
o = start
while o < end:
    if o + 4 > len(b): break
    u, = struct.unpack_from('<I', b, o)
    f, = struct.unpack_from('<f', b, o)
    if math.isnan(f) or math.isinf(f): fs = 'nan/inf'
    elif f != 0 and (abs(f) < 1e-6 or abs(f) > 1e9): fs = 'denorm'
    else: fs = fmt(f)
    st = str_at(o)
    ss = '"%s" (+%d)' % (st[0], st[1]) if st else ''
    print("{:>8}  {:>12}  {:>16}  {}".format("0x%04X" % o, u, fs, ss))
    o += 4
PY
