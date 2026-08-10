// Full recursive object-tree parser. Tests candidate termination rules by requiring the root
// object to consume exactly [8, objectTreeEnd) with nothing left over.
static class Recurse
{
    // Rule A: an object's chunk list ends at the first value that is not a known chunk tag.
    // Rule B: as A, but tag 1 terminates the object (payload-less marker as end-of-object).
    // Rule C: as A, but tag 22 terminates.
    static readonly HashSet<uint> KnownTags = new(){0,1,2,7,8,9,10,12,22,23,24,25,26,27,28,29,30,31,32};

    static long Obj(byte[] b, int p, int limit, int rule, int depth, ref int maxDepth, ref int objects)
    {
        if (depth > 64) return -1;
        if (depth > maxDepth) maxDepth = depth;
        int q = p;
        if (T2Parse.StrictStr(b, ref q, limit) == null) return -1;   // name
        if (q + 40 > limit) return -1;
        q += 40;                                                     // transform
        objects++;
        if (rule == 3)
        {
            if (q + 4 > limit) return -1;
            uint n = BitConverter.ToUInt32(b, q); q += 4;
            if (n > 4096) return -1;
            for (uint i = 0; i < n; i++)
            {
                if (q + 4 > limit) return -1;
                uint t2 = BitConverter.ToUInt32(b, q);
                if (t2 == 0)
                {
                    long ch = Obj(b, q + 4, limit, rule, depth + 1, ref maxDepth, ref objects);
                    if (ch < 0) return -1;
                    q = (int)ch; continue;
                }
                long en = Walk.ChunkEnd(b, q, limit, out _);
                if (en < 0 || en > limit) return -1;
                q = (int)en;
            }
            return q;
        }
        Walk.LastVertexCount = 0;
        while (true)
        {
            if (q + 4 > limit) return q;
            uint tag = BitConverter.ToUInt32(b, q);
            if (!KnownTags.Contains(tag)) return q;
            if (rule == 1 && tag == 1) return q + 4;
            if (rule == 2 && tag == 22) return q + 4;
            if (tag == 0)
            {
                long child = Obj(b, q + 4, limit, rule, depth + 1, ref maxDepth, ref objects);
                if (child < 0) return -1;
                q = (int)child; continue;
            }
            long end = Walk.ChunkEnd(b, q, limit, out _);
            if (end < 0 || end > limit) return q;
            q = (int)end;
        }
    }

    public static void Run(string[] files)
    {
        foreach (int rule in new[]{0,3})
        {
            int exact=0, short_=0, fail=0, total=0;
            var gaps=new Dictionary<long,int>();
            int maxD=0, objs=0;
            foreach (var f in files)
            {
                var b=File.ReadAllBytes(f);
                int treeEnd=Anchor.ObjectTreeEnd(b);
                total++;
                int md=0, ob=0;
                int rootAt=8;
                if(T2Parse.StrictStr(b, ref rootAt, treeEnd)==null){fail++;continue;}   // file-level name
                long got=Obj(b, rootAt, treeEnd, rule, 0, ref md, ref ob);
                if(got<0){fail++;continue;}
                if(got==treeEnd) exact++;
                else { short_++; long g=treeEnd-got; gaps[g]=gaps.TryGetValue(g,out var v)?v+1:1; }
                if(md>maxD) maxD=md; objs+=ob;
            }
            Console.WriteLine($"rule {rule} ({(rule==0?"stop on unknown tag":rule==3?"chunk count after transform":"other")}):");
            Console.WriteLine($"   files={total}  rootConsumedTreeExactly={exact}  short={short_}  parseFail={fail}  maxDepth={maxD}  objects={objs}");
            if(gaps.Count>0) Console.WriteLine($"   leftover gaps: {string.Join("  ",gaps.OrderByDescending(x=>x.Value).Take(6).Select(x=>$"{x.Key}x{x.Value}"))}");
        }
    }
}
