// Material field layout for Unity 2019.4.18f1, SerializedFile version 21 (this corpus, doc 14 SS3).
// Layout sourced from AssetRipper/TypeTreeDumps, exact version match -- public Unity engine layout
// (Material : NamedObject), same provenance category as Texture2D/GameObject (doc14 SS7.3/SS7.5).
// Only reads m_Name + m_Shader; m_SavedProperties (texture/float/colour property maps) is not decoded here.
class MaterialInfo
{
    public string Name = "";
    public ComponentRef Shader = new();
    public string? Error;
}

static class MaterialParser
{
    static void Align(LE r) { int rem = r.P % 4; if (rem != 0) r.P += 4 - rem; }

    static string? ReadAlignedString(LE r, int limit)
    {
        if (!r.Can(4)) return null;
        int len = r.I32();
        if (len < 0 || len > 1024 || r.P + len > limit) return null;
        var s = System.Text.Encoding.ASCII.GetString(r.B, r.P, len);
        r.P += len;
        Align(r);
        return s;
    }

    public static MaterialInfo Parse(byte[] b, long objStart, long objEnd)
    {
        var m = new MaterialInfo();
        try
        {
            var r = new LE(b, (int)objStart);
            var name = ReadAlignedString(r, (int)objEnd);
            if (name == null) { m.Error = "name"; return m; }
            m.Name = name;
            if (!r.Can(12)) { m.Error = "shader"; return m; }
            m.Shader = new ComponentRef { FileId = r.I32(), PathId = r.I64() };
        }
        catch (System.Exception ex) { m.Error = ex.GetType().Name; }
        return m;
    }
}

static class MaterialMode
{
    // Resolve m_Name + m_Shader.m_Name for a set of Material pathIds in a given file.
    public static void ResolveShaders(string[] files, HashSet<long> pathIds)
    {
        foreach (var f in files)
        {
            var b = File.ReadAllBytes(f);
            var pf = SerializedFileParser.Parse(b);
            if (pf.Error != null) continue;
            var byPathId = pf.Objects.ToDictionary(o => o.PathId);
            foreach (var o in pf.Objects)
            {
                if (!pathIds.Contains(o.PathId)) continue;
                if (o.TypeId < 0 || o.TypeId >= pf.Types.Count || pf.Types[o.TypeId].ClassId != 21) continue;
                long objStart = pf.H.DataOffset + o.ByteOffset;
                var m = MaterialParser.Parse(b, objStart, objStart + o.ByteSize);
                if (m.Error != null) { Console.WriteLine($"{Path.GetFileName(f)}: pathId={o.PathId} ERROR={m.Error}"); continue; }
                string shaderName = "?";
                if (m.Shader.FileId == 0 && byPathId.TryGetValue(m.Shader.PathId, out var shaderObj) &&
                    shaderObj.TypeId >= 0 && shaderObj.TypeId < pf.Types.Count && pf.Types[shaderObj.TypeId].ClassId == 48)
                {
                    long ss = pf.H.DataOffset + shaderObj.ByteOffset;
                    var r2 = new LE(b, (int)ss);
                    int len = r2.I32();
                    shaderName = (len >= 0 && len <= 1024) ? System.Text.Encoding.ASCII.GetString(b, r2.P, len) : "?";
                }
                else if (m.Shader.FileId != 0)
                {
                    shaderName = $"<external fileId={m.Shader.FileId} pathId={m.Shader.PathId}>";
                }
                Console.WriteLine($"{Path.GetFileName(f)}: Material pathId={o.PathId} name=\"{m.Name}\" -> shader=\"{shaderName}\"");
            }
        }
    }

