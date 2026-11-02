import sys, os, glob, collections
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from craftparse import parse, parts_of, getall, get1
files = sorted(glob.glob(os.path.join(sys.argv[1], '**', '*.craft'), recursive=True))
DECOUP = {'ModuleDecouple','ModuleAnchoredDecoupler','ModuleProceduralFairing','ModuleServiceModule'}
tot=ok=0; base=0; nb=0
for f in files:
    P = parts_of(parse(f)); ids=[get1(p,'part') for p in P]; idx={}
    for i,pid in enumerate(ids): idx.setdefault(pid,i)
    und=collections.defaultdict(set)
    for i,p in enumerate(P):
        for L in getall(p,'link'):
            j=idx[L]; und[i].add(j); und[j].add(i)
    isdec=lambda i: any(get1(x,'name') in DECOUP for x in P[i]['children'] if x['name']=='MODULE')
    # tree rooted at first PART (BFS)
    par={0:None}; order=[0]; q=[0]
    while q:
        n=q.pop()
        for c in und[n]:
            if c not in par: par[c]=n; q.append(c)
    nb+=1; base += int(get1(P[0],'dstg')) == int(isdec(0))
    for c,n in par.items():
        if n is None: continue
        tot+=1
        d=int(get1(P[c],'dstg'))-int(get1(P[n],'dstg'))
        ok += d==int(isdec(n))+int(isdec(c))
print('first-PART rooted: edges',tot,'ok',ok,'base',base,'/',nb)
