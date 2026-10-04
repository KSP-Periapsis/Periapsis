// Identify each mesh sub-array by the statistics of its values.
static class Mesh4
{
    public static void Run(string[] files)
    {
        // tag -> (comps, samples, stats)
        var stats = new Dictionary<uint,(int comps,long n,double min,double max,long unit3,long w1,long inUnit)>();
        foreach (var f in files)
        {
            var b = File.ReadAllBytes(f);
            int treeEnd = Anchor.ObjectTreeEnd(b);
            foreach (var (s,e) in MeshProbe.EnumSpans(b, treeEnd))
            {
                if (BitConverter.ToUInt32(b,s)!=7 || s+20>e) continue;
                if (BitConverter.ToUInt32(b,s+4)!=13 || BitConverter.ToUInt32(b,s+16)!=14) continue;
                uint vc = BitConverter.ToUInt32(b,s+8);
                if (vc==0||vc>300000) continue;
                long p = s+20; uint tag = 14; int comps = 3;
                while (true)
                {
                    long arrEnd = p + (long)vc*comps*4;
                    if (arrEnd > e) break;
                    Accum(stats, tag, comps, b, (int)p, vc);
                    p = arrEnd;
                    if (p+4 > e) break;
                    uint nt = BitConverter.ToUInt32(b,(int)p);
                    int nc = nt switch { 15=>2, 16=>2, 17=>4, _=>-1 };
                    if (nc<0) break;
                    tag = nt; comps = nc; p += 4;
                }
            }
        }
        Console.WriteLine("subTag comps    samples        min         max   unit-len(xyz)%   |w|==1%   in[-0.05,1.05]%");
        foreach (var kv in stats.OrderBy(k=>k.Key))
        {
            var v = kv.Value;
            Console.WriteLine($"{kv.Key,6} {v.comps,6} {v.n,10} {v.min,10:0.###} {v.max,11:0.###} {(v.unit3*100.0/Math.Max(1,v.n)),14:0.#} {(v.w1*100.0/Math.Max(1,v.n)),9:0.#} {(v.inUnit*100.0/Math.Max(1,v.n)),16:0.#}");
        }
    }

    static void Accum(Dictionary<uint,(int,long,double,double,long,long,long)> st, uint tag, int comps, byte[] b, int off, uint vc)
    {
        if (!st.TryGetValue(tag, out var cur)) cur = (comps, 0, double.MaxValue, double.MinValue, 0, 0, 0);
        uint take = Math.Min(vc, 64);
        for (uint i=0;i<take;i++)
        {
            int o = off + (int)i*comps*4;
            double sum=0; bool allInUnit=true;
            for (int c=0;c<comps;c++)
            {
                float x = BitConverter.ToSingle(b,o+c*4);
                if (float.IsNaN(x)||float.IsInfinity(x)) { allInUnit=false; continue; }
                if (x<cur.Item3) cur.Item3=x;
                if (x>cur.Item4) cur.Item4=x;
                if (c<3) sum += (double)x*x;
                if (x < -0.05 || x > 1.05) allInUnit=false;
            }
            cur.Item2++;
            if (comps>=3 && Math.Abs(Math.Sqrt(sum)-1.0)<0.02) cur.Item5++;
            if (comps==4) { float w = BitConverter.ToSingle(b,o+12); if (Math.Abs(Math.Abs(w)-1f)<0.02f) cur.Item6++; }
            if (allInUnit) cur.Item7++;
        }
        st[tag]=cur;
    }
}
