// Two targets: what follows a mesh chunk (-> renderer chunk + termination), and tag 25's header.
static class Next
{
    static readonly Dictionary<uint,int> Comps = new(){ {14,3},{15,2},{16,2},{17,3},{18,4} };

    // exact end of a mesh chunk starting at s, or -1
    public static long MeshEnd(byte[] b, int s, int e)
    {
        if (BitConverter.ToUInt32(b,s)!=7 || s+20>e) return -1;
        if (BitConverter.ToUInt32(b,s+4)!=13) return -1;
        uint vc=BitConverter.ToUInt32(b,s+8), sub=BitConverter.ToUInt32(b,s+12);
        if (vc>400000||sub<1||sub>16) return -1;   // vc may be 0: empty meshes exist
        long p=s+16;
        while(true){
            if(p+4>e) return -1;
            uint t=BitConverter.ToUInt32(b,(int)p);
            if(t==19){p+=4;break;}
            if(!Comps.TryGetValue(t,out int c)) return -1;
            p+=4+(long)vc*c*4;
        }
        var r=new R(b,(int)p);
        for(uint i=0;i<sub;i++){
            if(!r.Can(4)) return -1;
            uint cnt=r.U32();
            if(cnt%3!=0||!r.Can((int)cnt*4)) return -1;
            for(uint k=0;k<cnt;k++) if(r.U32()>=vc) return -1;
        }
        return r.P;
    }

    public static void After(string[] files)
    {
        var tagAfter = new Dictionary<uint,int>();
        var sizeByTag = new Dictionary<uint,Dictionary<int,int>>();
        int atSpanEnd=0, total=0;
        foreach (var f in files)
        {
            var b=File.ReadAllBytes(f); int treeEnd=Anchor.ObjectTreeEnd(b);
            foreach (var (s,e) in MeshProbe.EnumSpans(b,treeEnd))
            {
                long me = MeshEnd(b,s,e);
                if (me<0) continue;
                total++;
                if (me==e) { atSpanEnd++; continue; }
                if (me+4>e) continue;
                uint t=BitConverter.ToUInt32(b,(int)me);
                tagAfter[t]=tagAfter.TryGetValue(t,out var c)?c+1:1;
                int size=(int)(e-me);
                if(!sizeByTag.TryGetValue(t,out var d)) sizeByTag[t]=d=new();
                d[size]=d.TryGetValue(size,out var q)?q+1:1;
            }
        }
        Console.WriteLine($"mesh chunks with known end: {total}   ending exactly at span end: {atSpanEnd}\n");
        Console.WriteLine("tag immediately following the mesh chunk:");
        foreach (var kv in tagAfter.OrderByDescending(x=>x.Value))
        {
            var sizes=sizeByTag[kv.Key].OrderByDescending(x=>x.Value).Take(5).Select(x=>$"{x.Key}x{x.Value}");
            Console.WriteLine($"   tag {kv.Key,4}  x{kv.Value,-6}  remaining-bytes: {string.Join("  ",sizes)}");
        }
    }

    public static void T25(string[] files)
    {
        var slot=new Dictionary<int,Dictionary<uint,int>>();
        for(int i=0;i<6;i++) slot[i]=new();
        var strAt=new Dictionary<int,int>();
        int n=0;
        foreach (var f in files)
        {
            var b=File.ReadAllBytes(f); int treeEnd=Anchor.ObjectTreeEnd(b);
            foreach (var (s,e) in MeshProbe.EnumSpans(b,treeEnd))
            {
                if (BitConverter.ToUInt32(b,s)!=25 || s+28>e) continue;
                n++;
                for(int i=0;i<6;i++){
                    uint v=BitConverter.ToUInt32(b,s+4+i*4);
                    var d=slot[i]; d[v]=d.TryGetValue(v,out var c)?c+1:1;
                }
                // does a string appear early in the payload?
                for(int off=4;off<=24;off+=1){
                    var r=new R(b,s+off);
                    var st=r.PeekStr();
                    if(st!=null&&st.Length>=3){ strAt[off]=strAt.TryGetValue(off,out var q)?q+1:1; break; }
                }
            }
        }
        Console.WriteLine($"tag-25 chunks sampled: {n}\n");
        for(int i=0;i<6;i++){
            var top=slot[i].OrderByDescending(x=>x.Value).Take(6).Select(x=>$"{x.Key}x{x.Value}");
            Console.WriteLine($"  u32 slot {i}: {slot[i].Count,5} distinct   top: {string.Join("  ",top)}");
        }
        Console.WriteLine("\nfirst byte-offset into payload where a plausible string starts:");
        foreach (var kv in strAt.OrderByDescending(x=>x.Value).Take(8)) Console.WriteLine($"   +{kv.Key,3} bytes  x{kv.Value}");
    }
}
