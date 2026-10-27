exec(open(__import__('os').path.join(__import__('os').path.dirname(__file__),'census.py')).read().split("files=[]")[0])
import os,collections
files=[os.path.join(d,f) for d,_,fs in os.walk(os.path.join(root,'saves')) for f in fs if f.endswith('.sfs')]
inf=collections.Counter(); objs=collections.defaultdict(list); sizes=collections.Counter(); first=collections.Counter()
for f in files:
    top,_=parse(open(f,encoding='utf-8-sig',errors='replace').read().splitlines()); g=kids(top,'GAME')[0]; rel=os.path.relpath(f,root)
    for fs in kids(g,'FLIGHTSTATE'):
        ut=float(kv(fs)['UT'])
        for v in kids(fs,'VESSEL'):
            d=kv(v)
            if d.get('type')!='SpaceObject': continue
            D=kv(kids(v,'DISCOVERY')[0]); o=kv(kids(v,'ORBIT')[0])
            if D['lifetime']=='Infinity' and D['state']=='1': inf[rel]+=1
            objs[d['pid']].append((ut,D,tuple(o[k] for k in('SMA','ECC','INC','LPE','LAN','MNA','EPH','REF')),d.get('lct'),rel))
for p,L in objs.items(): sizes[L[0][1]['size']]+=1
print('inf/state1 by file',dict(inf)); print('unique size',sorted(sizes.items()))
ch=collections.Counter()
for p,L in objs.items():
    if len(set(x[0] for x in L))<2: continue
    ch['multiUT']+=1
    ch['orbit same' if len(set(x[2] for x in L))==1 else 'orbit differs']+=1
    ch['disc same' if len(set(tuple(sorted(x[1].items())) for x in L))==1 else 'disc differs']+=1
    if len(set(tuple(sorted(x[1].items())) for x in L))>1:
        for x in sorted(L)[:3]: print('  ',x[0],x[1],x[4])
print(dict(ch))
# lct vs lastObserved
c=collections.Counter()
for p,L in objs.items():
    for ut,D,o,lct,rel in L:
        if lct and D['lastObservedTime']!='0': c['lct==lastObs' if abs(float(lct)-float(D['lastObservedTime']))<1e-3 else 'lct!=lastObs']+=1
print(dict(c))
