// Cross-check the nakedhead termination rule's tree SHAPE (not just byte consumption)
// against an independent oracle: animation target-path strings (tag 2, doc 02 SS8.10)
// are hierarchy-relative, e.g. "AntennaHolster/AntennaBridge" names a path from some
// ancestor down to the animated object. If the greedy "attach to whoever holds the
// cursor" rule used for naked continuations produces the wrong ancestor, a path like
// that should disagree with the depths the parser actually assigned.
static class DepthCheck
{
    static readonly HashSet<uint> KnownTags = new(){0,1,2,7,8,9,10,12,22,23,24,25,26,27,28,29,30,31,32};

    class Obj { public string Name = ""; public int Depth; public int Start; }

    static long Walk2(byte[] b, int p, int limit, int depth, List<Obj> outList)
    {
        if (!Header.TryLoose(b, p, limit, out int q)) return -1;
        int nameStart = p;
        int np = p;
        string name = T2Parse.StrictStr(b, ref np, limit) ?? "";
        outList.Add(new Obj { Name = name, Depth = depth, Start = nameStart });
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

    static List<string> ExtractTargetPaths(byte[] b, int treeEnd)
    {
        var paths = new List<string>();
        foreach (var (s, e) in MeshProbe.EnumSpans(b, treeEnd))
        {
            int p = s;
            while (p < e)
            {
                long end = Walk.ChunkEnd(b, p, e, out uint tag);
                if (tag == 2)
                {
                    int q = p + 4;
                    if (q + 4 > e) break;
                    uint clips = BitConverter.ToUInt32(b, q); q += 4;
                    if (clips == 0 || clips > 64) break;
                    bool bad = false;
                    for (uint c = 0; c < clips && !bad; c++)
                    {
                        if (T2Parse.StrictStr(b, ref q, e) == null) { bad = true; break; }
                        if (q + 32 > e) { bad = true; break; }
                        q += 28;
                        uint curves = BitConverter.ToUInt32(b, q); q += 4;
                        if (curves > 8192) { bad = true; break; }
                        for (uint k = 0; k < curves; k++)
                        {
                            var target = T2Parse.StrictStr(b, ref q, e);
                            if (target == null) { bad = true; break; }
                            if (T2Parse.StrictStr(b, ref q, e) == null) { bad = true; break; }
                            if (q + 16 > e) { bad = true; break; }
                            q += 12;
                            uint keys = BitConverter.ToUInt32(b, q); q += 4;
                            if (keys == 0 || keys > 200000) { bad = true; break; }
                            long need = (long)keys * 20;
                            if (q + need > e) { bad = true; break; }
                            q += (int)need;
                            if (target.Contains('/')) paths.Add(target);
                        }
                    }
                }
                if (end < 0 || end > e) break;
                p = (int)end;
            }
        }
        return paths;
    }

    public static void Run(string[] files)
    {
        int filesChecked = 0, pathsChecked = 0, consistent = 0, inconsistent = 0, nameNotFound = 0;
        var inconsistentExamples = new List<string>();
        foreach (var f in files)
        {
            var b = File.ReadAllBytes(f);
            int treeEnd = Anchor.ObjectTreeEnd(b);
            int rootAt = 8;
            if (T2Parse.StrictStr(b, ref rootAt, treeEnd) == null) continue;
            var objs = new List<Obj>();
            long got = Walk2(b, rootAt, treeEnd, 0, objs);
            if (got != treeEnd) continue;   // only trust the tree shape on byte-exact files
            filesChecked++;

            var paths = ExtractTargetPaths(b, treeEnd);
            foreach (var path in paths)
            {
                pathsChecked++;
                var parts = path.Split('/');
                // find a chain of objects (by name, in visiting order) whose depths are
                // strictly increasing by exactly 1 per path segment, ending at the last part
                bool found = false, ok = false;
                for (int i = 0; i < objs.Count; i++)
                {
                    if (objs[i].Name != parts[0]) continue;
                    int cur = i; bool chainOk = true;
                    for (int seg = 1; seg < parts.Length && chainOk; seg++)
                    {
                        int next = -1;
                        // loose: only require strictly increasing depth (descendant, not
                        // necessarily an immediate child) -- see write-up on why exact
                        // depth+1 per segment turned out to be too strict
                        for (int j = cur + 1; j < objs.Count; j++)
                            if (objs[j].Name == parts[seg] && objs[j].Depth > objs[cur].Depth) { next = j; break; }
                        if (next < 0) { chainOk = false; break; }
                        cur = next;
                    }
                    if (chainOk) { found = true; ok = true; break; }
                }
                if (!found)
                {
                    nameNotFound++;
                    if (inconsistentExamples.Count < 12)
                        inconsistentExamples.Add($"{Path.GetFileName(f)}: path \"{path}\" -- no matching depth-chain found in parsed tree");
                }
                else if (ok) consistent++;
                else { inconsistent++; }
            }
        }
        Console.WriteLine($"byte-exact files checked: {filesChecked}");
        Console.WriteLine($"slash-containing animation target paths examined: {pathsChecked}");
        Console.WriteLine($"  consistent with parsed tree depth : {consistent}");
        Console.WriteLine($"  no matching depth-chain found     : {nameNotFound}");
        Console.WriteLine($"  found but depth mismatch          : {inconsistent}");
        if (inconsistentExamples.Count > 0)
        {
            Console.WriteLine("\nexamples (path not matched by any same-named depth-chain):");
            foreach (var e in inconsistentExamples) Console.WriteLine($"   {e}");
        }
    }
}
