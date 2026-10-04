// Dump the (name, depth, visit order) list the nakedhead-style walker assigns for one
// file, to inspect why an animation target path failed to find a matching depth-chain.
static class NameDump
{
    static readonly HashSet<uint> KnownTags = new(){0,1,2,7,8,9,10,12,22,23,24,25,26,27,28,29,30,31,32};

    static long Walk2(byte[] b, int p, int limit, int depth, List<(string,int,int)> outList)
    {
        if (!Header.TryLoose(b, p, limit, out int q)) return -1;
        int np = p;
        string name = T2Parse.StrictStr(b, ref np, limit) ?? "";
        outList.Add((name, depth, p));
        while (true)
        {
            if (q + 4 > limit) return q;
            uint tag = BitConverter.ToUInt32(b, q);
            if (tag == 0)
            {
                long child = Walk2(b, q + 4, limit, depth + 1, outList);
                if (child < 0) return q;
                q = (int)child; continue;
            }
            if (KnownTags.Contains(tag))
            {
                long end = Walk.ChunkEnd(b, q, limit, out _);
                if (end < 0 || end > limit) return q;
                q = (int)end; continue;
            }
            if (Header.Try(b, q, limit, out _))
            {
                long child = Walk2(b, q, limit, depth + 1, outList);
                if (child < 0) return q;
                q = (int)child; continue;
            }
            return q;
        }
    }

    public static void Run(string[] files, string target, string[] namesOfInterest)
    {
        var f = (target.Contains('\\') || target.Contains('/'))
            ? files.First(x => x.EndsWith(target.Replace('/', '\\'), StringComparison.OrdinalIgnoreCase))
            : files.First(x => Path.GetFileName(x).Equals(target, StringComparison.OrdinalIgnoreCase));
        var b = File.ReadAllBytes(f);
        int treeEnd = Anchor.ObjectTreeEnd(b);
        int rootAt = 8;
        T2Parse.StrictStr(b, ref rootAt, treeEnd);
        var objs = new List<(string name, int depth, int pos)>();
        long got = Walk2(b, rootAt, treeEnd, 0, objs);
        Console.WriteLine($"file={Path.GetFileName(f)} got={got} treeEnd={treeEnd} totalObjects={objs.Count}\n");
        foreach (var (name, depth, pos) in objs)
        {
            if (namesOfInterest.Length == 0 || namesOfInterest.Any(n => name.Contains(n, StringComparison.OrdinalIgnoreCase)))
                Console.WriteLine($"   depth={depth,-3} pos={pos,-8} name=\"{name}\"");
        }
    }
}
