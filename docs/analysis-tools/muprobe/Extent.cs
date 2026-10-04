// Measure the extents of tags 2, 9 and 32 using the trailing-marker pattern, then test
// whether the resulting size is predictable from a field inside the payload.
static class Extent
{
    class Row { public uint Tag; public long Size; public uint[] U = new uint[6]; }

    public static void Run(string[] files)
    {
        var rows = new List<Row>();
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
                    if (tag == 2 || tag == 9 || tag == 32)
                    {
                        int q = e;
                        while (q - 4 >= p)
                        {
                            uint t = BitConverter.ToUInt32(b, q - 4);
                            if (t == 0 || t == 1 || t == 22) q -= 4; else break;
                        }
                        long size = q - p;
                        if (size >= 8)
                        {
                            var r = new Row { Tag = tag, Size = size };
                            for (int k = 0; k < 6; k++)
                                r.U[k] = (p + 4 + k * 4 + 4 <= e) ? BitConverter.ToUInt32(b, p + 4 + k * 4) : 0;
                            rows.Add(r);
                        }
                        break;
                    }
                    if (end < 0 || end > e) break;
                    p = (int)end;
                }
            }
        }

        foreach (uint t in new uint[] { 2, 9, 32 })
        {
            var g = rows.Where(r => r.Tag == t).ToList();
            if (g.Count == 0) { Console.WriteLine($"=== tag {t}: none ===\n"); continue; }
            Console.WriteLine($"=== tag {t}: {g.Count} measured extents ===");
            Console.WriteLine($"   size range {g.Min(r => r.Size)} .. {g.Max(r => r.Size)}");
            Console.WriteLine($"   size divisible by 4: {g.Count(r => r.Size % 4 == 0)}/{g.Count}");
            for (int k = 0; k < 6; k++)
            {
                int idx = k;
                int eq = g.Count(r => r.U[idx] == r.Size);
                int p4 = g.Count(r => r.U[idx] + 4 == r.Size);
                int p8 = g.Count(r => r.U[idx] + 8 == r.Size);
                int distinct = g.Select(r => r.U[idx]).Distinct().Count();
                Console.WriteLine($"   payload u32 #{k}: distinct={distinct,-5} ==size:{eq,-4} +4:{p4,-4} +8:{p8}");
            }
            Console.WriteLine("   samples (size: u0,u1,u2,u3): " +
                string.Join("  ", g.Take(6).Select(r => $"({r.Size}: {r.U[0]},{r.U[1]},{r.U[2]},{r.U[3]})")));
            Console.WriteLine();
        }
    }
}
