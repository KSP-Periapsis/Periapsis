using System.Text;

static class Modes
{
    public static void Bundles(string root)
    {
        int files = 0, withShader = 0, shaders = 0;
        var byVer = new SortedDictionary<string, (int files, int shaders)>();
        foreach (var (b, n, sf) in Program.BundleSFiles(root))
        {
            files++;
            int s = sf.Objects.Count(o => sf.ClassOf(o) == Program.ShaderClass);
            var cur = byVer.TryGetValue(sf.UnityVersion, out var x) ? x : (0, 0);
            byVer[sf.UnityVersion] = (cur.Item1 + 1, cur.Item2 + s);
            if (s == 0) continue;
            withShader++; shaders += s;
            Console.WriteLine($"{Program.Rel(root, b)}  {n.Path}  sfver={sf.Version} unity={sf.UnityVersion} platform={sf.Platform} " +
                              $"typetrees={sf.TypeTrees} objects={sf.Objects.Count} shaders={s} externals=[{string.Join(", ", sf.Externals.Select(e => e.Path))}]");
        }
        Console.WriteLine($"\nserialized files in bundles: {files}; carrying Shader objects: {withShader}; Shader objects: {shaders}");
        foreach (var kv in byVer) Console.WriteLine($"  {kv.Key,-14} files={kv.Value.files,-4} shaders={kv.Value.shaders}");
    }

    public static void Tree(string root, string bundleSuffix, int cls, int depth)
    {
        foreach (var (b, n, sf) in Program.BundleSFiles(root, bundleSuffix))
        {
            var t = sf.Types.FirstOrDefault(t => t.ClassId == cls);
            if (t?.Root == null) { Console.WriteLine("class not present / no type tree"); return; }
            Console.WriteLine($"{Program.Rel(root, b)} {n.Path} unity={sf.UnityVersion} sfver={sf.Version} hash={Convert.ToHexString(t.OldTypeHash)}");
            Console.Write(SFileReader.Dump(t.Root, 0, depth));
            return;
        }
    }

    // Self-test for the reader and writer: every object in every bundle must consume exactly its byteSize and
    // re-serialise to identical bytes.
    public static void RoundTrip(string root)
    {
        int total = 0, exact = 0, same = 0;
        var fails = new Dictionary<string, int>();
        foreach (var (b, n, sf) in Program.BundleSFiles(root))
        {
            if (!sf.TypeTrees) continue;
            foreach (var o in sf.Objects)
            {
                var t = sf.Types[o.TypeIndex];
                if (t.Root == null) continue;
                total++;
                string key = $"class {t.ClassId} ({t.Root.Type})";
                try
                {
                    var rd = new TT.Reader(sf.B, (int)(sf.DataOffset + o.Start));
                    var v = rd.Read(t.Root);
                    int used = rd.P - (int)(sf.DataOffset + o.Start);
                    if (used != o.Size) { fails[key + $" consumed {used}/{o.Size}"] = fails.GetValueOrDefault(key + $" consumed {used}/{o.Size}") + 1; continue; }
                    exact++;
                    var w = new TT.Writer(); w.Write(t.Root, v);
                    if (w.S.ToArray().AsSpan().SequenceEqual(sf.Bytes(o))) same++;
                    else fails[key + " rewrite differs"] = fails.GetValueOrDefault(key + " rewrite differs") + 1;
                }
                catch (Exception e) { fails[key + " " + e.Message] = fails.GetValueOrDefault(key + " " + e.Message) + 1; }
            }
        }
        Console.WriteLine($"objects with type trees: {total}; consumed exactly: {exact}; rewritten byte-identical: {same}");
        foreach (var kv in fails.OrderByDescending(x => x.Value).Take(40)) Console.WriteLine($"  x{kv.Value,-5} {kv.Key}");
    }

