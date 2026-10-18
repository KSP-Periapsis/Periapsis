// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Security.Cryptography;
using System.Text;

namespace Periapsis.Data.Shaders;

/// <summary>
/// One packed shader: its container key, declared name, and where it lives in the install (player file name and path id),
/// which is what a material's shader reference resolves to (plan 218).
/// </summary>
public sealed record ShaderIndexEntry(string Key, string Name, string SourceFile, long SourcePathId);

/// <summary>What one bundle build did (docs/27 §5), for logs, the harness and tests.</summary>
public sealed class ShaderBundleBuildResult
{
    public byte[] Bundle { get; internal set; } = Array.Empty<byte>();
    public int ShaderCount { get; internal set; }
    public int SourceFileCount { get; internal set; }
    public int PPtrsRepointed { get; internal set; }
    public int PPtrsNulled { get; internal set; }
    public int PPtrsAlreadyNull { get; internal set; }
    /// <summary>The bundle the Shader and AssetBundle type trees were taken from.</summary>
    public string TemplatePath { get; internal set; } = "";
    public string UnityVersion { get; internal set; } = "";
    /// <summary>The player files' Shader layout hash, upper-case hex.</summary>
    public string ShaderTypeHash { get; internal set; } = "";
    public IReadOnlyList<string> ShaderNames { get; internal set; } = Array.Empty<string>();
    /// <summary>Container key, shader name and source (file, path id) of every packed shader, in bundle order.</summary>
    public IReadOnlyList<ShaderIndexEntry> Index { get; internal set; } = Array.Empty<ShaderIndexEntry>();
    /// <summary>Wall time per stage, ms: string table + identity, template search, shader read, write.</summary>
    public long PrepareMilliseconds { get; internal set; }
    public long TemplateMilliseconds { get; internal set; }
    public long ReadMilliseconds { get; internal set; }
    public long WriteMilliseconds { get; internal set; }
}

/// <summary>
/// Builds, in memory, an AssetBundle carrying the player files' Shader objects verbatim, so the engine can load them
/// with its ordinary AssetBundle API: docs/27 §5 steps 1–7, exactly. Every compiled program is copied as opaque bytes
/// and never interpreted (docs/27 §7). Only the player-file shaders are packed, never the bundled core copies (§2.2).
/// Plan 216, ported from <c>analysis-tools/shaderprobe synth</c>.
/// </summary>
public static class ShaderBundleBuilder
{
    public const int ShaderClassId = 48;
    public const int AssetBundleClassId = 142;

    /// <summary>Project-chosen names (docs/27 §7: no marks). The CAB name derives from <see cref="BundleName"/>.</summary>
    public const string BundleName = "periapsis_part_shaders";

    /// <summary>
    /// The player files' Shader layout hash (upper-case hex) and the player files that carry Shader objects, read from
    /// metadata alone. Throws when the install has no player data folder or no Shader type.
    /// </summary>
    public static (string Hash, IReadOnlyList<string> ShaderFiles, string UnityVersion) ReadPlayerShaderIdentity(string installRoot)
    {
        var data = InstallLayout.PlayerDataDirectory(installRoot)
            ?? throw new InvalidDataException("no player data folder in the install");
        string? hash = null;
        var unityVersion = "";
        var files = new List<string>();
        foreach (var pf in InstallLayout.PlayerFiles(data))
        {
            var sf = SerializedFileReader.ReadMetadata(pf, CommonStringTable.Empty);
            var st = sf.Types.FirstOrDefault(t => t.ClassId == ShaderClassId);
            if (st == null || !sf.Objects.Any(o => sf.ClassOf(o) == ShaderClassId)) continue;
            var h = Hex(st.OldTypeHash);
            if (hash == null)
            {
                hash = h;
                unityVersion = sf.UnityVersion;
            }
            else if (hash != h) throw new InvalidDataException($"player files disagree on the Shader layout ({hash} vs {h})");
            files.Add(pf);
        }
        if (hash == null) throw new InvalidDataException("no player file carries a Shader object");
        return (hash, files, unityVersion);
    }

