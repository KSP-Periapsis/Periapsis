// Same rule as NakedHead (using the shared Header.cs check), instrumented to report
// exactly why one named file's root parse stops short: a chunk that failed to size, a
// nested object whose own header failed to parse, or a token that's neither a known tag
// nor a valid naked object header.
static class NakedDiag
{
    static readonly HashSet<uint> KnownTags = new(){0,1,2,7,8,9,10,12,22,23,24,25,26,27,28,29,30,31,32};

    static long Obj(byte[] b, int p, int limit, ref int objects)
    {
        if (!Header.TryLoose(b, p, limit, out int q))
        {
            Console.WriteLine($"@{p}: object header itself fails to parse -- STOP");
            DumpWide(b, p, limit);
            return -1;
        }
        objects++;
        while (true)
        {
            if (q + 4 > limit) return q;
            uint tag = BitConverter.ToUInt32(b, q);
            if (tag == 0)
            {
                Console.WriteLine($"@{q}: tag 0 -> descending at {q + 4}");
                long child = Obj(b, q + 4, limit, ref objects);
                if (child < 0) return q;
                q = (int)child; continue;
            }
            if (KnownTags.Contains(tag))
            {
                long end = Walk.ChunkEnd(b, q, limit, out _);
                if (end < 0)
                {
                    Console.WriteLine($"@{q}: chunk tag {tag} failed to size -- STOP");
                    Dump(b, q, limit);
                    return q;
                }
                if (end > limit)
                {
                    Console.WriteLine($"@{q}: chunk tag {tag} overshot limit (end={end} limit={limit}) -- STOP");
                    Dump(b, q, limit);
                    return q;
                }
                q = (int)end; continue;
            }
            if (Header.Try(b, q, limit, out _))
            {
                long child = Obj(b, q, limit, ref objects);
                if (child < 0) return q;
                q = (int)child; continue;
            }
            Console.WriteLine($"@{q}: unrecognized tag {tag} (0x{tag:X8}) and not a valid naked header -- STOP");
            Dump(b, q, limit);
            return q;
        }
    }

    static void Dump(byte[] b, int at, int limit)
    {
        var sb = new System.Text.StringBuilder();
        int from = Math.Max(0, at - 32), to = Math.Min(limit, at + 48);
        for (int o = from; o < to; o++) { if (o == at) sb.Append("|| "); sb.Append(b[o].ToString("X2") + " "); }
        Console.WriteLine("   " + sb);
    }

    static void DumpWide(byte[] b, int at, int limit)
    {
        var sb = new System.Text.StringBuilder();
        int from = Math.Max(0, at - 96), to = Math.Min(limit, at + 32);
        for (int o = from; o < to; o++) { if (o == at) sb.Append("|| "); sb.Append(b[o].ToString("X2") + " "); }
        Console.WriteLine("   " + sb);
    }

    public static void Run(string[] files, string target)
    {
        var f = (target.Contains('\\') || target.Contains('/'))
            ? files.First(x => x.EndsWith(target.Replace('/', '\\'), StringComparison.OrdinalIgnoreCase))
            : files.First(x => Path.GetFileName(x).Equals(target, StringComparison.OrdinalIgnoreCase));
        var b = File.ReadAllBytes(f);
        int treeEnd = Anchor.ObjectTreeEnd(b);
        int rootAt = 8;
        T2Parse.StrictStr(b, ref rootAt, treeEnd);
        int objs = 0;
        Console.WriteLine($"file={Path.GetFileName(f)}  treeEnd={treeEnd}  rootAt={rootAt}");
        long got = Obj(b, rootAt, treeEnd, ref objs);
        Console.WriteLine($"got={got}  treeEnd={treeEnd}  objs={objs}  {(got==treeEnd?"EXACT":"SHORT")}");
    }
}
