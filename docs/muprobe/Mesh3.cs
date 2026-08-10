// Test: does a small-int sub-tag sit immediately after a positions array of vcount*3 floats?
static class Mesh3
{
    public static void Run(string[] files)
    {
        var atPos = new Dictionary<uint,int>();
        var chain = new Dictionary<string,int>();
        int n=0;
        foreach (var f in files)
        {
            var b = File.ReadAllBytes(f);
            int treeEnd = Anchor.ObjectTreeEnd(b);
            foreach (var (s,e) in MeshProbe.EnumSpans(b, treeEnd))
            {
                if (BitConverter.ToUInt32(b,s) != 7) continue;
                if (s+20 > e) continue;
                if (BitConverter.ToUInt32(b,s+4)!=13 || BitConverter.ToUInt32(b,s+16)!=14) continue;
                uint vc = BitConverter.ToUInt32(b,s+8);
                if (vc==0 || vc>300000) continue;
                long p = (long)s + 20 + (long)vc*12;
                if (p+4 > e) continue;
                uint t = BitConverter.ToUInt32(b,(int)p);
                atPos[t] = atPos.TryGetValue(t, out var c)?c+1:1;
                n++;
                // walk a chain of (tag, comps) guesses for known small tags
                var seq = new List<uint>();
                long q = p;
                for (int k=0;k<6 && q+4<=e;k++)
                {
                    uint tg = BitConverter.ToUInt32(b,(int)q);
                    if (tg>40) break;
                    seq.Add(tg);
                    int comps = tg switch { 15=>2, 16=>2, 17=>4, 18=>4, 19=>3, 20=>4, _=>-1 };
                    if (comps<0) break;
                    q += 4 + (long)vc*comps*4;
                }
                if (seq.Count>0) { var k2=string.Join(",",seq); chain[k2]=chain.TryGetValue(k2,out var c2)?c2+1:1; }
            }
        }
        Console.WriteLine($"mesh chunks tested: {n}\nu32 immediately after vcount*3 floats:");
        foreach (var kv in atPos.OrderByDescending(x=>x.Value).Take(14))
            Console.WriteLine($"   value {kv.Key,12}  x{kv.Value}");
        Console.WriteLine("\nsub-tag chains (assuming 15/16=2comp,17/18=4comp,19=3comp,20=4comp):");
        foreach (var kv in chain.OrderByDescending(x=>x.Value).Take(12))
            Console.WriteLine($"   [{kv.Key}]  x{kv.Value}");
    }
}
