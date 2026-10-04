// Instrument for doc 17 SS3.3 / doc 14 SS7.14.6: the launch-site elevation decal (scriptId C05DC8FF...).
//
//   decaldump <outDir>  -- for every C05DC8FF instance: print the consumed fields, follow the map PPtr at
//       +52 to the bpp=2 map asset (14 SS7.13 layout), print its texel statistics (with denominators), and
//       write a grey-scale PNG of it to <outDir> for visual inspection. Also writes the home body's global
//       elevation map the same way. The PNGs are analysis output for the person running the tool; they are
//       never committed (CONTRIBUTING: no redistribution).
//
//   decalstrip <outDir> -- profiles through the decal map: row and column texel histograms of the flattest
//       runs, used to find the long flat strip a runway would make, independently of any projection guess.
using System.IO.Compression;
using System.Text;

static class Decal
{
    public const string DecalScriptId = "C05DC8FF1BFE2755789E2FC8FB2A6240";

    public sealed record MapAsset(string Name, int W, int H, int Bpp, byte[] Data);

    public sealed record Instance(string File, long PathId, string Owner, byte[] Custom, MapAsset? Map);

    public static List<Instance> Load(string[] files)
    {
        var target = Convert.FromHexString(DecalScriptId);
        var result = new List<Instance>();
        foreach (var f in files)
        {
            var b = File.ReadAllBytes(f);
            var pf = SerializedFileParser.Parse(b);
            if (pf.Error != null) continue;
            var byPathId = pf.Objects.ToDictionary(o => o.PathId);
            var ownerOf = new Dictionary<long, string>();
            foreach (var o in pf.Objects)
            {
                if (o.TypeId < 0 || o.TypeId >= pf.Types.Count || pf.Types[o.TypeId].ClassId != 1) continue;
                long gs = pf.H.DataOffset + o.ByteOffset;
                var g = GameObjectParser.Parse(b, gs, gs + o.ByteSize);
                if (g.Error != null) continue;
                foreach (var c in g.Components) if (c.FileId == 0) ownerOf[c.PathId] = g.Name;
            }
            foreach (var o in pf.Objects)
            {
                if (o.TypeId < 0 || o.TypeId >= pf.Types.Count) continue;
                var te = pf.Types[o.TypeId];
                if (te.ClassId != 114 || te.ScriptId == null || !te.ScriptId.AsSpan().SequenceEqual(target)) continue;
                long s = pf.H.DataOffset + o.ByteOffset, e = s + o.ByteSize;
                var mb = MonoBehaviourBaseParser.Parse(b, s, e);
                if (mb.Error != null) continue;
                var custom = b.AsSpan((int)mb.ParseEnd, (int)(e - mb.ParseEnd)).ToArray();
                MapAsset? map = null;
                if (custom.Length >= 64 && BitConverter.ToInt32(custom, 52) == 0)
                {
                    long pid = BitConverter.ToInt64(custom, 56);
                    if (byPathId.TryGetValue(pid, out var mo))
                        map = ReadMap(b, pf.H.DataOffset + mo.ByteOffset, mo.ByteSize);
                }
                result.Add(new Instance(Path.GetFileName(f), o.PathId, ownerOf.GetValueOrDefault(o.PathId, "?"), custom, map));
            }
        }
        return result;
    }

    // 14 SS7.13: MonoBehaviour base, int32 1, aligned name, w, h, bpp, int32 length, bytes, int32 stride.
    public static MapAsset? ReadMap(byte[] b, long start, long size)
    {
        var mb = MonoBehaviourBaseParser.Parse(b, start, start + size);
        if (mb.Error != null) return null;
        int cs = (int)mb.ParseEnd;
        int nameLen = BitConverter.ToInt32(b, cs + 4);
        if (nameLen < 0 || nameLen > 256) return null;
        var name = Encoding.ASCII.GetString(b, cs + 8, nameLen);
        int p = 8 + nameLen;
        if (p % 4 != 0) p += 4 - p % 4;
        int w = BitConverter.ToInt32(b, cs + p), h = BitConverter.ToInt32(b, cs + p + 4), bpp = BitConverter.ToInt32(b, cs + p + 8);
        int len = BitConverter.ToInt32(b, cs + p + 12);
        if (len != w * h * bpp) return null;
        return new MapAsset(name, w, h, bpp, b.AsSpan(cs + p + 16, len).ToArray());
    }