    public static (SFile sf, SType t, string bundle) ShaderType(string root, string? bundleSuffix)
    {
        foreach (var (b, n, sf) in Program.BundleSFiles(root, bundleSuffix))
        {
            var t = sf.Types.FirstOrDefault(t => t.ClassId == Program.ShaderClass && t.Root != null);
            if (t != null) return (sf, t, b);
        }
        throw new InvalidOperationException("no bundle carries a Shader type tree");
    }

    // §5 step 1: the tree is chosen by identity, not location -- the bundle Shader type entry whose layout hash equals
    // the player files' Shader type hash. Smallest bundles first, first match wins.
    public static (SFile sf, SType t, string bundle) ShaderTypeByHash(string root)
    {
        byte[]? want = null;
        foreach (var pf in Program.PlayerFiles(root))
        {
            var st = SFileReader.Read(File.ReadAllBytes(pf), Path.GetFileName(pf)).Types.FirstOrDefault(t => t.ClassId == Program.ShaderClass);
            if (st != null) { want = st.OldTypeHash; break; }
        }
        if (want == null) throw new InvalidOperationException("no player file carries a Shader type");
        foreach (var bf in Program.BundleFiles(root).OrderBy(f => new FileInfo(f).Length))
        {
            FsBundle fb;
            try { fb = UnityFS.Read(bf); } catch { continue; }
            foreach (var n in fb.Nodes)
            {
                if (n.Path.EndsWith(".resS") || n.Path.EndsWith(".resource")) continue;
                SFile sf;
                try { sf = SFileReader.Read(n.Data, n.Path); } catch { continue; }
                var t = sf.Types.FirstOrDefault(t => t.ClassId == Program.ShaderClass && t.Root != null && t.OldTypeHash.AsSpan().SequenceEqual(want));
                if (t != null && sf.Types.Any(x => x.ClassId == Program.AssetBundleClass && x.Root != null)) return (sf, t, bf);
            }
        }
        throw new InvalidOperationException($"no bundle carries a Shader type tree with hash {Convert.ToHexString(want)}");
    }

    public static string ShaderName(object? v) => (string)((SStruct)((SStruct)v!)["m_ParsedForm"]!)["m_Name"]!;

