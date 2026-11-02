import sys, os, glob, collections
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from craftparse import parse, parts_of, getall, get1
ROOT=sys.argv[1]
files = sorted(glob.glob(os.path.join(ROOT, '**', '*.craft'), recursive=True))
DECOUP = {'ModuleDecouple','ModuleAnchoredDecoupler','ModuleProceduralFairing','ModuleServiceModule'}
c_se=collections.defaultdict(collections.Counter)
sb=[0,0]
for f in files:
    stock = os.sep.join(['Ships']) in f and ('Ships\VAB' in f or 'Ships\SPH' in f or 'Ships/VAB' in f or 'Ships/SPH' in f)
    P=parts_of(parse(f)); ids=[get1(p,'part') for p in P]; idx={}
    for i,pid in enumerate(ids): idx.setdefault(pid,i)
    indeg=collections.Counter()
    for p in P:
        for L in getall(p,'link'): indeg[idx[L]]+=1
    r=[i for i in range(len(P)) if indeg[i]==0][0]
    isdec=lambda i: any(get1(x,'name') in DECOUP for x in P[i]['children'] if x['name']=='MODULE')
    if stock:
        sb[1]+=1; sb[0]+= int(get1(P[r],'dstg'))==int(isdec(r))
    for p in P:
        for m in p['children']:
            if m['name']=='MODULE': c_se[get1(m,'name')][get1(m,'stagingEnabled','ABSENT')]+=1
for k in ['LaunchClamp','ModuleParachute','ModuleEngines','ModuleEnginesFX','MultiModeEngine','ModuleReactionWheel','ModuleLight','ModuleDataTransmitter','ModuleScienceExperiment','ModuleDeployableSolarPanel','ModuleDockingNode','ModuleAnchoredDecoupler','ModuleDecouple','ModuleGenerator','ModuleRCSFX']:
    print(k, dict(c_se.get(k,{})))
print('stock link-root base', sb)
