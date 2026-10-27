import sys,os,re,collections,math
root=sys.argv[1]
def parse(lines,i=0):
    node={'_k':[],'_c':[]}
    while i<len(lines):
        l=lines[i].strip(); i+=1
        if l.startswith('//') or not l: continue
        if l=='}': return node,i
        if '=' in l:
            k,v=l.split('=',1); node['_k'].append((k.strip(),v.strip())); continue
        if l=='{': continue
        name=l
        if i<len(lines) and lines[i].strip()=='{': i+=1
        elif l.endswith('{'): name=l[:-1].strip()
        c,i=parse(lines,i); c['_n']=name; node['_c'].append(c)
    return node,i
def kv(n): return dict(n['_k'])
def kids(n,name): return [c for c in n['_c'] if c['_n']==name]
files=[]
for d,_,fs in os.walk(os.path.join(root,'saves')):
    for f in fs:
        if f.endswith('.sfs'): files.append(os.path.join(d,f))
print('sfs files',len(files))
scen=collections.defaultdict(lambda: collections.defaultdict(collections.Counter)); scenfiles=collections.Counter()
vk=collections.defaultdict(collections.Counter); nves=0; filesWith=0; objs=collections.defaultdict(list)
modk=collections.defaultdict(collections.Counter); disc=collections.defaultdict(collections.Counter)
partk=collections.Counter(); orbit=collections.defaultdict(list); refs=collections.Counter(); names=collections.Counter()
for f in files:
    lines=open(f,encoding='utf-8-sig',errors='replace').read().splitlines()
    top,_=parse(lines)
    g=kids(top,'GAME')[0]
    rel=os.path.relpath(f,root)
    for s in kids(g,'SCENARIO'):
        n=kv(s).get('name')
        if n in('SentinelScenario','DiscoverableObjects','ScenarioDiscoverableObjects'):
            scenfiles[n]+=1
            for k,v in s['_k']:
                if k not in('NextSpawnTime','lastSeed','untrackedIDs','discoveredIDs'): scen[n][k][v]+=1
                else: scen[n][k]['<'+('empty' if not v else 'set')+'>']+=1
            for c in s['_c']: scen[n]['child:'+c['_n']][' | '.join(a+'='+b for a,b in c['_k'])]+=1
    any_=False
    for fs in kids(g,'FLIGHTSTATE'):
        ut=kv(fs).get('UT')
        for v in kids(fs,'VESSEL'):
            d=kv(v)
            if d.get('type')!='SpaceObject': continue
            any_=True; nves+=1
            for k in('sit','landed','splashed','lastUT','ctrl','root','vesselSpawning','prst','altDispState'):
                vk[k][d.get(k)]+=1
            names[re.sub(r'[A-Z]{3}-\d{3}','XXX-nnn',d.get('name',''))]+=1
            o=kv(kids(v,'ORBIT')[0]); refs[o['REF']]+=1
            for k in('SMA','ECC','INC'): orbit[(o['REF'],k)].append(float(o[k]))
            for dn in kids(v,'DISCOVERY'):
                for k,x in dn['_k']:
                    disc[k][x if k!='lastObservedTime' else '<num>']+=1
            for p in kids(v,'PART'):
                pk=kv(p); partk[(pk['name'],pk.get('mass'))]+=1
                for m in kids(p,'MODULE'):
                    mn=kv(m)['name']
                    for k,x in m['_k']:
                        if k!='name': modk[mn][(k, x if len(x)<40 else x[:40])]+=1
                    for c in m['_c']: modk[mn][('child',c['_n'])]+=1
                for r in kids(p,'RESOURCE'):
                    modk['RESOURCE'][tuple(sorted(kv(r).items()))]+=1
            objs[d['pid']].append((rel,ut,d['name'],kv(kids(v,'DISCOVERY')[0]) if kids(v,'DISCOVERY') else {},o))
    filesWith+=any_
print('SpaceObject vessels',nves,'in files',filesWith)
for n in scen:
    print('\nSCENARIO',n,'in',scenfiles[n],'files')
    for k,c in scen[n].items(): print('  ',k,dict(c))
print('\nvessel keys'); [print('  ',k,dict(c)) for k,c in vk.items()]
print('names',dict(names)); print('refs',dict(refs)); print('parts',dict(partk))
print('\nDISCOVERY'); [print('  ',k,dict(c)) for k,c in disc.items()]
print('\nmodules'); [print('  ',k,dict(c)) for k,c in modk.items()]
print('\norbits')
for (r,k),L in sorted(orbit.items()): L.sort(); print('  ref',r,k,'n',len(L),'min',L[0],'med',L[len(L)//2],'max',L[-1])
print('\nunique objects',len(objs))
multi={p:L for p,L in objs.items() if len(set((x[1]) for x in L))>1}
print('objects seen at >1 UT',len(multi))
for p,L in list(multi.items())[:6]:
    print(p)
    for rel,ut,nm,dd,o in L: print('   ',rel,'UT',ut,nm,dd,'SMA',o['SMA'],'MNA',o['MNA'],'EPH',o['EPH'])