    // The oracle: a type tree from a bundle, applied to type-tree-less player-file objects, must consume every
    // object to exactly its declared byteSize. A wrong layout drifts and fails the size check (or throws) long
    // before it could land on the boundary by accident across 150 objects of 2.8 KB-430 KB each.
    public static void Oracle(string root, string? bundleSuffix)
    {
        var (tsf, t, tb) = ShaderType(root, bundleSuffix);
        Console.WriteLine($"Shader type tree from {Program.Rel(root, tb)} (unity {tsf.UnityVersion}, sfver {tsf.Version}), hash {Convert.ToHexString(t.OldTypeHash)}\n");
        int total = 0, exact = 0;
        var platforms = new Dictionary<string, int>();
        var pptrTypes = new Dictionary<string, int>();
        int nonMod = 0, baked = 0;
        foreach (var pf in Program.PlayerFiles(root))
        {
            var sf = SFileReader.Read(File.ReadAllBytes(pf), Path.GetFileName(pf));
            var shaders = sf.Objects.Where(o => sf.ClassOf(o) == Program.ShaderClass).ToList();
            if (shaders.Count == 0) continue;
            var st = sf.Types.First(x => x.ClassId == Program.ShaderClass);
            Console.WriteLine($"{sf.Name}: {shaders.Count} shaders, unity {sf.UnityVersion}, player type hash {Convert.ToHexString(st.OldTypeHash)} " +
                              $"{(st.OldTypeHash.AsSpan().SequenceEqual(t.OldTypeHash) ? "== bundle hash" : "!= bundle hash")}");
            foreach (var o in shaders)
            {
                total++;
                try
                {
                    var rd = new TT.Reader(sf.B, (int)(sf.DataOffset + o.Start));
                    var v = (SStruct)rd.Read(t.Root!)!;
                    int used = rd.P - (int)(sf.DataOffset + o.Start);
                    foreach (var pp in rd.PPtrs) pptrTypes[pp.type] = pptrTypes.GetValueOrDefault(pp.type) + 1;
                    if (((SMap)v["m_NonModifiableTextures"]!).Pairs.Count > 0) nonMod++;
                    if ((bool)v["m_ShaderIsBaked"]!) baked++;
                    var plats = string.Join("+", ((List<object?>)v["platforms"]!).Select(p => p!.ToString()));
                    platforms[plats] = platforms.GetValueOrDefault(plats) + 1;
                    int deps = ((List<object?>)v["m_Dependencies"]!).Count;
                    var subs = (List<object?>)((SStruct)v["m_ParsedForm"]!)["m_SubShaders"]!;
                    int passes = subs.Sum(s => ((List<object?>)((SStruct)s!)["m_Passes"]!).Count);
                    string ok = used == o.Size ? "exact" : $"CONSUMED {used}/{o.Size}";
                    if (used == o.Size) exact++;
                    Console.WriteLine($"   {o.PathId,6} {o.Size,8}  {ok,-6} plat={plats,-6} sub={subs.Count} passes={passes,-3} deps={deps}  {ShaderName(v)}");
                }
                catch (Exception e) { Console.WriteLine($"   {o.PathId,6} {o.Size,8}  THREW {e.Message}"); }
            }
        }
        Console.WriteLine($"\nplayer-file Shader objects: {total}; consumed exactly by the bundle type tree: {exact}");
        Console.WriteLine($"PPtr fields by declared type: {string.Join(", ", pptrTypes.Select(kv => $"{kv.Key} x{kv.Value}"))}");
        Console.WriteLine($"shaders with non-empty m_NonModifiableTextures: {nonMod}; with m_ShaderIsBaked=true: {baked}");
        foreach (var kv in platforms) Console.WriteLine($"  platforms [{kv.Key}] x{kv.Value}");
    }

    // Shaders inside one bundle, whatever the producing version: top-level fields and, for the pre-2017 layout
    // that stores ShaderLab text in m_Script, the declared name from that text.
    public static void BundleShaders(string root, string suffix)
    {
        foreach (var (b, n, sf) in Program.BundleSFiles(root, suffix))
        {
            var t = sf.Types.FirstOrDefault(t => t.ClassId == Program.ShaderClass);
            if (t?.Root == null) continue;
            Console.WriteLine($"{Program.Rel(root, b)} {n.Path} unity={sf.UnityVersion} sfver={sf.Version}");
            Console.WriteLine("  Shader fields: " + string.Join(", ", t.Root.Children.Select(c => $"{c.Type} {c.Name}")));
            int i = 0;
            foreach (var o in sf.Objects.Where(o => sf.ClassOf(o) == Program.ShaderClass))
            {
                var rd = new TT.Reader(sf.B, (int)(sf.DataOffset + o.Start));
                var v = (SStruct)rd.Read(t.Root)!;
                int used = rd.P - (int)(sf.DataOffset + o.Start);
                string name = v.Fields.Any(f => f.Name == "m_ParsedForm") ? ShaderName(v) : "";
                if (name == "" && v.Fields.Any(f => f.Name == "m_Script"))
                {
                    var txt = v["m_Script"] is string str ? str : Encoding.UTF8.GetString(((RawStr)v["m_Script"]!).B);
                    var m = System.Text.RegularExpressions.Regex.Match(txt, @"Shader\s+""([^""]+)""");
                    name = m.Success ? m.Groups[1].Value + "  (from m_Script text)" : "?";
                }
                Console.WriteLine($"  [{i++}] pathId={o.PathId} size={o.Size} consumed={(used == o.Size ? "exact" : used.ToString())}  {name}");
            }
        }
    }

