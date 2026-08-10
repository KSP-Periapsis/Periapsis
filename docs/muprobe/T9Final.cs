// Tag 9 = skinned mesh, complete.
//   [9] u32 u32  6 x float (bounds)  u32  byte  u32 boneCount  boneCount x string
//       [13][vertexCount][submeshCount] sub-arrays (14,15,16,17,18)
//       [20] vertexCount x 32 bytes    bone weights: 4 float weights + 4 int indices
//            8 bytes                   unidentified
//            boneCount x 64 bytes      bind-pose 4x4 matrices
//       [19] per submesh: [indexCount][indices]
static class T9Final
{
    static readonly Dictionary<uint,int> Comps = new(){ {14,3},{15,2},{16,2},{17,3},{18,4} };

    public static long Parse(byte[] b, int start, int limit)
    {
        int p = start + 4;
        if (p + 41 > limit) return -1;
        p += 8 + 24 + 4 + 1;
        uint bones = BitConverter.ToUInt32(b, p); p += 4;
        if (bones == 0 || bones > 1024) return -1;
        for (uint i = 0; i < bones; i++)
            if (T2Parse.StrictStr(b, ref p, limit) == null) return -1;

        if (p + 16 > limit || BitConverter.ToUInt32(b, p) != 13) return -1;
        uint vc = BitConverter.ToUInt32(b, p + 4);
        uint sub = BitConverter.ToUInt32(b, p + 8);
        if (vc < 1 || vc > 400000 || sub < 1 || sub > 16) return -1;
        long q = p + 12;
        while (true)
        {
            if (q + 4 > limit) return -1;
            uint t = BitConverter.ToUInt32(b, (int)q);
            if (t == 20)
            {
                q += 4 + (long)vc * 32 + 8 + (long)bones * 64;
                if (q + 4 > limit || BitConverter.ToUInt32(b, (int)q) != 19) return -1;
                q += 4; break;
            }
            if (t == 19) { q += 4; break; }
            if (!Comps.TryGetValue(t, out int c)) return -1;
            q += 4 + (long)vc * c * 4;
        }
        for (uint i = 0; i < sub; i++)
        {
            if (q + 4 > limit) return -1;
            uint cnt = BitConverter.ToUInt32(b, (int)q); q += 4;
            if (cnt == 0 || cnt % 3 != 0 || q + (long)cnt * 4 > limit) return -1;
            for (uint k = 0; k < cnt; k++) if (BitConverter.ToUInt32(b, (int)(q + k * 4)) >= vc) return -1;
            q += (long)cnt * 4;
        }
        return q;
    }

    public static void Run(string[] files)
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
                        long got=Parse(b,p,e);
                        if(got<0) sfail++;
                        else { bool good=(e-got)%4==0;
                               for(long o=got;good&&o+4<=e;o+=4){uint t=BitConverter.ToUInt32(b,(int)o); if(t!=0&&t!=1&&t!=22&&t!=8) good=false;}
                               if(good) ok++; else wrong++; }
                        break;
                    }
                    if(end<0||end>e) break;
                    p=(int)end;
                }
            }
        }
        Console.WriteLine($"tag 9: total={total}  marker-clean={ok}  structFail={sfail}  landedWrong={wrong}");
    }
}