    /// <summary>
    /// Every player-file Shader object read through its type tree (docs/27 §3.5): the declared name, the file and path id it lives at, and the whole <c>m_ParsedForm</c>
    /// (properties, sub-shaders, passes, render state). The compiled programs stay opaque. Read-only; builds nothing (plan 354: the draw rules read blend state from here).
    /// </summary>
    public static IReadOnlyList<(string Name, string File, long PathId, TypeTreeStruct Parsed)> ReadParsedShaders(string installRoot)
    {
        var common = InstallLayout.LoadCommonStrings(installRoot)
            ?? throw new InvalidDataException("shared type-tree string table not found in the engine binary");
        var (hash, shaderFiles, playerVersion) = ReadPlayerShaderIdentity(installRoot);
        var want = FromHex(hash);
        var (template, _) = FindTemplate(installRoot, want, playerVersion, common)
            ?? throw new InvalidDataException($"no bundle carries a Shader type tree with layout {hash}");
        var shaderType = template.Types.First(t => t.ClassId == ShaderClassId && t.Root != null && t.OldTypeHash.AsSpan().SequenceEqual(want));
        var result = new List<(string, string, long, TypeTreeStruct)>();
        foreach (var path in shaderFiles)
        {
            var sf = SerializedFileReader.ReadMetadata(path, CommonStringTable.Empty);
            using var fs = File.OpenRead(path);
            foreach (var o in sf.Objects.Where(o => sf.ClassOf(o) == ShaderClassId))
            {
                var bytes = new byte[o.Size];
                fs.Position = sf.DataOffset + o.Start;
                ReadExactly(fs, bytes);
                var rd = new TypeTree.Reader(bytes, 0, bytes.Length);
                var v = (TypeTreeStruct)rd.Read(shaderType.Root!)!;
                if (rd.Consumed != o.Size)
                    throw new InvalidDataException($"{sf.Name}#{o.PathId}: Shader consumed {rd.Consumed} of {o.Size} bytes");
                result.Add((ShaderName(v), Path.GetFileName(path), o.PathId, (TypeTreeStruct)v["m_ParsedForm"]!));
            }
        }
        return result;
    }

    public static ShaderBundleBuildResult Build(string installRoot)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var common = InstallLayout.LoadCommonStrings(installRoot)
            ?? throw new InvalidDataException("shared type-tree string table not found in the engine binary");
        var (hash, shaderFiles, playerVersion) = ReadPlayerShaderIdentity(installRoot);
        var want = FromHex(hash);

        var prepareMs = sw.ElapsedMilliseconds;

        // Step 1: the tree, chosen by identity (hash + an AssetBundle tree), smallest bundle first.
        var (template, templatePath) = FindTemplate(installRoot, want, playerVersion, common)
            ?? throw new InvalidDataException($"no bundle carries a Shader type tree with layout {hash}; refusing to copy blind");
        var shaderType = template.Types.First(t => t.ClassId == ShaderClassId && t.Root != null && t.OldTypeHash.AsSpan().SequenceEqual(want));
        var abType = template.Types.First(t => t.ClassId == AssetBundleClassId && t.Root != null);
        var abObj = template.Objects.First(o => template.ClassOf(o) == AssetBundleClassId);
        var abReader = new TypeTree.Reader(template.Bytes, template.ObjectStart(abObj), template.ObjectStart(abObj) + (int)abObj.Size);
        var ab = (TypeTreeStruct)abReader.Read(abType.Root!)!;
        if (abReader.Consumed != abObj.Size) throw new InvalidDataException("template AssetBundle object not consumed exactly");

        var templateMs = sw.ElapsedMilliseconds;

