// Plan 2031 instruments: the serialized-file version census of every bundle node, and a raw extraction of one node
// for a hex dump. Both read every bundle under GameData; neither decodes objects.
static class Census
{
    public static void Versions(string root)
    {
        var byVer = new SortedDictionary<uint, int>();
        var byUnity = new SortedDictionary<string, int>();
        int nodes = 0;
        foreach (var bf in Program.BundleFiles(root))
        {
            FsBundle fb;
            try { fb = UnityFS.Read(bf); }
            catch (Exception e) { Console.WriteLine($"!! container {Program.Rel(root, bf)}: {e.Message}"); continue; }
            foreach (var n in fb.Nodes)
            {
                if (n.Path.EndsWith(".resS") || n.Path.EndsWith(".resource")) continue;
                nodes++;
                var d = n.Data;
                uint ver = d.Length >= 12 ? (uint)(d[8] << 24 | d[9] << 16 | d[10] << 8 | d[11]) : 0;
                string unity = "";
                for (int i = 20; i < d.Length && d[i] != 0 && i < 120; i++) unity += (char)d[i];
                byVer[ver] = byVer.GetValueOrDefault(ver) + 1;
                var key = $"{unity} sfver={ver}";
                byUnity[key] = byUnity.GetValueOrDefault(key) + 1;
                Console.WriteLine($"{ver}\t{unity}\t{d.Length}\t{Program.Rel(root, bf)}\t{n.Path}");
            }
        }
        Console.WriteLine($"\nserialized nodes: {nodes}");
        foreach (var kv in byVer) Console.WriteLine($"  sfver {kv.Key}: {kv.Value}");
        foreach (var kv in byUnity) Console.WriteLine($"  {kv.Key}: {kv.Value}");
    }

    // Plan 2031: the metadata of every serialized node, read by the probe reader; a node whose metadata does not end at
    // 20 + the header's metadata size is printed as a failure. Prints the type table and the object records of the version 15 nodes.
    public static void Meta(string root, string only)
    {
        int nodes = 0, bad = 0;
        foreach (var bf in Program.BundleFiles(root))
        {
            if (only != "-" && !bf.Replace('\\', '/').Contains(only)) continue;
            FsBundle fb;
            try { fb = UnityFS.Read(bf); }
            catch (Exception e) { Console.WriteLine($"!! container {Program.Rel(root, bf)}: {e.Message}"); continue; }
            foreach (var n in fb.Nodes)
            {
                if (n.Path.EndsWith(".resS") || n.Path.EndsWith(".resource")) continue;
                nodes++;
                SFile f;
                try { f = SFileReader.Read(n.Data, n.Path); }
                catch (Exception e) { bad++; Console.WriteLine($"!! {Program.Rel(root, bf)} {n.Path}: {e.Message}"); continue; }
                bool endOk = f.MetaEnd == 20 + f.MetadataSize;
                if (!endOk) bad++;
                Console.WriteLine($"{Program.Rel(root, bf)} sfver={f.Version} unity={f.UnityVersion} types={f.Types.Count} objects={f.Objects.Count} " +
                    $"metaEnd={f.MetaEnd} headerEnd={20 + f.MetadataSize} {(endOk ? "ok" : "MISMATCH")}");
                if (f.Version > 16 || only == "-") continue;
                for (int i = 0; i < f.Types.Count; i++)
                    Console.WriteLine($"  type[{i}] classId={f.Types[i].ClassId} stripped={f.Types[i].Stripped} scriptIdx={f.Types[i].ScriptTypeIndex} " +
                        $"scriptId={(f.Types[i].ScriptId != null ? "yes" : "no")} root={f.Types[i].Root?.Type} nodes={CountNodes(f.Types[i].Root)}");
                foreach (var o in f.Objects)
                    Console.WriteLine($"  obj path={o.PathId} start={o.Start} size={o.Size} typeId={o.TypeIndex} cls16={o.Cls16} script16={o.Script16} stripped8={o.Stripped8} type={(o.TypeIndex >= 0 && o.TypeIndex < f.Types.Count ? f.Types[o.TypeIndex].ClassId : -9)}");
            }
        }
        Console.WriteLine($"\nserialized nodes {nodes}; metadata mismatches or read failures {bad}");
    }

    static int CountNodes(TTNode? n) => n == null ? 0 : 1 + n.Children.Sum(CountNodes);

    public static void Extract(string root, string suffix, string outDir)
    {
        Directory.CreateDirectory(outDir);
        foreach (var bf in Program.BundleFiles(root))
        {
            if (!bf.Replace('\\', '/').EndsWith(suffix)) continue;
            var fb = UnityFS.Read(bf);
            foreach (var n in fb.Nodes)
            {
                if (n.Path.EndsWith(".resS") || n.Path.EndsWith(".resource")) continue;
                var p = Path.Combine(outDir, Path.GetFileName(bf) + "." + n.Path.Replace('/', '_'));
                File.WriteAllBytes(p, n.Data);
                Console.WriteLine($"{p} {n.Data.Length}");
            }
        }
    }
}
