// Termination probe. For objects whose chunks we can measure exactly, look at what
// occupies the bytes between the last measurable chunk and the next object header.
static class Term
{
    public static void Run(string[] files)
    {
        var lastU32 = new Dictionary<uint,int>();     // u32 at spanEnd-4
        var prevU32 = new Dictionary<uint,int>();     // u32 at spanEnd-8
        var tag22Size = new Dictionary<int,int>();    // if [22][payload][0] then size = remaining-4
        int n=0;
        // also: for the very LAST object in a file (span ends at tree end), what precedes tree end?
        var atTreeEnd = new Dictionary<uint,int>();
        int lastObj=0;

        foreach (var f in files)
        {
            var b=File.ReadAllBytes(f); int treeEnd=Anchor.ObjectTreeEnd(b);
            var spans = MeshProbe.EnumSpans(b,treeEnd).ToList();
            for (int i=0;i<spans.Count;i++)
            {
                var (s,e)=spans[i];
                long me = Next.MeshEnd(b,s,e);
                if (me<0) continue;
                if (me+4>e) continue;
                if (BitConverter.ToUInt32(b,(int)me)!=22) continue;
                n++;
                bool isLast = (i==spans.Count-1);
                if (e-8>=me)
                {
                    uint a=BitConverter.ToUInt32(b,e-4), p=BitConverter.ToUInt32(b,e-8);
                    if (isLast) { atTreeEnd[a]=atTreeEnd.TryGetValue(a,out var q0)?q0+1:1; lastObj++; }
                    else
                    {
                        lastU32[a]=lastU32.TryGetValue(a,out var q)?q+1:1;
                        prevU32[p]=prevU32.TryGetValue(p,out var q2)?q2+1:1;
                        if (a==0) { int sz=(int)(e-4-me); tag22Size[sz]=tag22Size.TryGetValue(sz,out var q3)?q3+1:1; }
                    }
                }
            }
        }
        Console.WriteLine($"mesh+tag22 objects examined: {n}   (of which last-in-file: {lastObj})\n");
        Console.WriteLine("u32 immediately before the NEXT object header (spanEnd-4):");
        foreach (var kv in lastU32.OrderByDescending(x=>x.Value).Take(8)) Console.WriteLine($"   {kv.Key,12}  x{kv.Value}");
        Console.WriteLine("\nu32 at spanEnd-8:");
        foreach (var kv in prevU32.OrderByDescending(x=>x.Value).Take(8)) Console.WriteLine($"   {kv.Key,12}  x{kv.Value}");
        Console.WriteLine("\nimplied tag-22 chunk size if [22][payload][0] precedes each child:");
        foreach (var kv in tag22Size.OrderByDescending(x=>x.Value).Take(8)) Console.WriteLine($"   {kv.Key,7} bytes x{kv.Value}");
        Console.WriteLine("\nfor objects that are LAST in the file, u32 before tree end:");
        foreach (var kv in atTreeEnd.OrderByDescending(x=>x.Value).Take(8)) Console.WriteLine($"   {kv.Key,12}  x{kv.Value}");
    }
}
