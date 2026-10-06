# Part-animation census: module transform names and pivot/deploy-clip overlap (doc 21 SS4). Usage:
#   python animtrfcheck.py <GameData> <clips.jsonl> <objects.jsonl>
import sys,json,re,collections as C
exec(open(__file__.replace('animtrfcheck','animcfgbind')).read().split("mods=C.Counter();")[0].split("objsByFile={}")[0])
objsByFile={}
for l in open(sys.argv[3]):
    o=json.loads(l); objsByFile[o['file'].lower()]=set(o['objects'])
curvesByFile=C.defaultdict(list)
for r in rows: curvesByFile[r['file'].lower()].append(r)
TK=re.compile(r'(TransformName|TrfName|pivotName|breakName|ColliderName|RendererName|lightName|clipObject|destroyOnBreakObject|RootName)$',re.I)
res=C.Counter(); bad=[]; conflict=[]
import os
for dp,_,fs in os.walk(GD):
  if 'zDeprecated' in dp: continue
  for fn in fs:
    if not fn.endswith('.cfg'): continue
    t=open(os.path.join(dp,fn),encoding='utf-8-sig',errors='replace').read()
    for part in [n for n in parse(t)['ch'] if n['name']=='PART']:
      kv=dict(part['kv']); models=[]
      for n in part['ch']:
        if n['name']=='MODEL': models+=[v.lower()+'.mu' for k,v in n['kv'] if k=='model']
      if not models:
        mus=sorted(f for f in os.listdir(dp) if f.lower().endswith('.mu')); m=kv.get('mesh','')
        if m and not m.lower().endswith('.mu'): m+='.mu'
        models=[os.path.relpath(os.path.join(dp,m if m and os.path.exists(os.path.join(dp,m)) else f),GD).replace(os.sep,'/').lower() for f in (mus[:1] if not (m and os.path.exists(os.path.join(dp,m))) else [m])]
      objs=set().union(*[objsByFile.get(m,set()) for m in models])
      if not objs: continue
      for mod in [n for n in part['ch'] if n['name']=='MODULE']:
        mk=dict(mod['kv']); mn=mk.get('name','?')
        if mn not in ('ModuleDeployableSolarPanel','ModuleDeployableAntenna','ModuleDeployableRadiator','ModuleWheelDeployment','ModuleWheelBase','ModuleWheelSuspension','ModuleWheelSteering','ModuleWheelDamage','ModuleLight'): continue
        for k,v in mod['kv']:
          if TK.search(k) and v:
            ok=v in objs; res[(mn,k,ok)]+=1
            if not ok: bad.append((kv.get('name'),mn,k,v))
        piv=mk.get('pivotName'); an=mk.get('animationName')
        if piv and an:
          for m in models:
            for r in curvesByFile.get(m,[]):
              if r['clip']!=an: continue
              hit=[c['prop'] for c in r['curves'] if c['path'].split('/')[-1]==piv]
              conflict.append((kv.get('name'),mn,piv,an,len(hit),sorted(set(hit))[:4]))
for k,n in sorted(res.items()): print(n,k)
print("unresolved:",bad)
print("\npivot vs deploy clip (part, module, pivot, clip, curves on pivot, props):")
for c in conflict: print("  ",c)
