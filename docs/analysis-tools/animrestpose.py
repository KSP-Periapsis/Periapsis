# Part-animation census: which clip key the model's stored transforms equal (doc 21 SS5). Usage:
#   python animrestpose.py <clips.jsonl> <objects.jsonl>      (both from animcensus)
# For each clip, every transform curve whose target name is unique in its file is compared (tolerance 1e-3,
# quaternion sign folded) with the stored local TRS: equal to the first key, the last key, both, or neither.
import sys,json,collections as C
objs={}
for l in open(sys.argv[2]):
    o=json.loads(l); d=C.defaultdict(list)
    for n,t in zip(o['objects'],o['trs']): d[n].append(t)
    objs[o['file']]=d
comp={'m_LocalPosition':{'x':0,'y':1,'z':2},'m_LocalRotation':{'x':3,'y':4,'z':5,'w':6},'m_LocalScale':{'x':7,'y':8,'z':9}}
verdict=C.Counter()
for l in open(sys.argv[1]):
    r=json.loads(l); c0=c1=none=both=amb=0
    for c in r['curves']:
        fam,_,ax=c['prop'].rpartition('.')
        if fam not in comp or c['keys']==0: continue
        name=c['path'].split('/')[-1] if c['path'] else None
        cands=objs[r['file']].get(name,[]) if name else []
        if len(cands)!=1: amb+=1; continue
        v=cands[0][comp[fam][ax]]
        m0=abs(v-c['v0'])<1e-3; m1=abs(v-c['v1'])<1e-3
        if fam=='m_LocalRotation': m0=m0 or abs(v+c['v0'])<1e-3; m1=m1 or abs(v+c['v1'])<1e-3
        if m0 and m1: both+=1
        elif m0: c0+=1
        elif m1: c1+=1
        else: none+=1
    tot=c0+c1+none
    v=('no discriminating transform curve' if tot==0 else 'stored = FIRST key' if c0/tot>=0.9 else
       'stored = LAST key' if c1/tot>=0.9 else 'stored = NEITHER' if none/tot>=0.9 else 'mixed')
    verdict[v]+=1
    print(f"{v:34} {r['file']} :: {r['clip']}  first={c0} last={c1} neither={none} both={both} ambiguous={amb}")
print(dict(verdict))
