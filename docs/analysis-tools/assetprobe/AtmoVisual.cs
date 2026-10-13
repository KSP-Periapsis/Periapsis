// Instrument for doc 16 SS9 (atmosphere visual parameters). Two questions, both answered from bytes alone:
//  A. CelestialBody (default scriptId 336B6C21...): locate the 8-entry float altitude array that sits after the
//     pressure curve (count int32 = 8, first value 0, values non-decreasing, last >= 1000) by that property,
//     not by a fixed offset, and print the four float32 that follow it plus the next six words. Every hit is
//     reported, so a second accidental match would be visible.
//  B. The scaled-space atmosphere-shell component (default scriptId 6BC69BCE...): print every non-zero 4-byte
//     word of its custom data, per instance, so the per-body differences are the whole output.
// Offsets are relative to customDataStart. The corpus path is an argument (CONTRIBUTING SS4).
using System.Globalization;

static class AtmoVisual
{
    static readonly CultureInfo IC = CultureInfo.InvariantCulture;

    static IEnumerable<(string file, long pathId, string owner, byte[] b, int cs, int len)> Instances(string[] files, byte[] script)
    {
        foreach (var f in files)
        {
            var b = File.ReadAllBytes(f);
            var pf = SerializedFileParser.Parse(b);
            if (pf.Error != null) continue;
            var mine = new HashSet<long>();
            foreach (var o in pf.Objects)
            {
                if (o.TypeId < 0 || o.TypeId >= pf.Types.Count) continue;
                var te = pf.Types[o.TypeId];
                if (te.ClassId == 114 && te.ScriptId != null && te.ScriptId.AsSpan().SequenceEqual(script)) mine.Add(o.PathId);
            }
            if (mine.Count == 0) continue;
            var owner = new Dictionary<long, string>();
            foreach (var o in pf.Objects)
            {
                if (o.TypeId < 0 || o.TypeId >= pf.Types.Count || pf.Types[o.TypeId].ClassId != 1) continue;
                long s = pf.H.DataOffset + o.ByteOffset;
                var g = GameObjectParser.Parse(b, s, s + o.ByteSize);
                if (g.Error != null) continue;
                foreach (var c in g.Components) if (c.FileId == 0 && mine.Contains(c.PathId)) owner[c.PathId] = g.Name;
            }
            foreach (var o in pf.Objects.Where(o => mine.Contains(o.PathId)))
            {
                long s = pf.H.DataOffset + o.ByteOffset, e = s + o.ByteSize;
                var mb = MonoBehaviourBaseParser.Parse(b, s, e);
                if (mb.Error != null) continue;
                yield return (Path.GetFileName(f), o.PathId, owner.GetValueOrDefault(o.PathId, "?"), b, (int)mb.ParseEnd, (int)(e - mb.ParseEnd));
            }
        }
    }

    static float F(byte[] b, int p) => BitConverter.ToSingle(b, p);
    static int I(byte[] b, int p) => BitConverter.ToInt32(b, p);
    static string S(float v) => v.ToString("G9", IC);

    public static void Run(string[] files, string bodyScript, string shellScript)
    {
        Console.WriteLine("== A. CelestialBody: colour after the 8-entry altitude array ==");
        int n = 0, single = 0;
        foreach (var (file, pid, owner, b, cs, len) in Instances(files, Convert.FromHexString(bodyScript)))
        {
            n++;
            var hits = new List<int>();
            for (int off = 0; off + 4 + 32 + 40 <= len; off += 4)
            {
                if (I(b, cs + off) != 8) continue;
                var v = Enumerable.Range(0, 8).Select(k => F(b, cs + off + 4 + 4 * k)).ToArray();
                if (v[0] != 0f || v[7] < 1000f || v.Any(x => !float.IsFinite(x))) continue;
                bool mono = true; for (int k = 1; k < 8; k++) if (v[k] < v[k - 1]) mono = false;
                if (mono) hits.Add(off);
            }
            if (hits.Count == 1) single++;
            foreach (var h in hits)
            {
                int c = cs + h + 36;
                var arr = string.Join(",", Enumerable.Range(0, 8).Select(k => S(F(b, cs + h + 4 + 4 * k))));
                var rgba = string.Join(", ", Enumerable.Range(0, 4).Select(k => S(F(b, c + 4 * k))));
                var next = string.Join(" ", Enumerable.Range(4, 6).Select(k => I(b, c + 4 * k).ToString()));
                Console.WriteLine($"  {owner,-8} pathId={pid,-6} array@+{h,-5} [{arr}]  colour@+{h + 36}=({rgba})  next i32: {next}");
            }
            if (hits.Count == 0) Console.WriteLine($"  {owner,-8} pathId={pid,-6} NO altitude array found");
        }
        Console.WriteLine($"  instances: {n}; with exactly one altitude-array hit: {single}");

        Console.WriteLine("\n== B. atmosphere-shell component: non-zero words of custom data ==");
        int m = 0;
        foreach (var (file, pid, owner, b, cs, len) in Instances(files, Convert.FromHexString(shellScript)))
        {
            m++;
            var words = new List<string>();
            for (int off = 0; off + 4 <= len; off += 4)
            {
                int iv = I(b, cs + off); if (iv == 0) continue;
                float fv = F(b, cs + off);
                words.Add(Math.Abs(iv) < 65536 ? $"+{off}:i{iv}" : $"+{off}:{S(fv)}");
            }
            Console.WriteLine($"  pathId={pid,-6} owner=\"{owner}\" customLen={len}  {string.Join("  ", words)}");
        }
        Console.WriteLine($"  instances: {m}");
    }
}