        // Step 2: read every player-file Shader; refuse any object not consumed exactly.
        var picks = new List<Pick>();
        long nextId = 2;
        foreach (var path in shaderFiles)
        {
            var sf = SerializedFileReader.ReadMetadata(path, CommonStringTable.Empty);
            using var fs = File.OpenRead(path);
            foreach (var o in sf.Objects.Where(o => sf.ClassOf(o) == ShaderClassId))
            {
                var bytes = new byte[o.Size];
                fs.Position = sf.DataOffset + o.Start;
                ReadExactly(fs, bytes);
                var rd = new TypeTree.Reader(bytes, 0, bytes.Length) { MaxValueDepth = 2 };
                var v = rd.Read(shaderType.Root!);
                if (rd.Consumed != o.Size)
                    throw new InvalidDataException($"{sf.Name}#{o.PathId}: Shader consumed {rd.Consumed} of {o.Size} bytes");
                picks.Add(new Pick(sf, o, ShaderName(v), nextId++, bytes, rd.PPtrs));
            }
        }

        var readMs = sw.ElapsedMilliseconds;

        // Step 3 selects all. Step 4: new path IDs and every PPtr re-pointed or nulled.
        var byKey = new Dictionary<(string, long), Pick>();
        foreach (var p in picks) byKey[(p.File.Name.ToLowerInvariant(), p.Object.PathId)] = p;
        int kept = 0, nulled = 0, already = 0;
        foreach (var p in picks)
        {
            foreach (var at in p.PPtrs)
            {
                var fid = BitConverter.ToInt32(p.Bytes, at.FileIdAt);
                var pid = BitConverter.ToInt64(p.Bytes, at.PathIdAt);
                if (fid == 0 && pid == 0) { already++; continue; }
                string target;
                if (fid == 0) target = p.File.Name;
                else if (fid - 1 < p.File.Externals.Count) target = Path.GetFileName(p.File.Externals[fid - 1].Path);
                else target = "";
                long newId = 0;
                if (byKey.TryGetValue((target.ToLowerInvariant(), pid), out var t)) { newId = t.NewId; kept++; }
                else nulled++;
                WriteInt32(p.Bytes, at.FileIdAt, 0);
                WriteInt64(p.Bytes, at.PathIdAt, newId);
            }
        }

        // Step 5: the AssetBundle object, through its own tree.
        ab["m_Name"] = BundleName;
        ab["m_AssetBundleName"] = BundleName;
        ab["m_PreloadTable"] = picks.Select(p => (object?)PPtr(p.NewId)).ToList();
        var container = new TypeTreeMap();
        for (var i = 0; i < picks.Count; i++)
            container.Pairs.Add(new KeyValuePair<object?, object?>(ContainerKey(picks[i].NewId), AssetInfo(i, 1, picks[i].NewId)));
        ab["m_Container"] = container;
        ab["m_MainAsset"] = AssetInfo(0, 0, 0);
        ab["m_Dependencies"] = new List<object?>();
        var w = new TypeTree.Writer();
        w.Write(abType.Root!, ab);
        var abBytes = w.ToArray();

        // Step 6: the SerializedFile.
        var objects = new List<(long Id, int TypeIndex, byte[] Data)> { (1, 1, abBytes) };
        objects.AddRange(picks.Select(p => (p.NewId, 0, p.Bytes)));
        var file = WriteSerializedFile(template.UnityVersion, template.TargetPlatform, shaderType.Raw, abType.Raw, objects);
        SelfCheck(file, objects.Count, common);

