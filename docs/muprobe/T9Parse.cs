// Tag 9 = skinned mesh.
//   [9] u32 u32  6 x float (bounds)  u32  byte  u32 boneCount  boneCount x string
//       then a mesh body in the tag-7 layout, then optional trailing data (searched).
static class T9Parse
{
    static readonly Dictionary<uint,int> Comps = new(){ {14,3},{15,2},{16,2},{17,3},{18,4},{20,4} };

    // parses from the '13' constant through the index arrays; returns end or -1
    public static long MeshBody(byte[] b, int p, int limit, out uint vc)
    {
        vc = 0;
        if (p + 16 > limit) return -1;
        if (BitConverter.ToUInt32(b, p) != 13) return -1;
        vc = BitConverter.ToUInt32(b, p + 4);
        uint sub = BitConverter.ToUInt32(b, p + 8);
        if (vc < 1 || vc > 400000 || sub < 1 || sub > 16) return -1;
        long q = p + 12;
        while (true)
        {
            if (q + 4 > limit) return -1;
            uint t = BitConverter.ToUInt32(b, (int)q);
            if (t == 19) { q += 4; break; }
            if (!Comps.TryGetValue(t, out int c)) return -1;
            q += 4 + (long)vc * c * 4;
        }
        for (uint i = 0; i < sub; i++)
        {
            if (q + 4 > limit) return -1;
            uint cnt = BitConverter.ToUInt32(b, (int)q); q += 4;
            if (cnt == 0 || cnt % 3 != 0 || q + (long)cnt * 4 > limit) return -1;
            for (uint k = 0; k < cnt; k++) { if (BitConverter.ToUInt32(b, (int)(q + k * 4)) >= vc) return -1; }
            q += (long)cnt * 4;
        }
        return q;
    }

    public static long Parse(byte[] b, int start, int limit, int weightFloatsPerVertex)
    {
        int p = start + 4;
        if (p + 8 + 24 + 4 + 1 + 4 > limit) return -1;
        p += 8;          // two uint32
        p += 24;         // six floats (bounds)
        p += 4;          // uint32
        p += 1;          // byte
        uint bones = BitConverter.ToUInt32(b, p); p += 4;
        if (bones == 0 || bones > 512) return -1;
        for (uint i = 0; i < bones; i++)
            if (T2Parse.StrictStr(b, ref p, limit) == null) return -1;
        long q = MeshBody(b, p, limit, out uint vc);
        if (q < 0) return -1;
        if (weightFloatsPerVertex > 0)
        {
            q += (long)vc * weightFloatsPerVertex * 4;
            if (q > limit) return -1;
        }
        return q;
    }

    public static void Run(string[] files)
    {
        foreach (int w in new[]{0,1,2,4,8})
        {
            int total=0, ok=0, sfail=0, wrong=0;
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
                            total++;
                            long got=Parse(b,p,e,w);
                            if(got<0) sfail++;
                            else {
                                bool good=(e-got)%4==0;
                                for(long o=got;good&&o+4<=e;o+=4){uint t=BitConverter.ToUInt32(b,(int)o); if(t!=0&&t!=1&&t!=22&&t!=8) good=false;}
                                if(good) ok++; else wrong++;
                            }
                            break;
                        }
                        if(end<0||end>e) break;
                        p=(int)end;
                    }
                }
            }
            Console.WriteLine($"weightFloatsPerVertex={w}:  marker-clean={ok,-4} structFail={sfail,-4} landedWrong={wrong,-4} of {total}");
        }
    }
}
