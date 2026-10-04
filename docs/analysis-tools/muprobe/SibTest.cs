// Object chunk-list termination probe (doc 02 §8.9 / plan item 10.3).
//
// Cross-validates candidate rules two ways per file, not just by byte consumption
// (already shown in §8.9 to be necessary-but-not-sufficient):
//   1. root parse consumes exactly [rootStart, objectTreeEnd)
//   2. the rule's own object count matches the INDEPENDENTLY-found true header count
//      (Spans.LooksLikeObjectHeader signature scan, which needs no termination rule at all)
static class SibTest
{
    static readonly HashSet<uint> KnownTags = new(){0,1,2,7,8,9,10,12,22,23,24,25,26,27,28,29,30,31,32};

    // Rule "front": all of an object's real children are written contiguously immediately
    // after its tag-24 chunk. Once a non-zero tag is seen, the object has left its
    // "children phase" for good; any *later* literal tag-0 belongs to an ancestor, not to
    // this object, and terminates it immediately (does not recurse).
    static long ObjFront(byte[] b, int p, int limit, ref int objects)
    {
        int q = p;
        if (T2Parse.StrictStr(b, ref q, limit) == null) return -1;   // name
        if (q + 40 > limit) return -1;
        q += 40;                                                     // transform
        objects++;
        bool childrenPhase = true;
        Walk.LastVertexCount = 0;
        while (true)
        {
            if (q + 4 > limit) return q;
            uint tag = BitConverter.ToUInt32(b, q);
            if (childrenPhase)
            {
                if (tag == 0)
                {
                    long child = ObjFront(b, q + 4, limit, ref objects);
                    if (child < 0) return -1;
                    q = (int)child; continue;
                }
                childrenPhase = false;   // fall through, re-examine same tag as a non-child chunk
            }
            if (tag == 0) return q;                 // past children phase: not mine, stop
            if (!KnownTags.Contains(tag)) return q;
            long end = Walk.ChunkEnd(b, q, limit, out _);
            if (end < 0 || end > limit) return q;
            q = (int)end;
        }
    }

    // Rule "count24": an explicit uint32 child count sits immediately after the tag-24
    // chunk (tag string + layer), followed by exactly that many (tag0 + child) pairs,
    // then the object's remaining own chunks via the plain stop-on-unknown-tag rule.
    static long ObjCount24(byte[] b, int p, int limit, ref int objects)
    {
        int q = p;
        if (T2Parse.StrictStr(b, ref q, limit) == null) return -1;
        if (q + 40 > limit) return -1;
        q += 40;
        objects++;
        // must begin with tag 24 per §5.1 ("exactly once per object, immediately after transform")
        if (q + 4 > limit || BitConverter.ToUInt32(b, q) != 24) return -1;
        long t24end = Walk.ChunkEnd(b, q, limit, out _);
        if (t24end < 0 || t24end > limit) return -1;
        q = (int)t24end;
        if (q + 4 > limit) return -1;
        uint n = BitConverter.ToUInt32(b, q);
        if (n > 4096) return -1;
        q += 4;
        for (uint i = 0; i < n; i++)
        {
            if (q + 4 > limit || BitConverter.ToUInt32(b, q) != 0) return -1;
            long child = ObjCount24(b, q + 4, limit, ref objects);
            if (child < 0) return -1;
            q = (int)child;
        }
        Walk.LastVertexCount = 0;
        while (true)
        {
            if (q + 4 > limit) return q;
            uint tag = BitConverter.ToUInt32(b, q);
            if (!KnownTags.Contains(tag) || tag == 0) return q;
            long end = Walk.ChunkEnd(b, q, limit, out _);
            if (end < 0 || end > limit) return q;
            q = (int)end;
        }
    }

    public static void Run(string[] files)
    {
        foreach (var (name, fn) in new (string, Func<byte[], int, int, int>)[]
        {
            ("front (children contiguous right after tag24, no count)", (b,root,limit) => { int o=0; long r=ObjFront(b,root,limit,ref o); return r==limit?o:(r<0?-1:-2-(int)(limit-r)); }),
            ("count24 (uint32 child count right after tag24)",           (b,root,limit) => { int o=0; long r=ObjCount24(b,root,limit,ref o); return r==limit?o:(r<0?-1:-2-(int)(limit-r)); }),
        })
        {
            int files_=0, byteExact=0, objExact=0, both=0, parseFail=0;
            var gapHist = new Dictionary<long,int>();
            foreach (var f in files)
            {
                var b = File.ReadAllBytes(f);
                int treeEnd = Anchor.ObjectTreeEnd(b);
                int rootAt = 8;
                if (T2Parse.StrictStr(b, ref rootAt, treeEnd) == null) { parseFail++; continue; }

                // independent ground truth: real object headers via signature scan
                int trueCount = 0;
                int guard = -1;
                for (int o = rootAt; o < treeEnd; o++)
                    if (Spans.LooksLikeObjectHeader(b, o, out int aft, out _))
                    {
                        if (o < guard) continue;
                        trueCount++; guard = aft;
                    }

                files_++;
                int objs = 0;
                long got;
                if (name.StartsWith("front")) got = ObjFront(b, rootAt, treeEnd, ref objs);
                else got = ObjCount24(b, rootAt, treeEnd, ref objs);

                if (got < 0) { parseFail++; continue; }
                bool be = got == treeEnd;
                bool oe = objs == trueCount;
                if (be) byteExact++;
                if (oe) objExact++;
                if (be && oe) both++;
                if (!be) { long g = treeEnd - got; gapHist[g] = gapHist.TryGetValue(g, out var c) ? c + 1 : 1; }
            }
            Console.WriteLine($"rule: {name}");
            Console.WriteLine($"   files={files_}  parseFail={parseFail}  byteExact={byteExact}  objCountExact={objExact}  BOTH={both}");
            if (gapHist.Count > 0)
                Console.WriteLine($"   leftover-byte gaps: {string.Join("  ", gapHist.OrderByDescending(x => x.Value).Take(6).Select(x => $"{x.Key}x{x.Value}"))}");
            Console.WriteLine();
        }
    }
}
