// Fixed-stride vertex layout solver.
// Header is confirmed: [tag=7][13][vertexCount][submeshCount][14][vertex data...]
// Test candidate strides; after vertex data, require submeshCount index arrays whose
// entries are all < vertexCount, then report what is left over in the span.
static class Mesh2
{
    public static void Run(string[] files)
    {
        Console.WriteLine("stride(floats)  exactFit  idxValid/total  leftoverDistribution (bytes x count)\n");
        for (int strideFloats = 10; strideFloats <= 18; strideFloats++)
        {
            int idxValid = 0, idxBad = 0;
            var leftover = new Dictionary<int, int>();
            foreach (var f in files)
            {
                var b = File.ReadAllBytes(f);
                int treeEnd = Anchor.ObjectTreeEnd(b);
                foreach (var (s, e) in MeshProbe.EnumSpans(b, treeEnd))
                {
                    if (BitConverter.ToUInt32(b, s) != 7) continue;
                    if (s + 20 > e) continue;
                    uint c13 = BitConverter.ToUInt32(b, s + 4);
                    uint vcount = BitConverter.ToUInt32(b, s + 8);
                    uint sub = BitConverter.ToUInt32(b, s + 12);
                    uint c14 = BitConverter.ToUInt32(b, s + 16);
                    if (c13 != 13 || c14 != 14) continue;
                    if (vcount == 0 || vcount > 300000 || sub == 0 || sub > 8) continue;

                    long after = (long)s + 20 + (long)vcount * strideFloats * 4;
                    if (after + 4 > e) { idxBad++; continue; }
                    var r = new R(b, (int)after);
                    bool good = true;
                    for (uint i = 0; i < sub; i++)
                    {
                        if (!r.Can(4)) { good = false; break; }
                        uint cnt = r.U32();
                        if (cnt == 0 || cnt % 3 != 0 || cnt > 600000 || !r.Can((int)cnt * 4)) { good = false; break; }
                        for (uint k = 0; k < cnt; k++)
                            if (r.U32() >= vcount) { good = false; break; }
                        if (!good) break;
                    }
                    if (!good) { idxBad++; continue; }
                    idxValid++;
                    int left = e - r.P;
                    leftover[left] = leftover.TryGetValue(left, out var q) ? q + 1 : 1;
                }
            }
            var top = leftover.OrderByDescending(x => x.Value).Take(6).Select(x => $"{x.Key}x{x.Value}");
            int exact = leftover.TryGetValue(0, out var z) ? z : 0;
            Console.WriteLine($"{strideFloats,10}      {exact,6}    {idxValid,6}/{idxValid + idxBad,-6}  {string.Join("  ", top)}");
        }
    }
}
