exec(open(__import__('os').path.join(__import__('os').path.dirname(__file__),'census.py')).read().split("files=[]")[0])
import os,collections
files=[os.path.join(d,f) for d,_,fs in os.walk(os.path.join(root,'saves')) for f in fs if f.endswith('.sfs')]
st=collections.Counter(); rem=[]; spawn=[]
for f in files:
    top,_=parse(open(f,encoding='utf-8-sig',errors='replace').read().splitlines()); g=kids(top,'GAME')[0]; rel=os.path.relpath(f,root)
    for s in kids(g,'SCENARIO'):
        d=kv(s)
        if d['name']=='ScenarioDiscoverableObjects': print('SDO',rel,'lastSeed',d['lastSeed'],'untr',d.get('untrackedIDs','<absent>')[:60],'disc',d.get('discoveredIDs','<absent>')[:60])
        if d['name']=='SentinelScenario':
            ut=float(kv(kids(g,'FLIGHTSTATE')[0])['UT']); spawn.append(float(d['NextSpawnTime'])-ut)
    for fs in kids(g,'FLIGHTSTATE'):
        ut=float(kv(fs)['UT']); n=0
        for v in kids(fs,'VESSEL'):
            d=kv(v)
            if d.get('type')!='SpaceObject': continue
            n+=1
            D=kv(kids(v,'DISCOVERY')[0]); st[(D['state'],D['lifetime']=='Infinity',D['refTime'])]+=1
            if D['lifetime']!='Infinity': rem.append(float(D['lastObservedTime'])+float(D['lifetime'])-ut)
            p=kids(v,'PART')[0]
            if kids(p,'MODULE') or D['state']!='1':
                o=kv(kids(v,'ORBIT')[0])
                print('  ',rel,d['name'],'sit',d['sit'],'ref',o['REF'],'SMA',o['SMA'][:12],'ECC',o['ECC'][:6],'D',D,'mass',kv(p)['mass'],'mods',[ (kv(m)['name'],kv(m).get('prefabBaseURL'),kv(m).get('currentMass')) for m in kids(p,'MODULE')], 'res',[kv(r) for r in kids(p,'RESOURCE')], 'ctrl',d.get('ctrl'),'parts',len(kids(v,'PART')))
        if n: print(rel,'UT',round(ut),'spaceobjects',n)
print(st); rem.sort(); print('expiry-UT n',len(rem),rem[:3],rem[len(rem)//2],rem[-3:])
spawn.sort(); print('NextSpawn-UT',[round(x) for x in spawn])
