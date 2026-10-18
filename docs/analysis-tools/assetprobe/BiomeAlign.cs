// biomealign <assetsFile> <heightInnerName> <dumpDir> <biome m_Name> <attr,attr...> -- doc 14 SS7.22.4.
// Relative-alignment oracle between a biome map (dumped by `biomemaps`) and the same body's elevation map
// (SS7.13, located by its inner name: the second occurrence of the string, length prefix re-checked). The biome
// map is nearest-neighbour resampled onto the elevation grid. For each of the 4 axis flips and every column
// shift, the score is (mean elevation outside the listed attributes - mean inside) / global sd. Coarse search on
// a 1024x512 decimation, then fine search at full resolution. The claim under test: one shared pixel grid
// (no flip, shift 0). Prints numbers only.
using System.Text;

static class BiomeAlign
{
    public static void Run(string assets, string hname, string dump, string bname, string[] attrs)
    {
        var b = File.ReadAllBytes(assets);
        var nb = Encoding.ASCII.GetBytes(hname);
        int i = b.AsSpan().IndexOf(nb); i = i + 1 + b.AsSpan(i + 1).IndexOf(nb);
        if (BitConverter.ToInt32(b, i - 4) != nb.Length) throw new Exception("length prefix mismatch");
        int p = i + ((nb.Length + 3) & ~3);
        int w = BitConverter.ToInt32(b, p), h = BitConverter.ToInt32(b, p + 4), bpp = BitConverter.ToInt32(b, p + 8), n = BitConverter.ToInt32(b, p + 12);
        if (n != w * h * bpp || bpp != 1) throw new Exception($"unexpected {w}x{h}x{bpp} {n}");
        int hp = p + 16;
        var lines = File.ReadAllLines(Path.Combine(dump, bname + ".txt"));
        var wh = lines[0].Split(' ').Select(int.Parse).ToArray(); int bw = wh[0], bh = wh[1];
        var sel = new HashSet<int>(lines.Skip(1).Where(l => attrs.Contains(l.Split('\t')[1]))
            .Select(l => { var c = l.Split('\t')[0].Split(' ').Select(int.Parse).ToArray(); return c[0] << 16 | c[1] << 8 | c[2]; }));
        var px = File.ReadAllBytes(Path.Combine(dump, bname + ".rgb"));
        bool Mask(int y, int x) { int yy = (int)((long)y * bh / h), xx = (int)((long)x * bw / w); int q = (yy * bw + xx) * 3; return sel.Contains(px[q] << 16 | px[q + 1] << 8 | px[q + 2]); }
        // full-res mask and height
        var M = new bool[h, w]; var H = new byte[h, w]; double sum = 0, sum2 = 0; long cnt = 0;
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) { M[y, x] = Mask(y, x); H[y, x] = b[hp + y * w + x]; sum += H[y, x]; sum2 += H[y, x] * H[y, x]; if (M[y, x]) cnt++; }
        double mean = sum / ((long)w * h), sd = Math.Sqrt(sum2 / ((long)w * h) - mean * mean);
        Console.WriteLine($"elevation {w}x{h}; biome {bw}x{bh}; mask fraction {(double)cnt / ((long)w * h):F4}; elevation sd {sd:F2}");
        double Score(bool fv, bool fu, int s, int step)
        {
            double inS = 0, total = 0; long inN = 0, totN = 0;
            for (int y = 0; y < h; y += step) for (int x = 0; x < w; x += step)
            {
                int my = fv ? h - 1 - y : y; int mx0 = ((x - s) % w + w) % w; int mx = fu ? w - 1 - mx0 : mx0;
                double v = H[y, x]; total += v; totN++;
                if (M[my, mx]) { inS += v; inN++; }
            }
            double inMean = inS / inN, outMean = (total - inS) / (totN - inN);
            return (outMean - inMean) / sd;
        }
        int st = w / 1024;
        foreach (var fv in new[] { false, true }) foreach (var fu in new[] { false, true })
        {
            var scores = Enumerable.Range(0, 1024).Select(k => (k, sc: Score(fv, fu, k * st, st * 2))).ToList();
            var best = scores.MaxBy(t => t.sc);
            var fine = Enumerable.Range(best.k * st - 2 * st, 4 * st + 1).Select(s => (s: ((s % w) + w) % w, sc: Score(fv, fu, s, 1))).MaxBy(t => t.sc);
            var second = scores.Where(t => Math.Abs(t.k - best.k) > 16 && Math.Abs(t.k - best.k) < 1008).Max(t => t.sc);
            Console.WriteLine($"flipRows={fv,-5} flipCols={fu,-5} best shift={fine.s,5} cols score={fine.sc:F4}  shift0 score={Score(fv, fu, 0, 1):F4}  best score >16 cols away (coarse)={second:F4}");
        }
    }
}