    public static MapAsset? FindNamedMap(string[] files, string name)
    {
        foreach (var f in files)
        {
            var b = File.ReadAllBytes(f);
            if (b.Length < 1_000_000) continue;
            var pf = SerializedFileParser.Parse(b);
            if (pf.Error != null) continue;
            foreach (var o in pf.Objects)
            {
                if (o.TypeId < 0 || o.TypeId >= pf.Types.Count || pf.Types[o.TypeId].ClassId != 114) continue;
                if (o.ByteSize < 100_000) continue;
                var m = ReadMap(b, pf.H.DataOffset + o.ByteOffset, o.ByteSize);
                if (m != null && m.Name == name) return m;
            }
        }
        return null;
    }

    /// <summary>Texel value: bpp 1 = byte, bpp 2 = little-endian uint16 (14 SS7.13 reads it this way; checked below).</summary>
    public static int Channel = -1;   // -1 = whole texel; 0/1 = that byte of a bpp=2 texel

    public static int Texel(MapAsset m, int x, int y)
    {
        if (Channel >= 0 && m.Bpp == 2) return m.Data[(y * m.W + x) * 2 + Channel];
        int i = (y * m.W + x) * m.Bpp;
        return m.Bpp == 2 ? m.Data[i] | m.Data[i + 1] << 8 : m.Data[i];
    }

    public static void Dump(string[] files, string outDir)
    {
        Directory.CreateDirectory(outDir);
        var instances = Load(files);
        Console.WriteLine($"{DecalScriptId}: {instances.Count} instance(s)");
        foreach (var inst in instances)
        {
            var c = inst.Custom;
            Console.WriteLine($"\n== {inst.Owner} ({inst.File} pathId {inst.PathId}), custom length {c.Length}");
            for (int off = 24; off + 4 <= c.Length; off += 4)
            {
                var i32 = BitConverter.ToInt32(c, off);
                var f32 = BitConverter.ToSingle(c, off);
                var f64 = off + 8 <= c.Length ? BitConverter.ToDouble(c, off) : double.NaN;
                Console.WriteLine($"  +{off,-4} i32={i32,-12} f32={f32,-14:G8} f64(here)={f64:G10}");
            }
            if (inst.Map is not { } m) { Console.WriteLine("  map: not resolved"); continue; }
            Console.WriteLine($"  map \"{m.Name}\" {m.W}x{m.H} bpp={m.Bpp}");
            Stats(m);
            WritePng(Path.Combine(outDir, $"decal-{inst.Owner}.png"), m, 0, 0, m.W, m.H);
            if (m.Bpp == 2)
            {
                for (Channel = 0; Channel < 2; Channel++)
                {
                    Console.WriteLine($"  -- byte {Channel} alone:");
                    Stats(m);
                    WritePng(Path.Combine(outDir, $"decal-{inst.Owner}-byte{Channel}.png"), m, 0, 0, m.W, m.H);
                }
                Channel = 1;
                foreach (var thr in new[] { 128, 200, 250 })
                {
                    int x0 = m.W, x1 = -1, y0 = m.H, y1 = -1, cnt = 0;
                    for (int y = 0; y < m.H; y++)
                        for (int x = 0; x < m.W; x++)
                            if (Texel(m, x, y) >= thr) { cnt++; x0 = System.Math.Min(x0, x); x1 = System.Math.Max(x1, x); y0 = System.Math.Min(y0, y); y1 = System.Math.Max(y1, y); }
                    Console.WriteLine($"  byte1 >= {thr}: {cnt}/{m.W * m.H} texels, bbox x {x0}..{x1} ({x1 - x0 + 1} px), y {y0}..{y1} ({y1 - y0 + 1} px)");
                }
                WritePng(Path.Combine(outDir, $"decal-{inst.Owner}-byte1-top.png"), m, 0, 0, m.W, m.H, 200, 255);
                WritePng(Path.Combine(outDir, $"decal-{inst.Owner}-byte1-low.png"), m, 0, 0, m.W, m.H, 0, 40);
                Channel = 0;
                WritePng(Path.Combine(outDir, $"decal-{inst.Owner}-byte0-low.png"), m, 0, 0, m.W, m.H, 0, 60);
                Channel = -1;
                // Joint: how often each byte is 255 / 0, and the correlation between them.
                int n = m.W * m.H, b0full = 0, b1full = 0, b0zero = 0, b1zero = 0;
                double s0 = 0, s1 = 0, s00 = 0, s11 = 0, s01 = 0;
                for (int i = 0; i < n; i++)
                {
                    int a = m.Data[2 * i], q = m.Data[2 * i + 1];
                    if (a == 255) b0full++; if (q == 255) b1full++; if (a == 0) b0zero++; if (q == 0) b1zero++;
                    s0 += a; s1 += q; s00 += a * a; s11 += q * q; s01 += a * q;
                }
                double cov = s01 / n - s0 / n * s1 / n;
                double r = cov / System.Math.Sqrt((s00 / n - s0 / n * s0 / n) * (s11 / n - s1 / n * s1 / n));
                Console.WriteLine($"  joint: byte0==255 {b0full}/{n}, byte1==255 {b1full}/{n}, byte0==0 {b0zero}/{n}, byte1==0 {b1zero}/{n}, corr {r:F3}");
            }
        }

        var global = FindNamedMap(files, "kerbin_height_new");
        if (global != null)
        {
            Console.WriteLine($"\nglobal \"{global.Name}\" {global.W}x{global.H} bpp={global.Bpp}");
            Stats(global);
            WritePng(Path.Combine(outDir, "global-height.png"), global, 0, 0, global.W, global.H);
        }
    }

