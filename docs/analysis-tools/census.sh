#!/usr/bin/env bash
# POSIX twin of census.ps1 (ADR-015). Same arguments and output; no PowerShell needed.
# The logic runs through python3 (the repo's other analysis tools already do), because the .ps1 leans on
# .NET collections and char walking that bash cannot do. Usage: census.sh <Root> <OutDir> [Filter=*.cfg]
# Differences from the .ps1: rows with equal counts are tie-broken by name (the .ps1's tie order is a
# hashtable accident, as is the spelling kept for keys that differ only in case); the .txt files are UTF-8 without BOM,
# with LF line endings, and anomalies.txt is written empty rather than skipped when there are none.
set -eu
[ $# -ge 2 ] || { echo "usage: $0 <Root> <OutDir> [Filter]" >&2; exit 2; }
exec python3 - "$@" <<'PY'
import sys, os, re, fnmatch
root, outdir = sys.argv[1], sys.argv[2]
filt = sys.argv[3] if len(sys.argv) > 3 else "*.cfg"
files = []
for d, _, fs in os.walk(root):
    for n in fs:
        if fnmatch.fnmatchcase(n.lower(), filt.lower()):
            files.append(os.path.join(d, n))
files.sort()
print(f"files: {len(files)}")
anomalies = []
max_depth = multi_brace = empty_values = dup_key_nodes = root_keys = value_with_tab = 0
class CI:
    """Case-insensitive counter that keeps the first-seen spelling, like the .ps1's hashtables."""
    def __init__(self): self.d = {}
    def bump(self, k):
        e = self.d.get(k.lower())
        if e: e[1] += 1
        else: self.d[k.lower()] = [k, 1]
    def sub(self, k):
        e = self.d.get(k.lower())
        if not e: e = self.d[k.lower()] = [k, CI()]
        return e[1]
    def counts(self): return [v for _, v in self.d.values()]
    def __len__(self): return len(self.d)
    def rows(self): return sorted(self.d.values(), key=lambda e: (-e[1], e[0]))
node_paths, keys_by_path, top_level = CI(), CI(), CI()
for f in files:
    text = open(f, 'rb').read().decode('utf-8', errors='replace')
    if text.startswith('\N{ZERO WIDTH NO-BREAK SPACE}'): text = text[1:]
    lines = re.split(r'\r\n|\r|\n', text)
    if lines and lines[-1] == '': lines.pop()
    name = os.path.basename(f)
    stack, local_keys, pending, line_no = [], [], None, 0
    for raw in lines:
        line_no += 1
        line = raw[1:] if raw.startswith('\N{ZERO WIDTH NO-BREAK SPACE}') else raw
        ci = line.find('//')
        if ci >= 0: line = line[:ci]
        if len(line.strip()) == 0: continue
        eq, ob = line.find('='), line.find('{')
        is_pair = eq >= 0 and (ob < 0 or eq < ob)
        if is_pair:
            k = line[:eq].strip()
            v = line[eq+1:].rstrip()
            closes = 0
            while v.endswith('}'):
                closes += 1
                v = v[:-1].rstrip()
            v = v.strip()
            if len(v) == 0: empty_values += 1
            if '\t' in v: value_with_tab += 1
            path = '/'.join(stack) if stack else '<file-root>'
            keys_by_path.sub(path).bump(k)
            if stack: local_keys[-1].bump(k)
            else: root_keys += 1
            pending = None
            if closes > 1: multi_brace += 1
            for _ in range(closes):
                if not stack:
                    anomalies.append(f"{name}:{line_no}: unmatched close brace"); break
                if any(c > 1 for c in local_keys[-1].counts()): dup_key_nodes += 1
                local_keys.pop(); stack.pop()
            continue
        bc = sum(1 for c in line if c in '{}')
        if bc > 1: multi_brace += 1
        tok = ''
        for ch in line:
            if ch == '{':
                nm = tok.strip(); tok = ''
                if len(nm) > 0: pending = nm
                if pending is None:
                    anomalies.append(f"{name}:{line_no}: open brace with no preceding name")
                    pending = '<anon>'
                stack.append(pending); local_keys.append(CI())
                max_depth = max(max_depth, len(stack))
                node_paths.bump('/'.join(stack))
                if len(stack) == 1: top_level.bump(pending)
                pending = None
            elif ch == '}':
                tok = ''
                if not stack:
                    anomalies.append(f"{name}:{line_no}: unmatched close brace"); continue
                if any(c > 1 for c in local_keys[-1].counts()): dup_key_nodes += 1
                local_keys.pop(); stack.pop()
            else: tok += ch
        nm = tok.strip()
        if len(nm) > 0: pending = nm
    if stack: anomalies.append(f"{name}: EOF with {len(stack)} node(s) unclosed")
print(f"maxDepth: {max_depth}")
print(f"linesWithMultipleBraces: {multi_brace}")
print(f"emptyValues: {empty_values}")
print(f"valuesContainingTab: {value_with_tab}")
print(f"rootLevelKeyValuePairs: {root_keys}")
print(f"nodesWithDuplicateKeys: {dup_key_nodes}")
print(f"anomalies: {len(anomalies)}")
print(f"distinct node paths: {len(node_paths)}")
def write(n, s):
    with open(os.path.join(outdir, n), 'w', encoding='utf-8', newline='\n') as fh: fh.write(s)
write('node-paths.txt', ''.join(f"{v}\t{k}\n" for k, v in node_paths.rows()))
write('top-level.txt', ''.join(f"{v}\t{k}\n" for k, v in top_level.rows()))
write('anomalies.txt', ''.join(a + "\n" for a in anomalies))
sb = []
for p, sub in sorted(keys_by_path.d.values(), key=lambda e: (e[0].lower(), e[0])):
    sb.append(f"### {p}\n")
    for k, v in sub.rows(): sb.append(f"{v}\t{k}\n")
    sb.append("\n")
write('keys-by-path.txt', ''.join(sb))
print(f"written to {outdir}")
PY
