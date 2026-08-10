// Hypothesis: tag 25 = 2-byte prefix followed by an embedded mesh in the tag-7 layout.
// Under it, constant 13 sits at s+6, vertexCount at s+10, submeshCount at s+14, constant 14 at s+18.
static class T25b
{
    static readonly Dictionary<uint,int> Comps = new(){ {14,3},{15,2},{16,2},{17,3},{18,4} };
    public static void Run(string[] files)
    {
        int total=0, hdrOk=0, parsed=0;
        var vcounts=new Dictionary<uint,int>();
        var chains=new Dictionary<string,int>();
        var leftover=new Dictionary<int,int>();
        var prefix=new Dictionary<string,int>();
        var fails=new Dictionary<string,int>();
        foreach (var f in files)
        {
            var b=File.ReadAllBytes(f); int treeEnd=Anchor.ObjectTreeEnd(b);
            foreach (var (s,e) in MeshProbe.EnumSpans(b,treeEnd))
            {
                if (BitConverter.ToUInt32(b,s)!=25 || s+22>e) continue;
                total++;
                if (BitConverter.ToUInt32(b,s+6)!=13 || BitConverter.ToUInt32(b,s+18)!=14) { Bump(fails,"consts"); continue; }
                hdrOk++;
                prefix[$"{b[s+4]},{b[s+5]}"] = prefix.TryGetValue($"{b[s+4]},{b[s+5]}", out var pc)?pc+1:1;
                uint vc=BitConverter.ToUInt32(b,s+10), sub=BitConverter.ToUInt32(b,s+14);
                if (vc<1||vc>400000||sub<1||sub>16) { Bump(fails,"hdrRange"); continue; }
                vcounts[vc]=vcounts.TryGetValue(vc,out var q)?q+1:1;
                long p=s+18; var seq=new List<uint>(); bool bad=false;
                while(true){
                    if(p+4>e){bad=true;Bump(fails,"eof");break;}
                    uint t=BitConverter.ToUInt32(b,(int)p);
                    if(t==19){p+=4;break;}
                    if(!Comps.TryGetValue(t,out int c)){bad=true;Bump(fails,$"subtag:{t}");break;}
                    seq.Add(t); p+=4+(long)vc*c*4;
                }
                if(bad) continue;
                var r=new R(b,(int)p);
                for(uint i=0;i<sub&&!bad;i++){
                    if(!r.Can(4)){bad=true;Bump(fails,"idxEof");break;}
                    uint cnt=r.U32();
                    if(cnt==0||cnt%3!=0||!r.Can((int)cnt*4)){bad=true;Bump(fails,"idxCount");break;}
                    for(uint k=0;k<cnt;k++) if(r.U32()>=vc){bad=true;Bump(fails,"idxRange");break;}
                }
                if(bad) continue;
                parsed++;
                var key=string.Join(",",seq); chains[key]=chains.TryGetValue(key,out var q2)?q2+1:1;
                int left=e-r.P; leftover[left]=leftover.TryGetValue(left,out var q3)?q3+1:1;
            }
        }
        Console.WriteLine($"tag-25 chunks: {total}   header constants match: {hdrOk}   fully parsed: {parsed}  ({(total>0?parsed*100.0/total:0):0.0}%)\n");
        Console.WriteLine("two prefix bytes before the embedded mesh:");
        foreach (var kv in prefix.OrderByDescending(x=>x.Value).Take(6)) Console.WriteLine($"   ({kv.Key})  x{kv.Value}");
        Console.WriteLine("\nembedded-mesh vertex counts (top 10):");
        foreach (var kv in vcounts.OrderByDescending(x=>x.Value).Take(10)) Console.WriteLine($"   vc={kv.Key,6} x{kv.Value}");
        Console.WriteLine("\nsub-array chains:");
        foreach (var kv in chains.OrderByDescending(x=>x.Value).Take(8)) Console.WriteLine($"   [{kv.Key}]  x{kv.Value}");
        Console.WriteLine("\nbytes remaining in span after the tag-25 chunk:");
        foreach (var kv in leftover.OrderByDescending(x=>x.Value).Take(8)) Console.WriteLine($"   {kv.Key,7} x{kv.Value}");
        if(fails.Count>0){Console.WriteLine("\nfailures:");foreach(var kv in fails.OrderByDescending(x=>x.Value).Take(8))Console.WriteLine($"   {kv.Key,-14} x{kv.Value}");}
    }
    static void Bump(Dictionary<string,int> d,string k)=>d[k]=d.TryGetValue(k,out var v)?v+1:1;
}
