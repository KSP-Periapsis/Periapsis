// Full chunk walker. Fixed sizes derived from payload analysis, where the trailing runs of
// 01 00 00 00 are recognised as separate tag-1 chunks rather than payload.
static class Walk
{
    static readonly Dictionary<uint,int> Fixed = new()
    {
        {1,  4},    // payload-less marker
        {6,  28},   // box collider: size xyz, centre xyz (plan 103, docs/02 §8.9)
        {22, 4},    // payload-less marker
        {23, 40},
        {26, 21},
        {27, 29},
        {28, 29},
        {29, 84},
        {30, 49},
        {31, 298},
    };

    // tag 32 is a per-vertex int32 array, so it needs the vertex count of the mesh in the same object
    public static uint LastVertexCount;

    public static long ChunkEnd(byte[] b, int p, int e, out uint tag)
    {
        tag = BitConverter.ToUInt32(b, p);
        switch (tag)
        {
            case 0: return p + 4;
            case 32: return LastVertexCount > 0 ? p + 4 + (long)LastVertexCount * 4 : -1;
            case 24: { var r=new R(b,p+4); if(r.Str()==null) return -1; if(!r.Can(4)) return -1; r.U32(); return r.P; }
            // renderer: six flag bytes, the third of which is a material-index count N,
            // then N x uint32 material indices (previously assumed always N=1 / 14 bytes total)
            case 8:
            {
                // byte[2] (p+6) is a material-index count N followed by N x uint32
                // indices (verified: 2435/2436 corpus occurrences have N=1; exactly one
                // has N=2, matching a real multi-material renderer --
                // strutConnector/model.mu). When N==0, there is instead a constant 6-byte
                // suffix "00 00 01 00 00 00" (purpose unknown) rather than zero trailing
                // bytes -- measured, not guessed: verified byte-exact against the
                // independently located next object header in 5 separate files
                // (advancedSasModuleLarge, ladderRadial, launchClamp1, largeAdapter_v1,
                // decouplerRadialHDM). byte[1] does NOT predict which case applies --
                // PotatoComet/Cube.mu has byte[1]==0 *and* a legitimate N==1.
                if (p + 10 > e) return -1;
                uint n = b[p + 6];
                if (n == 0) return p + 16 <= e ? p + 16 : -1;
                if (n > 64) return -1;
                long end8 = p + 10 + (long)n * 4;
                return end8 <= e ? end8 : -1;
            }
            case 7:  LastVertexCount = BitConverter.ToUInt32(b, p + 8); return Next.MeshEnd(b,p,e);
            case 25: LastVertexCount = BitConverter.ToUInt32(b, p + 10); return T25E(b,p,e);
            case 2:  return T2Parse.Parse(b,p,e,0,0);
            case 9:  return T9Final.Parse(b,p,e);
            default:
                if (Fixed.TryGetValue(tag, out int sz)) return p + sz;
                return -1;
        }
    }

    static readonly Dictionary<uint,int> Comps = new(){ {14,3},{15,2},{16,2},{17,3},{18,4} };
    static long T25E(byte[] b,int s,int e)
    {
        if(s+22>e) return -1;
        if(BitConverter.ToUInt32(b,s+6)!=13||BitConverter.ToUInt32(b,s+18)!=14) return -1;
        uint vc=BitConverter.ToUInt32(b,s+10),sub=BitConverter.ToUInt32(b,s+14);
        if(vc<1||vc>400000||sub<1||sub>16) return -1;
        long p=s+18;
        while(true){ if(p+4>e) return -1; uint t=BitConverter.ToUInt32(b,(int)p);
            if(t==19){p+=4;break;} if(!Comps.TryGetValue(t,out int c)) return -1; p+=4+(long)vc*c*4; }
        var r=new R(b,(int)p);
        for(uint i=0;i<sub;i++){ if(!r.Can(4)) return -1; uint cnt=r.U32();
            if(cnt==0||cnt%3!=0||!r.Can((int)cnt*4)) return -1;
            for(uint k=0;k<cnt;k++) if(r.U32()>=vc) return -1; }
        return r.P;
    }

    public static void Run(string[] files)
    {
        int spans=0, exact=0, over=0, stuck=0;
        var stuckTag=new Dictionary<uint,int>();
        var culprit=new Dictionary<string,int>();     // "prevTag -> stuckTag"
        var ctx=new Dictionary<string,List<string>>();
        var overshoot=new Dictionary<long,int>();
        var remain=new Dictionary<long,int>();
        foreach (var f in files)
        {
            var b=File.ReadAllBytes(f); int treeEnd=Anchor.ObjectTreeEnd(b);
            foreach (var (s,e) in MeshProbe.EnumSpans(b,treeEnd))
            {
                spans++;
                int p=s; bool bad=false; uint prev=uint.MaxValue; int prevPos=-1; LastVertexCount=0;
                while(p<e)
                {
                    long end=ChunkEnd(b,p,e,out uint tag);
                    if(end<0){
                        stuck++; stuckTag[tag]=stuckTag.TryGetValue(tag,out var q)?q+1:1;
                        string k=$"{(prev==uint.MaxValue?"start":prev.ToString())} -> {tag}";
                        culprit[k]=culprit.TryGetValue(k,out var q4)?q4+1:1;
                        if(prevPos>=0){
                            if(!ctx.TryGetValue(k,out var l)) ctx[k]=l=new();
                            if(l.Count<2){
                                var sb=new System.Text.StringBuilder();
                                for(int o=prevPos;o<Math.Min(prevPos+40,e);o++) sb.Append(b[o].ToString("X2")+" ");
                                l.Add($"from prev chunk start: {sb.ToString().Trim()}");
                            }
                        }
                        bad=true; break; }
                    if(end>e){ over++; long d=end-e; overshoot[d]=overshoot.TryGetValue(d,out var q2)?q2+1:1;
                        string k=$"{(prev==uint.MaxValue?"start":prev.ToString())} -> {tag} OVER";
                        culprit[k]=culprit.TryGetValue(k,out var q5)?q5+1:1;
                        bad=true; break; }
                    prev=tag; prevPos=p; p=(int)end;
                }
                if(!bad){ if(p==e) exact++; else { long r=e-p; remain[r]=remain.TryGetValue(r,out var q3)?q3+1:1; } }
            }
        }
        Console.WriteLine($"spans: {spans}");
        Console.WriteLine($"  consumed exactly : {exact}  ({exact*100.0/spans:0.0}%)");
        Console.WriteLine($"  stuck on tag     : {stuck}");
        Console.WriteLine($"  overshot span end: {over}");
        Console.WriteLine("\npreceding chunk -> failure (identifies the wrong size):");
        foreach(var kv in culprit.OrderByDescending(x=>x.Value).Take(12)) Console.WriteLine($"   {kv.Key,-22} x{kv.Value}");
        Console.WriteLine("\ncontext for the top failures (bytes from the start of the preceding chunk):");
        foreach(var kv in culprit.OrderByDescending(x=>x.Value).Take(3))
            if(ctx.TryGetValue(kv.Key,out var l)) { Console.WriteLine($"  {kv.Key}:"); foreach(var s2 in l) Console.WriteLine($"     {s2}"); }
        if(remain.Count>0){Console.WriteLine("\nleft unconsumed (walked cleanly but short):");foreach(var kv in remain.OrderByDescending(x=>x.Value).Take(6))Console.WriteLine($"   {kv.Key,6} x{kv.Value}");}
    }
}
