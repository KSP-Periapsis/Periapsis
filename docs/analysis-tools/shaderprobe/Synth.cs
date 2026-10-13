// synth: build an AssetBundle, in memory, that carries the player files' Shader objects verbatim, so a
// Unity runtime can load them with the ordinary AssetBundle API. Nothing is written into the install; the
// output path is an argument and the result is a local cache derived from the user's own copy, not something
// to ship.
//
// Construction (doc 27 §5):
//   - SerializedFile v21, Unity version string and platform copied from the template bundle, type trees on;
//   - two type entries copied byte-for-byte from the template (Shader, AssetBundle);
//   - every selected Shader object's bytes copied verbatim, with each PPtr re-pointed: to the new pathID when
//     its target is another selected Shader, otherwise to null (0,0);
//   - one AssetBundle object: the template's own, re-read through its type tree, with preload table and
//     container rewritten to list the shaders;
//   - wrapped in a format-6 UnityFS container, one uncompressed block.
using System.Text;
using System.Text.RegularExpressions;

static class Synth
{
    sealed class Pick { public SFile F = null!; public SObject O = null!; public string Name = ""; public long NewId; public byte[] Bytes = null!; public List<(int fileIdAt, int pathIdAt)> PPtrs = new(); }

    public static void Run(string root, string outPath, string? templateSuffix, string? filter)
    {
        var rx = filter == null ? null : new Regex(filter);
        var (tsf, shaderType, tb) = templateSuffix == null ? Modes.ShaderTypeByHash(root) : Modes.ShaderType(root, templateSuffix);
        var abType = tsf.Types.First(t => t.ClassId == Program.AssetBundleClass);
        var abObj = tsf.Objects.First(o => tsf.ClassOf(o) == Program.AssetBundleClass);
        var ab = (SStruct)new TT.Reader(tsf.B, (int)(tsf.DataOffset + abObj.Start)).Read(abType.Root!)!;

        // 1. select and read every player-file Shader
        var picks = new List<Pick>();
        var files = Program.PlayerFiles(root).Select(p => SFileReader.Read(File.ReadAllBytes(p), Path.GetFileName(p))).ToList();
        long next = 2;
        foreach (var sf in files)
            foreach (var o in sf.Objects.Where(o => sf.ClassOf(o) == Program.ShaderClass))
            {
                int start = (int)(sf.DataOffset + o.Start);
                var rd = new TT.Reader(sf.B, start);
                var v = rd.Read(shaderType.Root!);
                if (rd.P - start != o.Size) throw new InvalidDataException($"{sf.Name}:{o.PathId} not consumed exactly");
                var name = Modes.ShaderName(v);
                if (rx != null && !rx.IsMatch(name)) continue;
                picks.Add(new Pick
                {
                    F = sf, O = o, Name = name, NewId = next++, Bytes = sf.Bytes(o).ToArray(),
                    PPtrs = rd.PPtrs.Select(p => (p.fileIdAt - start, p.pathIdAt - start)).ToList(),
                });
            }
        var byKey = picks.ToDictionary(p => (p.F.Name.ToLowerInvariant(), p.O.PathId));

        // 2. re-point PPtrs
        int kept = 0, nulled = 0, already = 0;
        var nulledTargets = new Dictionary<string, int>();
        foreach (var p in picks)
            foreach (var (fAt, pAt) in p.PPtrs)
            {
                int fid = BitConverter.ToInt32(p.Bytes, fAt);
                long pid = BitConverter.ToInt64(p.Bytes, pAt);
                if (fid == 0 && pid == 0) { already++; continue; }
                string target = fid == 0 ? p.F.Name : Path.GetFileName(p.F.Externals[fid - 1].Path);
                if (byKey.TryGetValue((target.ToLowerInvariant(), pid), out var t))
                {
                    BitConverter.TryWriteBytes(p.Bytes.AsSpan(fAt), 0);
                    BitConverter.TryWriteBytes(p.Bytes.AsSpan(pAt), t.NewId);
                    kept++;
                }
                else
                {
                    BitConverter.TryWriteBytes(p.Bytes.AsSpan(fAt), 0);
                    BitConverter.TryWriteBytes(p.Bytes.AsSpan(pAt), 0L);
                    nulled++;
                    nulledTargets[target] = nulledTargets.GetValueOrDefault(target) + 1;
                }
            }

        // 3. the AssetBundle object
        SStruct PPtr(long id) { var s = new SStruct(); s.Fields.Add(("m_FileID", 0)); s.Fields.Add(("m_PathID", id)); return s; }
        SStruct Info(int idx, int size, long id) { var s = new SStruct(); s.Fields.Add(("preloadIndex", idx)); s.Fields.Add(("preloadSize", size)); s.Fields.Add(("asset", PPtr(id))); return s; }
        string bundleName = "player_shaders";
        ab["m_Name"] = bundleName;
        ab["m_AssetBundleName"] = bundleName;
        ab["m_PreloadTable"] = picks.Select(p => (object?)PPtr(p.NewId)).ToList();
        var container = new SMap();
        for (int i = 0; i < picks.Count; i++) container.Pairs.Add(($"shaders/{picks[i].NewId}", Info(i, 1, picks[i].NewId)));
        ab["m_Container"] = container;
        ab["m_MainAsset"] = Info(0, 0, 0);
        ab["m_Dependencies"] = new List<object?>();
        var w = new TT.Writer(); w.Write(abType.Root!, ab);
        var abBytes = w.S.ToArray();

        // 4. the SerializedFile
        var objs = new List<(long id, int typeIdx, byte[] data)> { (1, 1, abBytes) };
        objs.AddRange(picks.Select(p => (p.NewId, 0, p.Bytes)));
        var meta = new MemoryStream();
        void B(byte[] x) => meta.Write(x);
        void Str(string s) { B(Encoding.UTF8.GetBytes(s)); meta.WriteByte(0); }
        void Align4() { while (meta.Length % 4 != 0) meta.WriteByte(0); }
        B(new byte[20]);                                   // header, patched below
        Str(tsf.UnityVersion);
        B(BitConverter.GetBytes(tsf.Platform));
        meta.WriteByte(1);                                 // type trees present
        B(BitConverter.GetBytes(2));
        B(shaderType.Raw); B(abType.Raw);
        B(BitConverter.GetBytes(objs.Count));
        long cursor = 0;
        var starts = new List<long>();
        foreach (var o in objs)
        {
            starts.Add(cursor);
            Align4();
            B(BitConverter.GetBytes(o.id)); B(BitConverter.GetBytes((uint)cursor)); B(BitConverter.GetBytes((uint)o.data.Length)); B(BitConverter.GetBytes(o.typeIdx));
            cursor = (cursor + o.data.Length + 7) & ~7L;
        }
        B(BitConverter.GetBytes(0));                       // script types
        B(BitConverter.GetBytes(0));                       // externals
        B(BitConverter.GetBytes(0));                       // ref types
        Str("");                                           // user information
        long metaEnd = meta.Length;
        long dataOffset = (metaEnd + 15) & ~15L;
        var file = new byte[dataOffset + cursor];
        meta.ToArray().CopyTo(file, 0);
        for (int i = 0; i < objs.Count; i++) objs[i].data.CopyTo(file, dataOffset + starts[i]);
        void BE32(int at, uint v) { file[at] = (byte)(v >> 24); file[at + 1] = (byte)(v >> 16); file[at + 2] = (byte)(v >> 8); file[at + 3] = (byte)v; }
        BE32(0, (uint)(metaEnd - 20)); BE32(4, (uint)file.Length); BE32(8, 21); BE32(12, (uint)dataOffset);
        file[16] = 0;                                      // little-endian

        // 5. self-check: our own reader must read it back with every object intact
        var check = SFileReader.Read(file, "check");
        if (check.Objects.Count != objs.Count) throw new InvalidOperationException("object count mismatch on read-back");
        foreach (var (o, i) in check.Objects.Select((o, i) => (o, i)))
        {
            var t = check.Types[o.TypeIndex];
            var rd = new TT.Reader(check.B, (int)(check.DataOffset + o.Start)); rd.Read(t.Root!);
            if (rd.P - (check.DataOffset + o.Start) != o.Size) throw new InvalidOperationException($"read-back of object {o.PathId} not exact");
        }

        string cab = "CAB-" + Convert.ToHexString(System.Security.Cryptography.MD5.HashData(Encoding.UTF8.GetBytes(bundleName))).ToLowerInvariant();
        var bundle = UnityFS.Write(tsf.UnityVersion, cab, file);
        File.WriteAllBytes(outPath, bundle);
        File.WriteAllLines(outPath + ".manifest.tsv",
            new[] { "container\tshader\tsource_file\tsource_path_id\tbytes" }
            .Concat(picks.Select(p => $"shaders/{p.NewId}\t{p.Name}\t{p.F.Name}\t{p.O.PathId}\t{p.O.Size}")));

        Console.WriteLine($"template: {Program.Rel(root, tb)} (unity {tsf.UnityVersion}, platform {tsf.Platform})");
        Console.WriteLine($"shaders packed: {picks.Count} from {picks.Select(p => p.F.Name).Distinct().Count()} player files; bundle {bundle.Length:N0} bytes -> {outPath}");
        Console.WriteLine($"PPtrs: {kept} re-pointed inside the bundle, {nulled} nulled, {already} already null");
        foreach (var kv in nulledTargets.OrderByDescending(x => x.Value)) Console.WriteLine($"   nulled -> {kv.Key} x{kv.Value}");
    }
}