    public static void HexAt(string[] files, string fileFilter, long pathId, int len)
    {
        foreach (var f in files)
        {
            if (!Path.GetFileName(f).Equals(fileFilter, StringComparison.OrdinalIgnoreCase)) continue;
            var b = File.ReadAllBytes(f);
            var pf = SerializedFileParser.Parse(b);
            if (pf.Error != null) { Console.WriteLine($"parse error: {pf.Error}"); return; }
            var obj = pf.Objects.FirstOrDefault(o => o.PathId == pathId);
            if (obj == null) { Console.WriteLine("pathId not found"); return; }
            long abs = pf.H.DataOffset + obj.ByteOffset;
            Console.WriteLine($"dataOffset={pf.H.DataOffset} byteOffset={obj.ByteOffset} abs={abs} byteSize={obj.ByteSize}");
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < len; i++) sb.Append(b[(int)abs + i].ToString("X2")).Append(' ');
            Console.WriteLine(sb.ToString());
            Console.WriteLine("as int32 LE first 4 bytes: " + BitConverter.ToInt32(b, (int)abs));
        }
    }

    // One-shot, unambiguous chain: for every owner of the given "scaled space carrier" scriptId (the
    // constant scriptId on every body's m_Layer==10 GameObject), find its own GameObject's MeshRenderer,
    // scan that MeshRenderer for a Material reference (any offset, not a fixed assumed one), then scan that
    // Material for a Texture2D reference -- printing the owner name at every hop so there is no manual
    // cross-referencing between separate command outputs to get wrong.
    public static void ResolveScaledSpaceChain(string[] files, string carrierScriptIdHex)
    {
        var target = Convert.FromHexString(carrierScriptIdHex);
        foreach (var f in files)
        {
            var b = File.ReadAllBytes(f);
            var pf = SerializedFileParser.Parse(b);
            if (pf.Error != null) continue;
            var byPathId = pf.Objects.ToDictionary(o => o.PathId);

            // pathId -> (name, components) for every GameObject in this file.
            var goByPathId = new Dictionary<long, (string name, List<ComponentRef> components)>();
            foreach (var o in pf.Objects)
            {
                if (o.TypeId < 0 || o.TypeId >= pf.Types.Count || pf.Types[o.TypeId].ClassId != 1) continue;
                long gs = pf.H.DataOffset + o.ByteOffset;
                var g = GameObjectParser.Parse(b, gs, gs + o.ByteSize);
                if (g.Error != null) continue;
                goByPathId[o.PathId] = (g.Name, g.Components);
            }

            foreach (var o in pf.Objects)
            {
                if (o.TypeId < 0 || o.TypeId >= pf.Types.Count) continue;
                var te = pf.Types[o.TypeId];
                if (te.ClassId != 114 || te.ScriptId == null || !te.ScriptId.AsSpan().SequenceEqual(target)) continue;
                long ms = pf.H.DataOffset + o.ByteOffset;
                var mb = MonoBehaviourBaseParser.Parse(b, ms, ms + o.ByteSize);
                if (mb.Error != null || mb.GameObject.FileId != 0) continue;
                if (!goByPathId.TryGetValue(mb.GameObject.PathId, out var owner)) continue;

                var meshRendererPathId = owner.components.FirstOrDefault(c =>
                    c.FileId == 0 && byPathId.TryGetValue(c.PathId, out var co) &&
                    co.TypeId >= 0 && co.TypeId < pf.Types.Count && pf.Types[co.TypeId].ClassId == 23);
                if (meshRendererPathId == null) { Console.WriteLine($"{owner.name}: no MeshRenderer found"); continue; }

                // Scan the MeshRenderer's own bytes for ANY Material reference, at any offset -- report
                // external (fileId!=0) references too, rather than silently skipping them.
                var mrObj = byPathId[meshRendererPathId.PathId];
                long mrStart = pf.H.DataOffset + mrObj.ByteOffset;
                long? materialPathId = null;
                var externalRefs = new List<(int offset, int fileId, long pathId)>();
                for (int off = 0; off + 12 <= mrObj.ByteSize; off += 4)
                {
                    int abs = (int)mrStart + off;
                    int fileId = BitConverter.ToInt32(b, abs);
                    long pid = BitConverter.ToInt64(b, abs + 4);
                    if (fileId != 0)
                    {
                        if (pid > 0 && pid < 100_000_000) externalRefs.Add((off, fileId, pid));
                        continue;
                    }
                    if (byPathId.TryGetValue(pid, out var refObj) && refObj.TypeId >= 0 &&
                        refObj.TypeId < pf.Types.Count && pf.Types[refObj.TypeId].ClassId == 21)
                    { materialPathId = pid; break; }
                }
                if (materialPathId == null)
                {
                    var extDesc = externalRefs.Count > 0
                        ? string.Join(", ", externalRefs.Select(e => $"@{e.offset}: externalFileId={e.fileId} pathId={e.pathId}"))
                        : "none";
                    Console.WriteLine($"{owner.name}: MeshRenderer pathId={meshRendererPathId.PathId} -> no internal Material reference; external candidates: {extDesc}");
                    continue;
                }

                var matObj = byPathId[materialPathId.Value];
                long matStart = pf.H.DataOffset + matObj.ByteOffset;
                var mat = MaterialParser.Parse(b, matStart, matStart + matObj.ByteSize);
                string matName = mat.Error == null ? mat.Name : $"<parse error: {mat.Error}>";

                // Scan the Material's own bytes for a Texture2D reference.
                var texNames = new List<string>();
                for (int off = 0; off + 12 <= matObj.ByteSize; off += 4)
                {
                    int abs = (int)matStart + off;
                    int fileId = BitConverter.ToInt32(b, abs);
                    if (fileId != 0) continue;
                    long pid = BitConverter.ToInt64(b, abs + 4);
                    if (!byPathId.TryGetValue(pid, out var refObj) || refObj.TypeId < 0 ||
                        refObj.TypeId >= pf.Types.Count || pf.Types[refObj.TypeId].ClassId != 28) continue;
                    long ts = pf.H.DataOffset + refObj.ByteOffset;
                    var tex = Tex2DParser.Parse(b, ts, ts + refObj.ByteSize);
                    if (tex.Error == null) texNames.Add($"\"{tex.Name}\" {tex.Width}x{tex.Height}");
                }

                Console.WriteLine($"{owner.name}: MeshRenderer pathId={meshRendererPathId.PathId} -> Material pathId={materialPathId} name=\"{matName}\" -> Texture2D: {string.Join(", ", texNames)}");
            }
        }
    }

    public static void Debug(string[] files, int count)
    {
        int shown = 0;
        foreach (var f in files)
        {
            var b = File.ReadAllBytes(f);
            var pf = SerializedFileParser.Parse(b);
            if (pf.Error != null) continue;
            var byPathId = pf.Objects.ToDictionary(o => o.PathId);
            foreach (var o in pf.Objects)
            {
                if (o.TypeId < 0 || o.TypeId >= pf.Types.Count || pf.Types[o.TypeId].ClassId != 21) continue;
                long objStart = pf.H.DataOffset + o.ByteOffset;
                var m = MaterialParser.Parse(b, objStart, objStart + o.ByteSize);
                string resolvedInfo;
                if (m.Error != null) resolvedInfo = $"PARSE-ERROR={m.Error}";
                else if (m.Shader.FileId != 0) resolvedInfo = $"externalFileId={m.Shader.FileId}";
                else if (!byPathId.TryGetValue(m.Shader.PathId, out var shaderObj)) resolvedInfo = $"pathId={m.Shader.PathId} NOT FOUND in file";
                else
                {
                    int cid = (shaderObj.TypeId >= 0 && shaderObj.TypeId < pf.Types.Count) ? pf.Types[shaderObj.TypeId].ClassId : -1;
                    resolvedInfo = $"pathId={m.Shader.PathId} resolvedClassId={cid}";
                }
                Console.WriteLine($"{Path.GetFileName(f)}: Material pathId={o.PathId} byteSize={o.ByteSize} name=\"{m.Name}\" shaderPPtr=({m.Shader.FileId},{m.Shader.PathId}) {resolvedInfo}");
                shown++;
                if (shown >= count) return;
            }
        }
    }

    // Corpus-wide tally of every distinct shader name in use, with reference counts.
    public static void TallyShaders(string[] files)
    {
        var tally = new Dictionary<string, int>();
        foreach (var f in files)
        {
            var b = File.ReadAllBytes(f);
            var pf = SerializedFileParser.Parse(b);
            if (pf.Error != null) continue;
            var byPathId = pf.Objects.ToDictionary(o => o.PathId);
            foreach (var o in pf.Objects)
            {
                if (o.TypeId < 0 || o.TypeId >= pf.Types.Count || pf.Types[o.TypeId].ClassId != 21) continue;
                long objStart = pf.H.DataOffset + o.ByteOffset;
                var m = MaterialParser.Parse(b, objStart, objStart + o.ByteSize);
                if (m.Error != null) continue;
                string shaderName = "<unresolved>";
                if (m.Shader.FileId == 0 && byPathId.TryGetValue(m.Shader.PathId, out var shaderObj) &&
                    shaderObj.TypeId >= 0 && shaderObj.TypeId < pf.Types.Count && pf.Types[shaderObj.TypeId].ClassId == 48)
                {
                    long ss = pf.H.DataOffset + shaderObj.ByteOffset;
                    var r2 = new LE(b, (int)ss);
                    int len = r2.I32();
                    shaderName = (len >= 0 && len <= 1024) ? System.Text.Encoding.ASCII.GetString(b, r2.P, len) : "<bad-name>";
                }
                tally[shaderName] = tally.TryGetValue(shaderName, out var c) ? c + 1 : 1;
            }
        }
        foreach (var kv in tally.OrderByDescending(x => x.Value))
            Console.WriteLine($"refs={kv.Value,-5} shader=\"{kv.Key}\"");
    }
}
