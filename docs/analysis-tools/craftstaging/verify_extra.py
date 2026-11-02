import sys, os, glob, collections
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from craftparse import parse, parts_of, getall, get1
ROOT = sys.argv[1]
files = sorted(glob.glob(os.path.join(ROOT, '**', '*.craft'), recursive=True))
DECOUP = {'ModuleDecouple','ModuleAnchoredDecoupler','ModuleProceduralFairing','ModuleServiceModule'}
cat = collections.Counter(); catok = collections.Counter()
base_ok = 0; base_n = 0; dec_false_sqor = 0; dec_false = 0
se_false_mod = collections.Counter(); total_mod = 0; false_mod = 0
proto = None
for f in files:
    P = parts_of(parse(f))
    ids = [get1(p,'part') for p in P]; idx={}
    for i,pid in enumerate(ids): idx.setdefault(pid,i)
    indeg=collections.Counter(); kids=collections.defaultdict(list)
    for i,p in enumerate(P):
        for L in getall(p,'link'):
            j=idx[L]; kids[i].append(j); indeg[j]+=1
    roots=[i for i in range(len(P)) if indeg[i]==0]
    r=roots[0]
    isdec=lambda i: any(get1(x,'name') in DECOUP for x in P[i]['children'] if x['name']=='MODULE')
    base_n+=1; base_ok += (int(get1(P[r],'dstg'))==(1 if isdec(r) else 0))
    if os.path.basename(f)=='Prospector Rover.craft': proto=(r, [(i,get1(P[i],'partName'),get1(P[i],'dstg'),isdec(i)) for i in range(len(P))][:20])
    for i,p in enumerate(P):
        for m in p['children']:
            if m['name']!='MODULE': continue
            total_mod+=1
            se=get1(m,'stagingEnabled','ABSENT')
            if se=='False':
                false_mod+=1; se_false_mod[get1(m,'name')]+=1
                if get1(m,'name')=='ModuleDecouple' and int(get1(p,'sqor','-9'))>=0: dec_false_sqor+=1
    for n,ch in kids.items():
        for c in ch:
            ip=int(isdec(n)); ic=int(isdec(c))
            d=int(get1(P[c],'dstg'))-int(get1(P[n],'dstg'))
            key=(ip,ic); cat[key]+=1; catok[key]+= (d==ip+ic)
print('FILES',len(files),'base dstg(link root)=[decoupler]',base_ok,'/',base_n)
print('PROSPECTOR', proto)
print('MODULES total',total_mod,'False',false_mod)
print('FALSE by module', se_false_mod.most_common())
print('ModuleDecouple False with sqor>=0', dec_false_sqor)
tot=sum(cat.values()); ok=sum(catok.values())
print('EDGES total',tot,'ok',ok)
for k in sorted(cat): print('CAT parent_dec,child_dec',k, catok[k],'/',cat[k])
