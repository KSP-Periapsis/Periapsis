static class T20
{
    public static void Run(string[] files)
    {
        // For skinned meshes: chain is 14,15,17,18,20,... Solve tag 20's component count by
        // requiring the next value to be 19 (index section) or a known sub-tag.
        var known = new Dictionary<uint,int>(){ {14,3},{15,2},{16,2},{17,3},{18,4} };
        var votes = new Dictionary<int,int>();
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
                            long r=q+12;
                            while(r+4<=e)
                            {
                                uint t=BitConverter.ToUInt32(b,(int)r);
                                if(t==19) break;
                                if(known.TryGetValue(t,out int c)){ r+=4+(long)vc*c*4; continue; }
                                if(t==20)
                                {
                                    for(int cc=1;cc<=12;cc++)
                                    {
                                        long nx=r+4+(long)vc*cc*4;
                                        if(nx+4>e) break;
                                        uint nt=BitConverter.ToUInt32(b,(int)nx);
                                        if(nt==19||known.ContainsKey(nt))
                                            votes[cc]=votes.TryGetValue(cc,out var v)?v+1:1;
                                    }
                                }
                                break;
                            }
                        }
                        break;
                    }
                    if(end<0||end>e) break;
                    p=(int)end;
                }
            }
        }
        Console.WriteLine("candidate component counts for sub-tag 20 (votes = skinned meshes where it lands on 19 or a known tag):");
        foreach(var kv in votes.OrderByDescending(x=>x.Value)) Console.WriteLine($"   {kv.Key,2} components  x{kv.Value}");
    }
}
