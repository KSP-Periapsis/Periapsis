# Part-animation census: anchor resolution and deploy/wheel transform overlap (doc 21 Block A).
# Usage:
#   python animanchor.py <GameData> <clips.jsonl> <objects.jsonl>
#
# Two checks:
# 1. For each deploy clip (bound by ModuleDeployableSolarPanel, ModuleDeployableAntenna,
#    ModuleDeployableRadiator, ModuleWheelDeployment), check whether every curve target path
#    resolves under the object that carries the animation chunk (the owner).
# 2. For gear/legs: list transforms that both the deploy clip and wheel modules' named
#    transforms (suspensionTransformName, caliperTransformName, wheelTransformName) move.

import os, sys, re, json, collections as C

# --- cfg parser (shared with animcfgbind.py) ---
def strip(l): return l.split('//')[0].strip()
def parse(text):
    root = {'name': 'root', 'kv': [], 'ch': []}
    st = [root]
    pending = None
    for raw in text.splitlines():
        l = strip(raw)
        if not l:
            continue
        while l:
            if l.startswith('{'):
                n = {'name': pending or '', 'kv': [], 'ch': []}
                st[-1]['ch'].append(n)
                st.append(n)
                pending = None
                l = l[1:].strip()
                continue
            if l.startswith('}'):
                if len(st) > 1:
                    st.pop()
                l = l[1:].strip()
                continue
            m = re.match(r'([^=\{\}]+?)\s*=\s*([^\{\}]*)(.*)$', l)
            if m:
                st[-1]['kv'].append((m.group(1).strip(), m.group(2).strip()))
                l = m.group(3).strip()
                continue
            m = re.match(r'([^\{\}]+?)\s*(\{.*|)$', l)
            pending = m.group(1).strip()
            l = m.group(2).strip()
    return root

GD = sys.argv[1]
clips_rows = [json.loads(l) for l in open(sys.argv[2])]
objs_rows = [json.loads(l) for l in open(sys.argv[3])]

# Build per-file object path sets (all paths in the hierarchy)
objs_by_file = {}
paths_by_file = {}
for o in objs_rows:
    f = o['file'].lower()
    objs_by_file[f] = set(o.get('objects', []))
    paths_by_file[f] = set(o.get('paths', []))

# Build per-file clip data keyed by clip name
clips_by_file = C.defaultdict(dict)
for r in clips_rows:
    clips_by_file[r['file'].lower()][r['clip']] = r

# --- Part 1: anchor resolution ---
# For each deploy clip, check whether every curve target path resolves under the owner.
# A target path resolves if, when split by '/', the first component matches the owner's
# last component (or the owner is root and the path is just a name), and the full path
# exists in the file's path set relative to the owner.

DEPLOY_MODULES = {
    'ModuleDeployableSolarPanel', 'ModuleDeployableAntenna',
    'ModuleDeployableRadiator', 'ModuleWheelDeployment',
}
WHEEL_MODULES = {
    'ModuleWheelBase', 'ModuleWheelSuspension', 'ModuleWheelSteering', 'ModuleWheelDamage',
}
WHEEL_TRF_KEYS = {
    'suspensionTransformName', 'caliperTransformName', 'wheelTransformName',
    'clipObject', 'animationTrfName', 'deployTargetTransformName',
    'retractTransformName',
}

total_clips = 0
total_curves = 0
resolved_curves = 0
unresolved = []

# Per-part: collect deploy clip name and wheel transform names
part_deploy_clips = {}  # (part_name) -> (clip_name, model_file)
part_wheel_trfs = {}    # (part_name) -> set of transform names

