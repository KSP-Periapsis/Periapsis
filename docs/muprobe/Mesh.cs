// Mesh chunk header identification + channel-layout solver.
static class MeshProbe
{
    public static void Headers(string[] files)
    {
        var slot = new Dictionary<int, Dictionary<uint, int>>();
        for (int i = 0; i < 5; i++) slot[i] = new();
        int n = 0;
        foreach (var f in files)
        {
            var b = File.ReadAllBytes(f);
            int treeEnd = Anchor.ObjectTreeEnd(b);
            foreach (var (spanStart, spanEnd) in EnumSpans(b, treeEnd))
            {
                if (BitConverter.ToUInt32(b, spanStart) != 7) continue;
                if (spanStart + 24 > spanEnd) continue;
                for (int i = 0; i < 5; i++)
                {
                    uint v = BitConverter.ToUInt32(b, spanStart + 4 + i * 4);
                    var d = slot[i];
                    d[v] = d.TryGetValue(v, out var c) ? c + 1 : 1;
                }
                n++;
            }
        }
        Console.WriteLine($"tag-7 chunks sampled: {n}\n");
        for (int i = 0; i < 5; i++)
        {
            var top = slot[i].OrderByDescending(x => x.Value).Take(8).Select(x => $"{x.Key}x{x.Value}");
            Console.WriteLine($"  u32 slot {i}: {slot[i].Count,5} distinct   top: {string.Join("  ", top)}");
        }
    }

    // Solve the channel layout: try candidate (mask bit -> component count) assignments,
    // require vertex arrays + submesh index arrays to consume the span exactly and all
    // indices to be < vertexCount.
    public static void Solve(string[] files)
    {
        // candidate channel tables: ordered list of (bit, floatsPerVertex)
        var candidates = new List<(string name, (int bit, int comps)[] chans)>
        {
            ("pos,uv,uv2,norm,tan (bits0-4)", new[]{(0,3),(1,2),(2,2),(3,3),(4,4)}),
            ("pos,norm,tan,uv,uv2 (bits0-4)", new[]{(0,3),(1,3),(2,4),(3,2),(4,2)}),
            ("pos,norm,col,uv,uv2,tan",       new[]{(0,3),(1,3),(2,4),(3,2),(4,2),(5,4)}),
            ("pos,uv,uv2,norm,tan,col",       new[]{(0,3),(1,2),(2,2),(3,3),(4,4),(5,4)}),
            ("pos,col,uv,uv2,norm,tan",       new[]{(0,3),(1,4),(2,2),(3,2),(4,3),(5,4)}),
        };

        foreach (var cand in candidates)
        {
            int ok = 0, bad = 0;
            var failMasks = new Dictionary<uint, int>();
            foreach (var f in files)
            {
                var b = File.ReadAllBytes(f);
                int treeEnd = Anchor.ObjectTreeEnd(b);
                foreach (var (spanStart, spanEnd) in EnumSpans(b, treeEnd))
                {
                    if (BitConverter.ToUInt32(b, spanStart) != 7) continue;
                    if (spanStart + 24 > spanEnd) continue;
                    var r = new R(b, spanStart + 4);
                    uint c0 = r.U32();          // constant?
                    uint vcount = r.U32();
                    uint submesh = r.U32();
                    uint mask = r.U32();
                    if (vcount == 0 || vcount > 200000) { continue; }
                    long need = 0;
                    foreach (var (bit, comps) in cand.chans)
                        if ((mask & (1u << bit)) != 0) need += (long)vcount * comps * 4;
                    long after = r.P + need;
                    if (after > spanEnd) { bad++; failMasks[mask] = failMasks.TryGetValue(mask, out var q) ? q + 1 : 1; continue; }
                    // submesh index arrays
                    var r2 = new R(b, (int)after);
                    bool good = true;
                    for (uint s = 0; s < submesh; s++)
                    {
                        if (!r2.Can(4)) { good = false; break; }
                        uint cnt = r2.U32();
                        if (cnt == 0 || cnt > 400000 || !r2.Can((int)cnt * 4)) { good = false; break; }
                        for (uint k = 0; k < cnt; k++)
                        {
                            uint idx = r2.U32();
                            if (idx >= vcount) { good = false; break; }
                        }
                        if (!good) break;
                    }
                    if (good && r2.P == spanEnd) ok++;
                    else { bad++; failMasks[mask] = failMasks.TryGetValue(mask, out var q2) ? q2 + 1 : 1; }
                }
            }
            Console.WriteLine($"{cand.name,-34}  exact={ok,5}  fail={bad,5}");
            if (ok > 0 && bad > 0)
            {
                var top = failMasks.OrderByDescending(x => x.Value).Take(5).Select(x => $"mask{x.Key}x{x.Value}");
                Console.WriteLine($"    failing masks: {string.Join("  ", top)}");
            }
        }
    }

    public static IEnumerable<(int start, int end)> EnumSpans(byte[] b, int treeEnd)
    {
        var kept = new List<(int start, int aft)>();
        int guard = -1;
        for (int o = 8; o < treeEnd; o++)
        {
            if (o < guard) continue;
            if (Spans.LooksLikeObjectHeader(b, o, out int aft, out _)) { kept.Add((o, aft)); guard = aft; }
        }
        for (int i = 0; i < kept.Count; i++)
        {
            int s = kept[i].aft;
            int e = (i + 1 < kept.Count) ? kept[i + 1].start : treeEnd;
            if (e > s) yield return (s, e);
        }
    }
}
