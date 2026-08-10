static class T20b
{
    public static void Run(string[] files)
    {
        var known = new Dictionary<uint,int>(){ {14,3},{15,2},{16,2},{17,3},{18,4} };
        // hypothesis: [20][vc * W values][boneCount * B floats][19]
        var votes = new Dictionary<string,int>();
        int cases=0;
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
                                if(t==19||t==20) break;
                                if(known.TryGetValue(t,out int c)){ r+=4+(long)vc*c*4; continue; }
                                break;
                            }
                            if(r+4<=e && BitConverter.ToUInt32(b,(int)r)==20)
                            {
                                cases++;
                                for(int w=1;w<=12;w++)
                                for(int bp=0;bp<=20;bp+=4)
                                {
                                    long nx=r+4+(long)vc*w*4+(long)bones*bp*4;
                                    if(nx+4>e) continue;
                                    if(BitConverter.ToUInt32(b,(int)nx)==19)
                                    { string k=$"W={w},bindposeFloats={bp}"; votes[k]=votes.TryGetValue(k,out var v)?v+1:1; }
                                }
                            }
                        }
                        break;
                    }
                    if(end<0||end>e) break;
                    p=(int)end;
                }
            }
        }
        Console.WriteLine($"skinned meshes reaching sub-tag 20: {cases}\n");
        Console.WriteLine("combinations where the next value is exactly 19:");
        foreach(var kv in votes.OrderByDescending(x=>x.Value).Take(12)) Console.WriteLine($"   {kv.Key,-28} x{kv.Value}");
    }
}
