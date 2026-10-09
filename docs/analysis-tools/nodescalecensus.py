"""nodescalecensus.py -- units of an attach-node position, for 01-config-container-format.md section 7.1.

Question: a part's .cfg gives node_stack_* positions as numbers; a saved .craft stores, for every joint, the
position (attN = <node>,<partid>|<y>|<dir>...) at which the part was actually joined. What factor turns the
config number into the saved number?

Reads only the bytes of the shipped text files under the reference-install root given as the one argument:
GameData/**/*.cfg (top-level PART blocks) and Ships/**/*.craft. It never hardcodes an install path, reads no
source code, and prints only data literals, keys and numbers.

Method:
  - Parse every top-level PART block in GameData/**/*.cfg (UTF-8 BOM tolerated, '//' comments stripped,
    nested blocks removed before top-level keys are read): name, scale, rescaleFactor, node_stack_*/node_attach
    positions, and whether the block contains a ModulePartVariants module.
  - Parse every attN line of every PART in Ships/**/*.craft: node key, saved y, and the part name
    (the 'part =' value minus its trailing _<id>).
  - Resolve a craft part name to a config name by matching on a form with every '.' turned into '_' (this
    covers '_' <-> '.' in both directions, since both sides are normalised the same way).
  - A joint is scored against each hypothesis: |config_y * factor - saved_y| <= 1e-3 + 1e-4 * |saved_y|.

Hypotheses (factor applied to the config node y):
  raw                          1
  x rescale (absent 1.25)      rescaleFactor
  x scale x rescale (absent 1) scale * rescaleFactor, an absent rescaleFactor read as 1
  x scale x rescale (absent 1.25)  scale * rescaleFactor, an absent rescaleFactor read as 1.25   <- the rule

Output: the hypothesis table by key group, the denominators, the misses (with whether the part has
ModulePartVariants), the joints skipped and why, and the number of craft part names that did not resolve.

Usage:
    python nodescalecensus.py <path-to-reference-install-root>
"""
import os
import re
import sys
from collections import Counter, defaultdict

TOL_ABS = 1e-3
TOL_REL = 1e-4


def strip_comments(text):
    return re.sub(r'//.*', '', text)


def norm(name):
    return name.replace('.', '_')


def read_parts(game_data):
    parts = {}
    files = 0
    for root, _, fs in os.walk(game_data):
        for f in fs:
            if not f.lower().endswith('.cfg'):
                continue
            files += 1
            with open(os.path.join(root, f), encoding='utf-8-sig', errors='replace') as fh:
                text = strip_comments(fh.read())
            for m in re.finditer(r'(?m)^[^\w\n]*PART\s*\{', text):
                start = m.end()
                depth = 1
                j = start
                while depth and j < len(text):
                    depth += (text[j] == '{') - (text[j] == '}')
                    j += 1
                body = text[start:j - 1]
                top = body
                while re.search(r'\{[^{}]*\}', top):
                    top = re.sub(r'\{[^{}]*\}', '', top)

                def key(k):
                    mm = re.search(r'(?m)^\s*' + k + r'\s*=\s*(.+?)\s*$', top)
                    return mm[1] if mm else None

                name = key('name')
                if not name:
                    continue
                nodes = {}
                for mm in re.finditer(r'(?m)^\s*node_(stack_\w+|attach)\s*=\s*(.+?)\s*$', top):
                    nm = mm[1].replace('stack_', '') if mm[1] != 'attach' else 'srfAttach'
                    try:
                        nodes[nm] = [float(x) for x in mm[2].split(',')[:3]]
                    except ValueError:
                        pass
                parts[norm(name.strip())] = dict(
                    name=name.strip(), scale=key('scale'), rescale=key('rescaleFactor'),
                    nodes=nodes, variants='ModulePartVariants' in body)
    return parts, files


def num(x, default):
    try:
        return float(x)
    except (TypeError, ValueError):
        return default


HYPOTHESES = [
    ('raw', lambda p: 1.0),
    ('x rescale (absent 1.25)', lambda p: num(p['rescale'], 1.25)),
    ('x scale x rescale (absent 1)', lambda p: num(p['scale'], 1.0) * num(p['rescale'], 1.0)),
    ('x scale x rescale (absent 1.25)', lambda p: num(p['scale'], 1.0) * num(p['rescale'], 1.25)),
]


