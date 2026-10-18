// biomemaps <scriptId> [outDir] -- doc 14 SS7.22. Parses every instance of the biome-map asset: the SS7.13
// byte-map header and payload, then the attribute array (RGBA colour, name, display-name key, 8 bytes, int32),
// then the fixed tail. Oracles: (1) payloadLength == w*h*bpp; (2) the whole layout ends exactly on the object's
// end; (3) every texel's RGB is tallied against the attribute colours quantised to bytes (c*255), so "the map
// value resolves to an attribute by colour" is measured, not assumed. With outDir, writes <m_Name>.rgb (raw
// payload) and <m_Name>.txt (attributes) for the orientation check in biomeorient.py. Prints no game content.
using System.Text;

static class BiomeMaps
{
    static string Str(LE r) { int n = r.I32(); var s = Encoding.UTF8.GetString(r.B, r.P, n); r.P += n; r.P = (r.P + 3) & ~3; return s; }

    public static void Run(string[] files, string scriptIdHex, string? outDir)
    {
        var target = Convert.FromHexString(scriptIdHex);
        int total = 0, exact = 0, lenOk = 0;
        long allTexels = 0, allMatched = 0;
        var tails = new Dictionary<string, int>();
        foreach (var f in files)
        {
            var b = File.ReadAllBytes(f);
            var pf = SerializedFileParser.Parse(b);
            if (pf.Error != null) continue;
            foreach (var o in pf.Objects)
            {
                if (o.TypeId < 0 || o.TypeId >= pf.Types.Count) continue;
                var te = pf.Types[o.TypeId];
                if (te.ClassId != 114 || te.ScriptId == null || !te.ScriptId.AsSpan().SequenceEqual(target)) continue;
                long objStart = pf.H.DataOffset + o.ByteOffset, objEnd = objStart + o.ByteSize;
                var mb = MonoBehaviourBaseParser.Parse(b, objStart, objEnd);
                total++;
                var r = new LE(b, (int)mb.ParseEnd);
                int ver = r.I32(); string inner = Str(r);
                int w = r.I32(), h = r.I32(), bpp = r.I32(), plen = r.I32();
                if (plen == w * h * bpp) lenOk++;
                int payload = r.P; r.P += plen; r.P = (r.P + 3) & ~3;
                int stride = r.I32();
                int n = r.I32();
                var attrs = new List<(string name, string disp, byte[] rgb, float[] c, double d8, long raw8, int flag)>();
                for (int i = 0; i < n; i++)
                {
                    var c = new float[4]; for (int k = 0; k < 4; k++) { c[k] = BitConverter.ToSingle(b, r.P); r.P += 4; }
                    string nm = Str(r), disp = Str(r);
                    long raw8 = BitConverter.ToInt64(b, r.P); double d8 = BitConverter.ToDouble(b, r.P); r.P += 8;
                    int flag = r.I32();
                    var rgb = new byte[3]; for (int k = 0; k < 3; k++) rgb[k] = (byte)Math.Round(c[k] * 255);
                    attrs.Add((nm, disp, rgb, c, d8, raw8, flag));
                }
                int tailStart = r.P;
                string tailHex = Convert.ToHexString(b, tailStart, (int)(objEnd - tailStart));
                tails[tailHex] = tails.GetValueOrDefault(tailHex) + 1;
                // texel tally against attribute colours
                var counts = new long[n + 1];
                var key = new Dictionary<int, int>();
                for (int i = 0; i < n; i++) key.TryAdd(attrs[i].rgb[0] << 16 | attrs[i].rgb[1] << 8 | attrs[i].rgb[2], i);
                var distinct = new HashSet<int>();
                for (int t = 0; t < w * h; t++)
                {
                    int p = payload + t * bpp; int v = b[p] << 16 | b[p + 1] << 8 | b[p + 2];
                    distinct.Add(v);
                    counts[key.TryGetValue(v, out var ix) ? ix : n]++;
                }
                allTexels += (long)w * h; allMatched += (long)w * h - counts[n];
                Console.WriteLine($"== {mb.Name} tailF1={BitConverter.ToSingle(b, tailStart + 4)} tailF2={BitConverter.ToSingle(b, tailStart + 8)} tailI3={BitConverter.ToInt32(b, tailStart + 12)} inner={inner} ver={ver} {w}x{h}x{bpp} stride={stride} attrs={n} distinctRGB={distinct.Count} unmatchedTexels={counts[n]} of {(long)w * h} tailLen={objEnd - tailStart}");
                for (int i = 0; i < n; i++)
                {
                    var a = attrs[i];
                    Console.WriteLine($"   [{i}] '{a.name}' disp={a.disp} rgb=({a.rgb[0]},{a.rgb[1]},{a.rgb[2]}) a={a.c[3]} exactByte={a.c.Take(3).All(x => Math.Abs(x * 255 - Math.Round(x * 255)) < 1e-3)} raw8=0x{a.raw8:X16} flag={a.flag} texels={counts[i]} ({100.0 * counts[i] / ((long)w * h):F2}%)");
                }
                if (outDir != null)
                {
                    Directory.CreateDirectory(outDir);
                    File.WriteAllBytes(Path.Combine(outDir, mb.Name + ".rgb"), b.AsSpan(payload, plen).ToArray());
                    File.WriteAllLines(Path.Combine(outDir, mb.Name + ".txt"), new[] { $"{w} {h}" }.Concat(attrs.Select(a => $"{a.rgb[0]} {a.rgb[1]} {a.rgb[2]}\t{a.name}")));
                }
            }
        }
        Console.WriteLine($"\ninstances={total} payloadLen==w*h*bpp: {lenOk}/{total}  texels matching an attribute colour exactly: {allMatched} of {allTexels}");
        Console.WriteLine("distinct tails:");
        foreach (var kv in tails) Console.WriteLine($"  x{kv.Value}  {kv.Key}");
    }
}
