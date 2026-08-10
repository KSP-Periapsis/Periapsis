// Definitive mesh model test.
//   [7][13][vertexCount][submeshCount]
//   sub-arrays, each [tag][vertexCount * comps floats], comps: 14->3, 15->2, 16->2, 17->3, 18->4
//   [19] then submeshCount * ( [indexCount][indices:u32] )
static class Final
{
    static readonly Dictionary<uint,int> Comps = new(){ {14,3},{15,2},{16,2},{17,3},{18,4} };

    public static void Run(string[] files)
    {
        int total=0, ok=0, fail=0;
        var chains = new Dictionary<string,int>();
        var leftovers = new Dictionary<int,int>();
        var failReason = new Dictionary<string,int>();
        foreach (var f in files)
        {
            var b = File.ReadAllBytes(f);
            int treeEnd = Anchor.ObjectTreeEnd(b);
            foreach (var (s,e) in MeshProbe.EnumSpans(b, treeEnd))
            {
                if (BitConverter.ToUInt32(b,s)!=7 || s+20>e) continue;
                total++;
                if (BitConverter.ToUInt32(b,s+4)!=13) { Bump(failReason,"const13"); fail++; continue; }
                uint vc = BitConverter.ToUInt32(b,s+8);
                uint sub = BitConverter.ToUInt32(b,s+12);
                if (vc<1||vc>400000||sub<1||sub>16) { Bump(failReason,"header"); fail++; continue; }
                long p = s+16;
                var seq = new List<uint>();
                bool bad=false;
                while (true)
                {
                    if (p+4>e) { bad=true; Bump(failReason,"eof-in-arrays"); break; }
                    uint t = BitConverter.ToUInt32(b,(int)p);
                    if (t==19) { p+=4; break; }
                    if (!Comps.TryGetValue(t, out int c)) { bad=true; Bump(failReason,$"unknownSubTag:{t}"); break; }
                    seq.Add(t);
                    p += 4 + (long)vc*c*4;
                }
                if (bad) { fail++; continue; }
                var r = new R(b,(int)p);
                for (uint i=0;i<sub;i++)
                {
                    if (!r.Can(4)) { bad=true; Bump(failReason,"eof-idxcount"); break; }
                    uint cnt = r.U32();
                    if (cnt==0||cnt%3!=0||cnt>2000000||!r.Can((int)cnt*4)) { bad=true; Bump(failReason,"idxcount"); break; }
                    for (uint k=0;k<cnt;k++) if (r.U32()>=vc) { bad=true; Bump(failReason,"idxrange"); break; }
                    if (bad) break;
                }
                if (bad) { fail++; continue; }
                ok++;
                var key = string.Join(",", seq);
                chains[key] = chains.TryGetValue(key, out var q)?q+1:1;
                int left = e - r.P;
                leftovers[left] = leftovers.TryGetValue(left, out var l)?l+1:1;
            }
        }
        Console.WriteLine($"tag-7 chunks: {total}    parsed: {ok}    failed: {fail}    ({(total>0?ok*100.0/total:0):0.0}%)\n");
        Console.WriteLine("sub-array chains observed:");
        foreach (var kv in chains.OrderByDescending(x=>x.Value)) Console.WriteLine($"   [{kv.Key}]  x{kv.Value}");
        Console.WriteLine("\nbytes left in span after mesh chunk (further chunks):");
        foreach (var kv in leftovers.OrderByDescending(x=>x.Value).Take(10)) Console.WriteLine($"   {kv.Key,7} x{kv.Value}");
        if (failReason.Count>0) { Console.WriteLine("\nfailure reasons:"); foreach (var kv in failReason.OrderByDescending(x=>x.Value)) Console.WriteLine($"   {kv.Key,-22} x{kv.Value}"); }
    }
    static void Bump(Dictionary<string,int> d, string k) => d[k] = d.TryGetValue(k, out var v)?v+1:1;
}
