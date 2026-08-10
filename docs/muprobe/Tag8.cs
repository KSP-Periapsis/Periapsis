// Corpus-wide check of the tag-8 (renderer) fix: byte[2] of the "six flag bytes" is a
// material-index count N, followed by N x uint32 indices, not a fixed single trailing u32.
static class Tag8
{
    public static void Run(string[] files)
    {
        var countDist = new Dictionary<byte,int>();
        int total = 0, sizeMismatchVsOldFixed14 = 0;
        var flag01Dist = new Dictionary<(byte,byte),int>();
        foreach (var f in files)
        {
            var b = File.ReadAllBytes(f);
            int treeEnd = Anchor.ObjectTreeEnd(b);
            foreach (var (s, e) in MeshProbe.EnumSpans(b, treeEnd))
            {
                int p = s;
                while (p < e)
                {
                    long end = Walk.ChunkEnd(b, p, e, out uint tag);
                    if (tag == 8)
                    {
                        total++;
                        byte n = b[p + 6];
                        countDist[n] = countDist.TryGetValue(n, out var c) ? c + 1 : 1;
                        flag01Dist[(b[p+4], b[p+5])] = flag01Dist.TryGetValue((b[p+4],b[p+5]), out var c2) ? c2 + 1 : 1;
                        if (n != 1) sizeMismatchVsOldFixed14++;
                    }
                    if (end < 0 || end > e) break;
                    p = (int)end;
                }
            }
        }
        Console.WriteLine($"tag-8 (renderer) chunks found: {total}\n");
        Console.WriteLine("distribution of byte[2] (material-index count N):");
        foreach (var kv in countDist.OrderBy(x => x.Key))
            Console.WriteLine($"   N={kv.Key,-3} x{kv.Value}");
        Console.WriteLine($"\nrenderers where N != 1 (would have mis-sized under the old fixed-14-byte assumption): {sizeMismatchVsOldFixed14}");
        Console.WriteLine("\ndistribution of byte[0],byte[1] (should be invariant 01,01):");
        foreach (var kv in flag01Dist.OrderByDescending(x => x.Value))
            Console.WriteLine($"   ({kv.Key.Item1},{kv.Key.Item2}) x{kv.Value}");
    }
}
