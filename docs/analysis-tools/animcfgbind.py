# Part-animation census, config side (doc 21 SS3-SS4). Usage:
#   python animcfgbind.py <GameData> <clips.jsonl> <objects.jsonl>   (jsonl files from animcensus)
# Part config side of the animation census: modules that name clips, and whether those names resolve.
import os,re,sys,json,collections as C
GD=sys.argv[1]; rows=[json.loads(l) for l in open(sys.argv[2])]
clipsByFile=C.defaultdict(set)
for r in rows: clipsByFile[r['file'].lower()].add(r['clip'])
def strip(l): return l.split('//')[0].strip()
def parse(text):
    root={'name':'root','kv':[],'ch':[]}; st=[root]; pending=None
    for raw in text.splitlines():
        l=strip(raw)
        if not l: continue
        while l:
            if l.startswith('{'):
                n={'name':pending or '','kv':[],'ch':[]}; st[-1]['ch'].append(n); st.append(n); pending=None; l=l[1:].strip(); continue
            if l.startswith('}'):
                if len(st)>1: st.pop()
                l=l[1:].strip(); continue
            m=re.match(r'([^=\{\}]+?)\s*=\s*([^\{\}]*)(.*)$',l)
            if m: st[-1]['kv'].append((m.group(1).strip(),m.group(2).strip())); l=m.group(3).strip(); continue
            m=re.match(r'([^\{\}]+?)\s*(\{.*|)$',l); pending=m.group(1).strip(); l=m.group(2).strip()
    return root
objsByFile={}
for l in open(sys.argv[3]):
    o=json.loads(l); objsByFile[o['file'].lower()]=set(o['objects'])
howC=C.Counter(); fallbacks=[]; trf=C.Counter(); trfBad=[]
mods=C.Counter(); keyUse=C.Counter(); res=C.Counter(); bad=[]; perModule=C.defaultdict(C.Counter)
for dp,_,fs in os.walk(GD):
  for fn in fs:
    if not fn.endswith('.cfg'): continue
    p=os.path.join(dp,fn); t=open(p,encoding='utf-8-sig',errors='replace').read()
    for part in [n for n in parse(t)['ch'] if n['name']=='PART']:
      kv=dict(part['kv']); models=[]
      for n in part['ch']:
        if n['name']=='MODEL':
          for k,v in n['kv']:
            if k=='model': models.append(v.lower()+'.mu')
      how='MODEL' if models else None
      if not models:
        mus=sorted(f for f in os.listdir(dp) if f.lower().endswith('.mu'))
        m=kv.get('mesh','')
        if m and not m.lower().endswith('.mu'): m+='.mu'
        if m and os.path.exists(os.path.join(dp,m)): models=[os.path.relpath(os.path.join(dp,m),GD).replace(os.sep,'/').lower()]; how='mesh'
        elif mus: models=[os.path.relpath(os.path.join(dp,f),GD).replace(os.sep,'/').lower() for f in mus]; how=f'fallback(mesh={kv.get("mesh")!r}, {len(mus)} .mu in dir)'
      howC[how.split('(')[0] if how else None]+=1
      if how and how.startswith('fallback'): fallbacks.append((kv.get('name'),how))
      objs=set().union(*[objsByFile.get(m,set()) for m in models]) if models else set()
      clips=set().union(*[clipsByFile.get(m,set()) for m in models]) if models else set()
      for m in [n for n in part['ch'] if n['name']=='MODULE']:
        mk=dict(m['kv']); mn=mk.get('name','?')
        for k,v in m['kv']:
          if re.search(r'anim',k,re.I) and v and not re.match(r'^-?[\d.]+$',v) and v.lower() not in('true','false'):
            if re.search(r'(trf|root)_?name$',k,re.I):
                ok=v in objs; trf[(mn,k,ok)]+=1
                if not ok: trfBad.append((kv.get('name'),mn,k,v))
                continue
            mods[mn]+=1; keyUse[(mn,k)]+=1
            ok = v in clips
            res[ok]+=1; perModule[mn][ok]+=1
            if not ok: bad.append((kv.get('name'),mn,k,v,models,sorted(clips)[:6]))
print("module/key pairs naming an animation (part count):")
for (mn,k),n in sorted(keyUse.items(),key=lambda x:-x[1]): print(f"  {n:4} {mn}.{k}")
print("\nresolution:",dict(res))
for mn,c in sorted(perModule.items()): print(f"  {mn}: resolved {c[True]}, unresolved {c[False]}")
print("\nunresolved:")
for b in bad: print("  ",b)

print("model resolution:",dict(howC))
for f in fallbacks: print("  ",f)
print("transform-name keys:")
for k,n in sorted(trf.items()): print("  ",n,k)
print("  unresolved transforms:",trfBad)