        // Step 7: UnityFS wrap. The CAB name must not collide with any other loaded bundle.
        var cab = "CAB-" + Hex(Md5(Encoding.UTF8.GetBytes(BundleName))).ToLowerInvariant();
        var bundle = UnityFs.Write(template.UnityVersion, cab, file);
        return new ShaderBundleBuildResult
        {
            Bundle = bundle,
            PrepareMilliseconds = prepareMs,
            TemplateMilliseconds = templateMs - prepareMs,
            ReadMilliseconds = readMs - templateMs,
            WriteMilliseconds = sw.ElapsedMilliseconds - readMs,
            ShaderCount = picks.Count,
            SourceFileCount = picks.Select(p => p.File.Name).Distinct().Count(),
            PPtrsRepointed = kept,
            PPtrsNulled = nulled,
            PPtrsAlreadyNull = already,
            TemplatePath = templatePath,
            UnityVersion = template.UnityVersion,
            ShaderTypeHash = hash,
            ShaderNames = picks.Select(p => p.Name).ToList(),
            Index = picks.Select(p => new ShaderIndexEntry(ContainerKey(p.NewId), p.Name, p.File.Name, p.Object.PathId)).ToList(),
        };
    }

    /// <summary>The project-chosen container key of a packed shader (the asset name the engine loads it by).</summary>
    public static string ContainerKey(long pathId) => "shaders/" + pathId;

    private static (SerializedFile File, string Path)? FindTemplate(string installRoot, byte[] want, string playerVersion, CommonStringTable common)
    {
        foreach (var bf in InstallLayout.BundleCandidatesSmallestFirst(installRoot))
        {
            // Pre-filter only: a bundle from another engine version cannot carry the player's layout, and skipping it
            // avoids decompressing it. The layout hash below is still what selects the template.
            if (UnityFs.ReadHeaderUnityVersion(bf) != playerVersion) continue;
            UnityFsBundle fb;
            try { fb = UnityFs.Read(bf); }
            catch (Exception e) when (e is InvalidDataException || e is IndexOutOfRangeException || e is ArgumentException) { continue; }
            foreach (var n in fb.Nodes)
            {
                if (n.Path.EndsWith(".resS", StringComparison.Ordinal) || n.Path.EndsWith(".resource", StringComparison.Ordinal)) continue;
                SerializedFile sf;
                try { sf = SerializedFileReader.Read(n.Data, n.Path, common); }
                catch (Exception e) when (e is InvalidDataException || e is NotSupportedException || e is IndexOutOfRangeException || e is ArgumentException) { continue; }
                var hasShader = sf.Types.Any(t => t.ClassId == ShaderClassId && t.Root != null && t.OldTypeHash.AsSpan().SequenceEqual(want));
                var hasBundle = sf.Types.Any(t => t.ClassId == AssetBundleClassId && t.Root != null)
                    && sf.Objects.Any(o => sf.ClassOf(o) == AssetBundleClassId);
                if (hasShader && hasBundle) return (sf, bf);
            }
        }
        return null;
    }

    /// <summary>The shader's declared name, <c>m_ParsedForm.m_Name</c> (docs/27 §3.5; the object-level name is empty).</summary>
    private static string ShaderName(object? v) =>
        (string)((TypeTreeStruct)((TypeTreeStruct)v!)["m_ParsedForm"]!)["m_Name"]!;

    private static byte[] WriteSerializedFile(string unityVersion, int platform, byte[] shaderTypeRaw, byte[] bundleTypeRaw,
        List<(long Id, int TypeIndex, byte[] Data)> objects)
    {
        var meta = new MemoryStream();
        void B(byte[] x) => meta.Write(x, 0, x.Length);
        void Str(string s) { B(Encoding.UTF8.GetBytes(s)); meta.WriteByte(0); }
        void Align4() { while (meta.Length % 4 != 0) meta.WriteByte(0); }

        B(new byte[20]); // header, patched below
        Str(unityVersion);
        B(BitConverter.GetBytes(platform));
        meta.WriteByte(1); // type trees present
        B(BitConverter.GetBytes(2));
        B(shaderTypeRaw);
        B(bundleTypeRaw);
        B(BitConverter.GetBytes(objects.Count));
        long cursor = 0;
        var starts = new List<long>(objects.Count);
        foreach (var o in objects)
        {
            starts.Add(cursor);
            Align4();
            B(BitConverter.GetBytes(o.Id));
            B(BitConverter.GetBytes((uint)cursor));
            B(BitConverter.GetBytes((uint)o.Data.Length));
            B(BitConverter.GetBytes(o.TypeIndex));
            cursor = (cursor + o.Data.Length + 7) & ~7L;
        }
        B(BitConverter.GetBytes(0)); // script types
        B(BitConverter.GetBytes(0)); // externals
        B(BitConverter.GetBytes(0)); // reference types
        Str("");                     // user information
        var metaEnd = meta.Length;
        var dataOffset = (metaEnd + 15) & ~15L;
        var file = new byte[checked(dataOffset + cursor)];
        var metaBytes = meta.ToArray();
        Buffer.BlockCopy(metaBytes, 0, file, 0, metaBytes.Length);
        for (var i = 0; i < objects.Count; i++)
            Buffer.BlockCopy(objects[i].Data, 0, file, (int)(dataOffset + starts[i]), objects[i].Data.Length);
        WriteBigEndian32(file, 0, (uint)(metaEnd - 20));
        WriteBigEndian32(file, 4, (uint)file.Length);
        WriteBigEndian32(file, 8, 21);
        WriteBigEndian32(file, 12, (uint)dataOffset);
        file[16] = 0; // little-endian
        return file;
    }

    /// <summary>Our own reader must read the result back with every object consumed exactly.</summary>
    private static void SelfCheck(byte[] file, int expectedObjects, CommonStringTable common)
    {
        var check = SerializedFileReader.Read(file, "self-check", common);
        if (check.Objects.Count != expectedObjects) throw new InvalidOperationException("object count mismatch on read-back");
        foreach (var o in check.Objects)
        {
            var t = check.Types[o.TypeIndex];
            var start = check.ObjectStart(o);
            var rd = new TypeTree.Reader(check.Bytes, start, start + (int)o.Size) { MaxValueDepth = 0 };
            rd.Read(t.Root!);
            if (rd.Consumed != o.Size) throw new InvalidOperationException($"read-back of object {o.PathId} not exact");
        }
    }

    private static TypeTreeStruct PPtr(long id)
    {
        var s = new TypeTreeStruct();
        s.Add("m_FileID", 0);
        s.Add("m_PathID", id);
        return s;
    }

    private static TypeTreeStruct AssetInfo(int index, int size, long id)
    {
        var s = new TypeTreeStruct();
        s.Add("preloadIndex", index);
        s.Add("preloadSize", size);
        s.Add("asset", PPtr(id));
        return s;
    }

    private static void WriteInt32(byte[] b, int at, int v)
    {
        b[at] = (byte)v; b[at + 1] = (byte)(v >> 8); b[at + 2] = (byte)(v >> 16); b[at + 3] = (byte)(v >> 24);
    }

    private static void WriteInt64(byte[] b, int at, long v)
    {
        for (var i = 0; i < 8; i++) b[at + i] = (byte)(v >> (8 * i));
    }

    private static void WriteBigEndian32(byte[] b, int at, uint v)
    {
        b[at] = (byte)(v >> 24); b[at + 1] = (byte)(v >> 16); b[at + 2] = (byte)(v >> 8); b[at + 3] = (byte)v;
    }

    private static void ReadExactly(Stream s, byte[] buf)
    {
        var got = 0;
        while (got < buf.Length)
        {
            var n = s.Read(buf, got, buf.Length - got);
            if (n <= 0) throw new EndOfStreamException();
            got += n;
        }
    }

    private static byte[] Md5(byte[] b)
    {
        using var md5 = MD5.Create();
        return md5.ComputeHash(b);
    }

    internal static string Hex(byte[] b)
    {
        var sb = new StringBuilder(b.Length * 2);
        foreach (var x in b) sb.Append(x.ToString("X2"));
        return sb.ToString();
    }

    private static byte[] FromHex(string s)
    {
        var r = new byte[s.Length / 2];
        for (var i = 0; i < r.Length; i++) r[i] = Convert.ToByte(s.Substring(2 * i, 2), 16);
        return r;
    }

    private sealed class Pick
    {
        public Pick(SerializedFile file, SerializedObjectInfo obj, string name, long newId, byte[] bytes, List<PPtrLocation> pptrs)
        {
            File = file;
            Object = obj;
            Name = name;
            NewId = newId;
            Bytes = bytes;
            PPtrs = pptrs;
        }

        public SerializedFile File { get; }
        public SerializedObjectInfo Object { get; }
        public string Name { get; }
        public long NewId { get; }
        public byte[] Bytes { get; }
        public List<PPtrLocation> PPtrs { get; }
    }
}