def agrees(config_y, factor, saved):
    return abs(config_y * factor - saved) <= TOL_ABS + TOL_REL * abs(saved)


def group_of(p):
    return ('scale' if p['scale'] is not None else 'no scale') + ', ' + \
           ('rescaleFactor' if p['rescale'] is not None else 'no rescaleFactor')


def main():
    if len(sys.argv) != 2:
        print(__doc__)
        return 2
    inst = sys.argv[1]
    parts, cfg_files = read_parts(os.path.join(inst, 'GameData'))
    print(f'0. scope: {cfg_files} .cfg files, {len(parts)} distinct PART names (dots normalised to underscores)')

    score = Counter()
    total = Counter()
    keyvals = defaultdict(Counter)
    skipped = Counter()
    unresolved = Counter()
    misses = []
    craft_files = 0
    joints = 0
    for root, _, fs in os.walk(os.path.join(inst, 'Ships')):
        for f in fs:
            if not f.endswith('.craft'):
                continue
            craft_files += 1
            with open(os.path.join(root, f), encoding='utf-8-sig', errors='replace') as fh:
                text = fh.read()
            for blk in re.split(r'(?m)^PART\s*$', text)[1:]:
                pm = re.search(r'(?m)^\s*part\s*=\s*(\S+)', blk)
                if not pm:
                    continue
                pname = pm[1].rsplit('_', 1)[0]
                p = parts.get(norm(pname))
                for am in re.finditer(r'(?m)^\s*attN\s*=\s*(\w+),[^|]*\|([-0-9.Ee]+)\|', blk):
                    joints += 1
                    node, saved = am[1], float(am[2])
                    if p is None:
                        skipped['part name does not resolve'] += 1
                        unresolved[pname] += 1
                        continue
                    if node not in p['nodes']:
                        skipped['config has no node of that key'] += 1
                        continue
                    cy = p['nodes'][node][1]
                    g = group_of(p)
                    total[g] += 1
                    keyvals[g][(p['scale'], p['rescale'])] += 1
                    for h, fn in HYPOTHESES:
                        score[(g, h)] += agrees(cy, fn(p), saved)
                    if not agrees(cy, HYPOTHESES[3][1](p), saved):
                        misses.append((f, p['name'], node, cy, saved, p['scale'], p['rescale'], p['variants']))

    print(f'1. scope: {craft_files} .craft files, {joints} attN lines, {sum(total.values())} scored, '
          f'{sum(skipped.values())} skipped')
    print()
    names = [h for h, _ in HYPOTHESES]
    print('2. joints in agreement, by key group (tolerance 1e-3 m + 1e-4 relative)')
    print('   ' + 'key group'.ljust(34) + 'joints'.rjust(7) + ''.join(n.rjust(34) for n in names))
    for g in sorted(total):
        print('   ' + g.ljust(34) + str(total[g]).rjust(7) + ''.join(str(score[(g, h)]).rjust(34) for h in names))
        print('      key values: ' + str(dict(keyvals[g].most_common(8))))
    print('   ' + 'TOTAL'.ljust(34) + str(sum(total.values())).rjust(7) +
          ''.join(str(sum(score[(g, h)] for g in total)).rjust(34) for h in names))
    print()
    print(f'3. misses under the rule (x scale x rescale, absent 1.25): {len(misses)}')
    variant_misses = sum(1 for m in misses if m[7])
    bottom_misses = sum(1 for m in misses if m[2] == 'bottom')
    for f, n, node, cy, saved, sc, rs, var in misses:
        print(f'   {n} {node} config_y={cy} saved_y={saved} scale={sc} rescale={rs} '
              f'ModulePartVariants={var} ({f})')
    print(f'   of which part has ModulePartVariants: {variant_misses} of {len(misses)}; '
          f'node is "bottom": {bottom_misses} of {len(misses)}')
    print()
    print('4. skipped joints')
    for reason, n in skipped.most_common():
        print(f'   {n}  {reason}')
    print(f'   craft part names that do not resolve: {len(unresolved)} distinct, {sum(unresolved.values())} joints')
    for n, c in unresolved.most_common(30):
        print(f'      {c}  {n}')
    return 0


if __name__ == '__main__':
    sys.exit(main())
