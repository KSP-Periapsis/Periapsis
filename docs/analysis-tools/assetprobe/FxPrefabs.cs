// fxprefabs -- doc 29 SS5. For each named root GameObject (the effect prefabs that part configs reference by
// bare name), list its components and, for every ParticleSystemRenderer (199), follow m_Materials -> Material ->
// m_Shader and each m_TexEnvs texture. Uses only layouts already validated elsewhere in this tool: GameObject
// (doc 14 SS7.5), Renderer base (Renderer.cs; ParticleSystemRenderer shares the Renderer base fields), Material
// (doc 14 SS7.18), externals (doc 14 SS7.17). Shader *names* are not read here: a 2019.4 Shader's m_Name is empty
// (doc 27 SS3.5), so the shader is printed as file:pathId and joined against `shaderprobe <install> oracle`.
//
// usage: assetprobe <KSP_x64_Data-dir> fxprefabs <comma-separated-names | @file-with-one-name-per-line>
static class FxPrefabs
{
    static readonly Dictionary<string, byte[]> Bytes = new(StringComparer.OrdinalIgnoreCase);
    static byte[] B(string p) { if (!Bytes.TryGetValue(p, out var b)) Bytes[p] = b = File.ReadAllBytes(p); return b; }

    static string FirstString(FileIndex fi, ObjEntry o)
    {
        var b = B(fi.Path);
        long s = fi.DataOffset + o.ByteOffset;
        int len = BitConverter.ToInt32(b, (int)s);
        return (len >= 0 && len <= 512) ? System.Text.Encoding.ASCII.GetString(b, (int)s + 4, len) : "?";
    }

