static class T9Sub
{
    static readonly Dictionary<uint,int> Comps = new(){ {14,3},{15,2},{16,2},{17,3},{18,4},{20,4} };
    public static void Run(string[] files)
    {
        var unknown=new Dictionary<uint,int>();
        var chains=new Dictionary<string,int>();
        var solved=new Dictionary<string,int>();
        foreach (var f in files)
        {
            var b=File.ReadAllBytes(f); int treeEnd=Anchor.ObjectTreeEnd(b);
            foreach (var (s,e) in MeshProbe.EnumSpans(b,treeEnd))
            {
                int p=s;
                while(p<e)
                {
                    long end=Walk.ChunkEnd(b,p,e,out uint tag);
                    if(tag==9)
                    {
                        int q=p+4+8+24+4+1;
                        uint bones=BitConverter.ToUInt32(b,q); q+=4;
                        bool bad=false;
                        for(uint i=0;i<bones;i++) if(T2Parse.StrictStr(b,ref q,e)==null){bad=true;break;}
                        if(!bad && q+16<=e && BitConverter.ToUInt32(b,q)==13)
                        {
                            uint vc=BitConverter.ToUInt32(b,q+4);
                            long r=q+12; var seq=new List<string>();
                            while(r+4<=e)
                            {
                                uint t=BitConverter.ToUInt32(b,(int)r);
                                if(t==19){seq.Add("19");break;}
                                if(Comps.TryGetValue(t,out int c)){seq.Add(t.ToString()); r+=4+(long)vc*c*4; continue;}
                                // unknown: try component counts that land on a plausible next tag
                                unknown[t]=unknown.TryGetValue(t,out var uu)?uu+1:1;
                                int found=-1;
                                foreach(int cc in new[]{1,2,3,4,5,6,8})
                                {
                                    long nx=r+4+(long)vc*cc*4;
                                    if(nx+4>e) continue;
                                    uint nt=BitConverter.ToUInt32(b,(int)nx);
                                    if(nt==19||Comps.ContainsKey(nt)){found=cc;break;}
                                }
                                if(found<0){seq.Add($"{t}:?");break;}
                                solved[$"{t}={found}comp"]=solved.TryGetValue($"{t}={found}comp",out var sv)?sv+1:1;
                                seq.Add($"{t}:{found}"); r+=4+(long)vc*found*4;
                            }
                            var key=string.Join(",",seq);
                            chains[key]=chains.TryGetValue(key,out var q3)?q3+1:1;
                        }
                        break;
                    }
                    if(end<0||end>e) break;
                    p=(int)end;
                }
            }
        }
        Console.WriteLine("unknown sub-tags inside skinned meshes:");
        foreach(var kv in unknown.OrderByDescending(x=>x.Value)) Console.WriteLine($"   tag {kv.Key,4} x{kv.Value}");
        Console.WriteLine("\ninferred component counts:");
        foreach(var kv in solved.OrderByDescending(x=>x.Value)) Console.WriteLine($"   {kv.Key} x{kv.Value}");
        Console.WriteLine("\nsub-array chains:");
        foreach(var kv in chains.OrderByDescending(x=>x.Value).Take(8)) Console.WriteLine($"   [{kv.Key}] x{kv.Value}");
    }
}