    static void Stats(MapAsset m)
    {
        int n = m.W * m.H, min = int.MaxValue, max = int.MinValue;
        var hist = new Dictionary<int, int>();
        long sum = 0;
        for (int y = 0; y < m.H; y++)
            for (int x = 0; x < m.W; x++)
            {
                int v = Texel(m, x, y);
                sum += v; if (v < min) min = v; if (v > max) max = v;
                hist[v] = hist.GetValueOrDefault(v) + 1;
            }
        Console.WriteLine($"  texels {n}: min {min} max {max} mean {(double)sum / n:F1}, distinct {hist.Count}");
        foreach (var kv in hist.OrderByDescending(k => k.Value).Take(8))
            Console.WriteLine($"    value {kv.Key,-6} x {kv.Value,-8} ({100.0 * kv.Value / n:F2}%)");
        // Border ring: what the decal holds at its own edge.
        var border = new Dictionary<int, int>();
        int bn = 0;
        for (int x = 0; x < m.W; x++) { Add(border, Texel(m, x, 0)); Add(border, Texel(m, x, m.H - 1)); bn += 2; }
        for (int y = 1; y < m.H - 1; y++) { Add(border, Texel(m, 0, y)); Add(border, Texel(m, m.W - 1, y)); bn += 2; }
        Console.WriteLine($"  border ring {bn} texels, distinct {border.Count}; top: " +
            string.Join(", ", border.OrderByDescending(k => k.Value).Take(5).Select(k => $"{k.Key} x{k.Value}")));
        static void Add(Dictionary<int, int> d, int v) => d[v] = d.GetValueOrDefault(v) + 1;
    }

    /// <summary>8-bit grey PNG, min..max stretched, of the window (x0,y0,w,h). Row 0 of the map is written first.</summary>
    public static void WritePng(string path, MapAsset m, int x0, int y0, int w, int h, int? lo = null, int? hi = null)
    {
        int min = int.MaxValue, max = int.MinValue;
        for (int y = y0; y < y0 + h; y++)
            for (int x = x0; x < x0 + w; x++) { int v = Texel(m, x, y); if (v < min) min = v; if (v > max) max = v; }
        min = lo ?? min; max = hi ?? max;
        var raw = new byte[h * (w + 1)];
        for (int y = 0; y < h; y++)
        {
            raw[y * (w + 1)] = 0;
            for (int x = 0; x < w; x++)
            {
                int v = Texel(m, x0 + x, y0 + y);
                raw[y * (w + 1) + 1 + x] = (byte)System.Math.Clamp(max > min ? (v - min) * 255 / (max - min) : 0, 0, 255);
            }
        }
        using var fs = File.Create(path);
        fs.Write(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 });
        var ihdr = new byte[13];
        BE32(ihdr, 0, w); BE32(ihdr, 4, h); ihdr[8] = 8; ihdr[9] = 0;
        Chunk(fs, "IHDR", ihdr);
        using (var ms = new MemoryStream())
        {
            using (var z = new ZLibStream(ms, CompressionLevel.Optimal, true)) z.Write(raw);
            Chunk(fs, "IDAT", ms.ToArray());
        }
        Chunk(fs, "IEND", Array.Empty<byte>());
    }

    static void BE32(byte[] a, int o, int v) { a[o] = (byte)(v >> 24); a[o + 1] = (byte)(v >> 16); a[o + 2] = (byte)(v >> 8); a[o + 3] = (byte)v; }

    static void Chunk(Stream s, string type, byte[] data)
    {
        var len = new byte[4]; BE32(len, 0, data.Length); s.Write(len);
        var td = Encoding.ASCII.GetBytes(type).Concat(data).ToArray();
        s.Write(td);
        var crc = new byte[4]; BE32(crc, 0, (int)Crc(td)); s.Write(crc);
    }

    static uint Crc(byte[] d)
    {
        uint c = 0xFFFFFFFF;
        foreach (var x in d)
        {
            c ^= x;
            for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320 ^ (c >> 1) : c >> 1;
        }
        return c ^ 0xFFFFFFFF;
    }
}
