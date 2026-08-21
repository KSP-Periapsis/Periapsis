// Diagnostic: print the *chunk tag sequence* of every object, in walk order, with the
// point at which each child object was introduced marked inline.
//
// Every existing mode reports either sizes or the resulting tree; none shows what an
// object's own chunk loop actually saw. That is the sequence a per-object terminator (if
// one exists) has to be hiding in: doc 02 SS10 item 2 says the greedy rule over-nests, so
// something in the byte stream must tell a reader to stop reading children and return to
// the caller. If such a token exists it will appear immediately before the tag-0 word of
// an object that ought to be a sibling.
//
// Usage: chunkseq <file|pathSuffix>
static class ChunkSeq
{
    static readonly HashSet<uint> KnownTags = new(){0,1,2,7,8,9,10,12,22,23,24,25,26,27,28,29,30,31,32};

    static void Walk(byte[] b, int p, int limit, int depth, List<string> lines, out long end)
    {
        end = -1;
        if (!Header.TryLoose(b, p, limit, out int q)) return;
        int np = p;
        string name = T2Parse.StrictStr(b, ref np, limit) ?? "";
        var seq = new List<string>();
        int self = lines.Count;
        lines.Add("");                                     // placeholder, filled at the end
        uint lastVc = 0;
        while (true)
        {
            if (q + 4 > limit) { end = q; break; }
            uint tag = BitConverter.ToUInt32(b, q);
            if (tag == 0)
            {
                seq.Add($"0@{q}->child");
                Walk(b, q + 4, limit, depth + 1, lines, out long c);
                if (c < 0) { end = q; break; }
                q = (int)c; continue;
            }
            if (KnownTags.Contains(tag))
            {
                long e2 = Xform.ChunkEnd(b, q, limit, ref lastVc);
                if (e2 < 0 || e2 > limit) { end = q; break; }
                seq.Add($"{tag}@{q}+{e2 - q}");
                q = (int)e2; continue;
            }
            if (Header.Try(b, q, limit, out _))
            {
                seq.Add($"NAKED@{q}");
                Walk(b, q, limit, depth + 1, lines, out long c);
                if (c < 0) { end = q; break; }
                q = (int)c; continue;
            }
            end = q; break;
        }
        lines[self] = $"{new string(' ', depth * 2)}[{depth}] {name} @{p}  :  {string.Join("  ", seq)}";
    }

    public static void Run(string[] files, string selector)
    {
        var chosen = files.Where(x => Path.GetFileName(x).Equals(selector, StringComparison.OrdinalIgnoreCase)
                                   || x.Replace('/', '\\').EndsWith(selector.Replace('/', '\\'), StringComparison.OrdinalIgnoreCase));
        foreach (var f in chosen)
        {
            var b = File.ReadAllBytes(f);
            int treeEnd = Anchor.ObjectTreeEnd(b);
            int rootAt = 8;
            if (T2Parse.StrictStr(b, ref rootAt, treeEnd) == null) continue;
            Console.WriteLine($"=== {Path.GetFileName(f)}  ver={BitConverter.ToUInt32(b, 4)}  tree=[{rootAt},{treeEnd})");
            var lines = new List<string>();
            Walk(b, rootAt, treeEnd, 0, lines, out long got);
            foreach (var l in lines) Console.WriteLine(l);
            Console.WriteLine($"   got={got} treeEnd={treeEnd} exact={(got == treeEnd ? "yes" : "NO")}");
        }
    }
}