    public static void Run(string[] files, string arg)
    {
        var wanted = (arg.StartsWith("@") ? File.ReadAllLines(arg[1..]) : arg.Split(','))
                     .Select(x => x.Trim()).Where(x => x.Length > 0).ToHashSet(StringComparer.Ordinal);
        string dataDir = Path.GetDirectoryName(Path.GetFullPath(files[0]))!;
        var index = new Dictionary<string, FileIndex>(StringComparer.OrdinalIgnoreCase);
        foreach (var f in files) { var fi = ExternalsMode.IndexFile(f); if (fi != null) index[fi.Path] = fi; }
        (FileIndex?, ObjEntry?) Resolve(FileIndex self, int fileId, long pathId)
        {
            if (pathId == 0) return (null, null);
            var t = self;
            if (fileId != 0)
            {
                int i = fileId - 1;
                if (i < 0 || i >= self.Externals.Count) return (null, null);
                var p = ExternalsMode.ResolveExternalPath(dataDir, self.Externals[i].PathName);
                if (p == null) return (null, null);
                if (!index.TryGetValue(p, out t)) { t = ExternalsMode.IndexFile(p); if (t == null) return (null, null); index[p] = t; }
            }
            return t.ByPathId.TryGetValue(pathId, out var o) ? (t, o) : (null, null);
        }

        var found = new Dictionary<string, int>(StringComparer.Ordinal);
        var compTally = new Dictionary<string, int>();
        var shaderTally = new Dictionary<string, int>();
        var texTally = new Dictionary<string, int>();
        int renderers = 0, matsOk = 0, matsTotal = 0, matsNull = 0;
        foreach (var f in files)
        {
            if (!index.TryGetValue(Path.GetFullPath(f), out var fi)) continue;
            var b = B(fi.Path);
            foreach (var o in fi.ByPathId.Values.OrderBy(x => x.PathId))
            {
                if (fi.ClassOf(o) != 1) continue;
                long s = fi.DataOffset + o.ByteOffset;
                var g = GameObjectParser.Parse(b, s, s + o.ByteSize);
                if (g.Error != null || !wanted.Contains(g.Name)) continue;
                found[g.Name] = found.GetValueOrDefault(g.Name) + 1;
                var classes = new List<string>();
                var lines = new List<string>();
                foreach (var c in g.Components)
                {
                    var (cf, co) = Resolve(fi, c.FileId, c.PathId);
                    if (cf == null || co == null) { classes.Add("?"); continue; }
                    int cls = cf.ClassOf(co);
                    classes.Add(Types.Known.TryGetValue(cls, out var n) ? n : cls.ToString());
                    if (cls != 199) continue;
                    renderers++;
                    long rs = cf.DataOffset + co.ByteOffset;
                    var r = RendererParser.Parse(B(cf.Path), rs, rs + co.ByteSize, 199);
                    if (r.Error != null) { lines.Add($"      renderer parse error {r.Error}"); continue; }
                    foreach (var m in r.Materials)
                    {
                        matsTotal++;
                        var (mf, mo) = Resolve(cf, m.FileId, m.PathId);
                        if (mf == null || mo == null || mf.ClassOf(mo) != 21) { { if (m.PathId == 0) { matsNull++; continue; } lines.Add($"      material unresolved fileId={m.FileId} pathId={m.PathId}"); continue; } }
                        long ms = mf.DataOffset + mo.ByteOffset;
                        var mat = MaterialFullParser.Parse(B(mf.Path), ms, ms + mo.ByteSize);
                        if (mat.Error != null) { lines.Add($"      material parse error {mat.Error}"); continue; }
                        matsOk++;
                        var (sf, so) = Resolve(mf, mat.Shader.FileId, mat.Shader.PathId);
                        string sh = sf != null && so != null && sf.ClassOf(so) == 48 ? $"{sf.Name}:{so.PathId}" : $"unresolved({mat.Shader.FileId},{mat.Shader.PathId})";
                        shaderTally[sh] = shaderTally.GetValueOrDefault(sh) + 1;
                        var texs = new List<string>();
                        foreach (var t in mat.TexEnvs)
                        {
                            if (t.PathId == 0) continue;
                            var (tf, to) = Resolve(mf, t.FileId, t.PathId);
                            string tn = tf != null && to != null ? $"{FirstString(tf, to)}(class {tf.ClassOf(to)}, {tf.Name})" : "unresolved";
                            texs.Add($"{t.Prop}={tn}");
                            texTally[tn] = texTally.GetValueOrDefault(tn) + 1;
                        }
                        lines.Add($"      material \"{mat.Name}\" ({mf.Name}) shader={sh} tex: {string.Join(" ", texs)}");
                    }
                }
                string key = string.Join("+", classes.OrderBy(x => x));
                compTally[key] = compTally.GetValueOrDefault(key) + 1;
                Console.WriteLine($"{fi.Name} pathId={o.PathId} \"{g.Name}\" components: {string.Join(", ", classes)}");
                foreach (var l in lines) Console.WriteLine(l);
            }
        }
        Console.WriteLine($"\nrequested names: {wanted.Count}; found as GameObject: {found.Count}");
        foreach (var w in wanted.Where(w => !found.ContainsKey(w))) Console.WriteLine($"  NOT FOUND: {w}");
        foreach (var kv in found.Where(kv => kv.Value > 1)) Console.WriteLine($"  found {kv.Value} times: {kv.Key}");
        Console.WriteLine("component sets:"); foreach (var kv in compTally.OrderByDescending(x => x.Value)) Console.WriteLine($"  {kv.Value,4}  {kv.Key}");
        Console.WriteLine($"ParticleSystemRenderers: {renderers}; material slots {matsTotal}: parsed {matsOk}, null {matsNull}");
        Console.WriteLine("shaders (file:pathId):"); foreach (var kv in shaderTally.OrderByDescending(x => x.Value)) Console.WriteLine($"  {kv.Value,4}  {kv.Key}");
        Console.WriteLine("textures:"); foreach (var kv in texTally.OrderByDescending(x => x.Value)) Console.WriteLine($"  {kv.Value,4}  {kv.Key}");
    }
}