for dp, _, fs in os.walk(GD):
    if 'zDeprecated' in dp:
        continue
    for fn in fs:
        if not fn.endswith('.cfg'):
            continue
        t = open(os.path.join(dp, fn), encoding='utf-8-sig', errors='replace').read()
        for part in [n for n in parse(t)['ch'] if n['name'] == 'PART']:
            kv = dict(part['kv'])
            part_name = kv.get('name', '?')

            # Resolve model files
            models = []
            for n in part['ch']:
                if n['name'] == 'MODEL':
                    for k, v in n['kv']:
                        if k == 'model':
                            models.append(v.lower() + '.mu')
            if not models:
                mus = sorted(f for f in os.listdir(dp) if f.lower().endswith('.mu'))
                m = kv.get('mesh', '')
                if m and not m.lower().endswith('.mu'):
                    m += '.mu'
                if m and os.path.exists(os.path.join(dp, m)):
                    models = [os.path.relpath(os.path.join(dp, m), GD).replace(os.sep, '/').lower()]
                elif mus:
                    models = [os.path.relpath(os.path.join(dp, f), GD).replace(os.sep, '/').lower() for f in mus[:1]]

            # Collect deploy clip names from modules
            for mod in [n for n in part['ch'] if n['name'] == 'MODULE']:
                mkv = dict(mod['kv'])
                mn = mkv.get('name', '?')

                if mn in DEPLOY_MODULES:
                    clip_name = None
                    if mn == 'ModuleWheelDeployment':
                        clip_name = mkv.get('animationStateName')
                    else:
                        clip_name = mkv.get('animationName')

                    if clip_name:
                        for m in models:
                            ml = m.lower()
                            if ml in clips_by_file and clip_name in clips_by_file[ml]:
                                part_deploy_clips[part_name] = (clip_name, ml)

                if mn in WHEEL_MODULES or mn in DEPLOY_MODULES:
                    for k, v in mod['kv']:
                        if k in WHEEL_TRF_KEYS and v:
                            if part_name not in part_wheel_trfs:
                                part_wheel_trfs[part_name] = set()
                            part_wheel_trfs[part_name].add(v)

# Now check resolution: for each part with a deploy clip, check every curve target path
for part_name, (clip_name, model_file) in sorted(part_deploy_clips.items()):
    clip_data = clips_by_file.get(model_file, {}).get(clip_name)
    if not clip_data:
        continue
    owner_path = clip_data.get('ownerPath', '')
    file_paths = paths_by_file.get(model_file, set())

    total_clips += 1
    for cv in clip_data['curves']:
        total_curves += 1
        target = cv['path']
        # The target path is relative to the owner. The full path in the file's tree
        # would be owner_path + "/" + target (or just target if owner is root).
        if owner_path:
            full_path = owner_path + '/' + target
        else:
            full_path = target

        # Check if this full path exists in the file's path set
        if full_path in file_paths:
            resolved_curves += 1
        else:
            # Also check just the target name against all object names (lenient match)
            leaf = target.split('/')[-1] if '/' in target else target
            leaf_match = leaf in objs_by_file.get(model_file, set())
            unresolved.append((part_name, clip_name, target, owner_path, full_path, leaf_match))

print("=== Part 1: Anchor resolution for deploy clips ===")
print(f"Deploy clips checked: {total_clips}")
print(f"Curves checked: {total_curves}")
print(f"Resolved: {resolved_curves} of {total_curves}")
if unresolved:
    print(f"Unresolved ({len(unresolved)}):")
    for u in unresolved:
        print(f"  part={u[0]} clip={u[1]} target='{u[2]}' owner='{u[3]}' full='{u[4]}' leaf_match={u[5]}")
else:
    print("All target paths resolve under their animation chunk owner.")

# --- Part 2: Deploy/wheel transform overlap ---
print("\n=== Part 2: Deploy/wheel transform overlap ===")
overlap_parts = []
for part_name in sorted(part_deploy_clips.keys()):
    if part_name not in part_wheel_trfs:
        continue
    clip_name, model_file = part_deploy_clips[part_name]
    clip_data = clips_by_file.get(model_file, {}).get(clip_name)
    if not clip_data:
        continue

    # Transforms the deploy clip animates (leaf names from target paths)
    clip_trfs = set()
    for cv in clip_data['curves']:
        leaf = cv['path'].split('/')[-1] if '/' in cv['path'] else cv['path']
        if leaf:
            clip_trfs.add(leaf)

    wheel_trfs = part_wheel_trfs.get(part_name, set())
    shared = clip_trfs & wheel_trfs
    if shared:
        overlap_parts.append((part_name, clip_name, sorted(shared), sorted(wheel_trfs)))

if overlap_parts:
    print(f"Parts with deploy/wheel transform overlap: {len(overlap_parts)}")
    for p in overlap_parts:
        print(f"  {p[0]}: clip={p[1]} shared={p[2]} wheel_trfs={p[3]}")
else:
    print("No deploy/wheel transform overlap found.")
