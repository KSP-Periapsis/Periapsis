// Tag-2 (animation) parser. Uses a strict string reader that accepts EMPTY strings —
// a curve whose target path is empty animates the object itself.
static class T2Parse
{
    // strict: length prefix may be 0; payload must be printable ASCII
    public static string? StrictStr(byte[] b, ref int p, int limit)
    {
        if (p >= limit) return null;
        int len = 0, shift = 0;
        while (true)
        {
            if (p >= limit) return null;
            byte c = b[p++];
            len |= (c & 0x7F) << shift;
            if ((c & 0x80) == 0) break;
            shift += 7; if (shift > 21) return null;
        }
        if (len < 0 || len > 512 || p + len > limit) return null;
        for (int i = p; i < p + len; i++) if (b[i] < 0x20 || b[i] > 0x7E) return null;
        var s = System.Text.Encoding.ASCII.GetString(b, p, len);
        p += len;
        return s;
    }

    public static long Parse(byte[] b, int start, int limit, int trailPerClip, int trailPerChunk)
    {
        int p = start + 4;
        if (p + 4 > limit) return -1;
        uint clips = BitConverter.ToUInt32(b, p); p += 4;
        if (clips == 0 || clips > 64) return -1;
        for (uint c = 0; c < clips; c++)
        {
            if (StrictStr(b, ref p, limit) == null) return -1;
            if (p + 32 > limit) return -1;
            p += 28;                                        // 7 x u32 clip metadata
            uint curves = BitConverter.ToUInt32(b, p); p += 4;
            if (curves > 8192) return -1;
            for (uint k = 0; k < curves; k++)
            {
                if (StrictStr(b, ref p, limit) == null) return -1;   // target path (may be empty)
                if (StrictStr(b, ref p, limit) == null) return -1;   // property name
                if (p + 16 > limit) return -1;
                p += 12;                                    // three u32, observed (0|1|2, 8, 8)
                uint keys = BitConverter.ToUInt32(b, p); p += 4;
                if (keys == 0 || keys > 200000) return -1;
                long need = (long)keys * 20;                 // time, value, inSlope, outSlope, tangentMode
                if (p + need > limit) return -1;
                p += (int)need;
            }
            p += trailPerClip;
        }
        // trailer: default clip name (may be empty), a uint32, and one byte
        if (StrictStr(b, ref p, limit) == null) return -1;
        if (p + 5 > limit) return -1;
        p += 5;
        p += trailPerChunk;
        return p <= limit ? p : -1;
    }

    public static void Run(string[] files)
    {
        foreach (int tpc in new[]{0,1,2})
        foreach (int tch in new[]{0,1,2})
        {
            int total=0, exact=0, fail=0;
            foreach (var f in files)
            {
                var b=File.ReadAllBytes(f); int treeEnd=Anchor.ObjectTreeEnd(b);
                foreach (var (s,e) in MeshProbe.EnumSpans(b,treeEnd))
                {
                    int p=s;
                    while(p<e)
                    {
                        long end=Walk.ChunkEnd(b,p,e,out uint tag);
                        if(tag==2)
                        {
                            total++;
                            long got=Parse(b,p,e,tpc,tch);
                            if(got<0){fail++;break;}
                            bool ok=(e-got)%4==0;
                            for(long o=got;ok&&o+4<=e;o+=4){uint t=BitConverter.ToUInt32(b,(int)o); if(t!=0&&t!=1&&t!=22) ok=false;}
                            if(ok) exact++; else fail++;
                            break;
                        }
                        if(end<0||end>e) break;
                        p=(int)end;
                    }
                }
            }
            Console.WriteLine($"trailPerClip={tpc} trailPerChunk={tch}:  exact={exact,-5} fail={fail,-5} of {total}");
        }
    }
}