    // One player-file shader in detail: subshaders, pass kinds, UsePass names, fallback, dependency targets.
    public static void Detail(string root, string nameRegex)
    {
        var (tsf, t, tb) = ShaderType(root, "KSPedia/squadcore.ksp");
        var rx = new System.Text.RegularExpressions.Regex(nameRegex);
        foreach (var pf in Program.PlayerFiles(root))
        {
            var sf = SFileReader.Read(File.ReadAllBytes(pf), Path.GetFileName(pf));
            foreach (var o in sf.Objects.Where(o => sf.ClassOf(o) == Program.ShaderClass))
            {
                var rd = new TT.Reader(sf.B, (int)(sf.DataOffset + o.Start));
                var v = (SStruct)rd.Read(t.Root!)!;
                var name = ShaderName(v);
                if (!rx.IsMatch(name)) continue;
                var pform = (SStruct)v["m_ParsedForm"]!;
                Console.WriteLine($"{sf.Name}:{o.PathId}  {name}");
                Console.WriteLine($"  fallback='{pform["m_FallbackName"]}'  customEditor='{pform["m_CustomEditorName"]}'  disableNoSubshadersMessage={pform["m_DisableNoSubshadersMessage"]}");
                int si = 0;
                foreach (SStruct sub in (List<object?>)pform["m_SubShaders"]!)
                {
                    var passes = (List<object?>)sub["m_Passes"]!;
                    Console.WriteLine($"  subshader {si++}: {passes.Count} passes, LOD {sub["m_LOD"]}");
                    foreach (SStruct ps in passes)
                    {
                        var state = (SStruct)ps["m_State"]!;
                        Console.WriteLine($"    type={ps["m_Type"]} name='{state["m_Name"]}' use='{ps["m_UseName"]}' textureName='{ps["m_TextureName"]}'");
                    }
                }
                foreach (SStruct d in (List<object?>)v["m_Dependencies"]!)
                {
                    int fid = (int)d["m_FileID"]!; long pid = (long)d["m_PathID"]!;
                    Console.WriteLine($"  dependency -> {(fid == 0 ? sf.Name : sf.Externals[fid - 1].Path)} #{pid}");
                }
            }
        }
    }

    // Observable property surface only (docs/27 section 2.2 / atmosphere work): m_ParsedForm.m_PropInfo for every
    // player-file shader whose name matches. Never touches compressedBlob.
    static string Fmt(object? x) => x switch
    {
        SStruct st => "{" + string.Join(" ", st.Fields.Select(f => f.Name + "=" + Fmt(f.Value))) + "}",
        List<object?> l => "[" + string.Join(",", l.Select(Fmt)) + "]",
        float f => f.ToString("R", System.Globalization.CultureInfo.InvariantCulture),
        _ => x?.ToString() ?? "null"
    };
    public static void Props(string root, string nameRegex)
    {
        var (tsf, t, tb) = ShaderType(root, "KSPedia/squadcore.ksp");
        var rx = new System.Text.RegularExpressions.Regex(nameRegex);
        foreach (var pf in Program.PlayerFiles(root))
        {
            var sf = SFileReader.Read(File.ReadAllBytes(pf), Path.GetFileName(pf));
            foreach (var o in sf.Objects.Where(o => sf.ClassOf(o) == Program.ShaderClass))
            {
                var rd = new TT.Reader(sf.B, (int)(sf.DataOffset + o.Start));
                var v = (SStruct)rd.Read(t.Root!)!;
                var name = ShaderName(v);
                if (!rx.IsMatch(name)) continue;
                var props = (List<object?>)((SStruct)((SStruct)v["m_ParsedForm"]!)["m_PropInfo"]!)["m_Props"]!;
                Console.WriteLine($"{sf.Name}:{o.PathId}  {name}  ({props.Count} properties)");
                foreach (SStruct p in props) Console.WriteLine("  " + Fmt(p));
            }
        }
    }
}
