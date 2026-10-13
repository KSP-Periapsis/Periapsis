// Material field layout for Unity 2019.4.18f1, SerializedFile version 21 (this corpus, doc 14 SS3).
// Layout sourced from AssetRipper/TypeTreeDumps, exact version match -- public Unity engine layout
// (Material : NamedObject), same provenance category as Texture2D/GameObject (doc14 SS7.3/SS7.5).
// MaterialParser below reads only m_Name + m_Shader (doc 14 SS7.11). The rest of the object --
// m_ShaderKeywords through m_SavedProperties -- is decoded by MaterialFullParser further down, and
// specified in doc 14 SS7.18.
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
    // One material in full (saved floats/colours/textures, shader PPtr), for the atmosphere-visuals work (doc 16 SS9).
    public static void One(string[] files, string fileName, HashSet<long> pathIds)
    {
        foreach (var f in files.Where(x => Path.GetFileName(x).Equals(fileName, StringComparison.OrdinalIgnoreCase)))
        {
            var b = File.ReadAllBytes(f);
            var pf = SerializedFileParser.Parse(b);
            foreach (var o in pf.Objects.Where(o => pathIds.Contains(o.PathId)))
            {
                long st = pf.H.DataOffset + o.ByteOffset;
                var m = MaterialFullParser.Parse(b, st, st + o.ByteSize);
                var ic = System.Globalization.CultureInfo.InvariantCulture;
                Console.WriteLine($"{Path.GetFileName(f)}:{o.PathId} name=\"{m.Name}\" shader=({m.Shader.FileId},{m.Shader.PathId}) kw=\"{m.ShaderKeywords}\" queue={m.CustomRenderQueue} err={m.Error} end={m.ParseEnd}/{o.ByteSize}");
                foreach (var t in m.TexEnvs) Console.WriteLine($"   tex   {t.Prop} -> ({t.FileId},{t.PathId})");
                foreach (var (k, v) in m.Floats) Console.WriteLine($"   float {k} = {v.ToString("R", ic)}");
                foreach (var c in m.Colors) Console.WriteLine($"   color {c.p} = ({c.r.ToString("R", ic)}, {c.g.ToString("R", ic)}, {c.b.ToString("R", ic)}, {c.a.ToString("R", ic)})");
            }
        }
    }

    // Every Material in every file whose shader PPtr resolves (in-file or via the externals table) to
    // <shaderFile>:<shaderPathId>. Answers "which materials use this shader" with a corpus-wide denominator.
    public static void ByShader(string[] files, string shaderFile, HashSet<long> shaderIds)
    {
        int mats = 0, hits = 0;
        foreach (var f in files)
        {
            var fi = ExternalsMode.IndexFile(f);
            if (fi == null || fi.Error != null) continue;
            var b = File.ReadAllBytes(f);
            foreach (var o in fi.ByPathId.Values)
            {
                if (fi.ClassOf(o) != 21) continue;
                mats++;
                long st = fi.DataOffset + o.ByteOffset;
                var m = MaterialParser.Parse(b, st, st + o.ByteSize);
                if (m.Error != null) continue;
                string target = m.Shader.FileId == 0 ? fi.Name
                    : (m.Shader.FileId - 1 < fi.Externals.Count ? Path.GetFileName(fi.Externals[m.Shader.FileId - 1].PathName) : "?");
                if (!target.Equals(shaderFile, StringComparison.OrdinalIgnoreCase) || !shaderIds.Contains(m.Shader.PathId)) continue;
                hits++;
                Console.WriteLine($"{fi.Name}:{o.PathId} \"{m.Name}\" -> {target}:{m.Shader.PathId}");
            }
        }
        Console.WriteLine($"materials scanned: {mats}; using the target shader(s): {hits}");
    }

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

// ===================================================================================================
// m_SavedProperties and the fields between m_Shader and it (doc 14 SS7.18).
//
// Starting hypothesis for the field ORDER only: the public Unity engine layout of Material for
// 2019.4.x, as recorded in machine-generated type-tree dumps (AssetRipper/TypeTreeDumps) -- factual
// data about Unity's own format, the same provenance category doc 14 SS7.3/SS7.5/SS7.9 already use,
// and treated the same way: [P] until every field is validated against this corpus's own bytes.
// No AssetRipper source code was read.
//
// The validation is deliberately NOT "exact byte consumption" alone. 20-unity-mesh-format.md SS8 records
// the exact failure mode this layout invites: a block that is empty on almost every instance can be
// mis-sized without symptom, because nothing inside it can be checked by inspection. So this parser is
// scored on four independent oracles (doc 14 SS7.18.3), and the modes below report which sub-blocks are
// empty corpus-wide so the reader knows exactly which parts the byte-consumption oracle cannot see.
// ===================================================================================================

class TexEnvEntry
{
    public string Prop = "";
    public int FileId; public long PathId;
    public float ScaleX, ScaleY, OffsetX, OffsetY;
}

class MaterialFull
{
    public string Name = "";
    public ComponentRef Shader = new();
    public string ShaderKeywords = "";
    public uint LightmapFlags;
    public bool EnableInstancingVariants, DoubleSidedGI;
    public int CustomRenderQueue;
    public List<(string k, string v)> StringTagMap = new();
    public List<string> DisabledShaderPasses = new();
    public List<TexEnvEntry> TexEnvs = new();
    public List<(string p, float v)> Floats = new();
    public List<(string p, float r, float g, float b, float a)> Colors = new();
    public long ParseEnd = -1;
    public string? Error;
}

static class MaterialFullParser
{
    static void Align(LE r) { int rem = r.P % 4; if (rem != 0) r.P += 4 - rem; }

    // An aligned string (doc 14 SS2). Bounded by the object's own end so a misaligned read fails loudly
    // instead of walking off into the next object's bytes.
    static string? Str(LE r, int limit)
    {
        if (r.P + 4 > limit) return null;
        int len = r.I32();
        if (len < 0 || len > 4096 || r.P + len > limit) return null;
        var s = System.Text.Encoding.ASCII.GetString(r.B, r.P, len);
        r.P += len;
        Align(r);
        return s;
    }

    static int? Count(LE r, int limit)
    {
        if (r.P + 4 > limit) return null;
        int n = r.I32();
        if (n < 0 || n > 100_000) return null;
        return n;
    }

    public static MaterialFull Parse(byte[] b, long objStart, long objEnd)
    {
        var m = new MaterialFull();
        int lim = (int)objEnd;
        try
        {
            var r = new LE(b, (int)objStart);
            var name = Str(r, lim); if (name == null) { m.Error = "m_Name"; return m; }
            m.Name = name;
            if (r.P + 12 > lim) { m.Error = "m_Shader"; return m; }
            m.Shader = new ComponentRef { FileId = r.I32(), PathId = r.I64() };

            var kw = Str(r, lim); if (kw == null) { m.Error = "m_ShaderKeywords"; return m; }
            m.ShaderKeywords = kw;

            if (r.P + 4 + 2 > lim) { m.Error = "m_LightmapFlags"; return m; }
            m.LightmapFlags = r.U32();
            m.EnableInstancingVariants = r.U8() != 0;
            m.DoubleSidedGI = r.U8() != 0;
            Align(r);
            if (r.P + 4 > lim) { m.Error = "m_CustomRenderQueue"; return m; }
            m.CustomRenderQueue = r.I32();

            var nTags = Count(r, lim); if (nTags == null) { m.Error = "m_StringTagMap.size"; return m; }
            for (int i = 0; i < nTags.Value; i++)
            {
                var k = Str(r, lim); if (k == null) { m.Error = "stringTag.key"; return m; }
                var v = Str(r, lim); if (v == null) { m.Error = "stringTag.value"; return m; }
                m.StringTagMap.Add((k, v));
            }

            var nPasses = Count(r, lim); if (nPasses == null) { m.Error = "m_DisabledShaderPasses.size"; return m; }
            for (int i = 0; i < nPasses.Value; i++)
            {
                var p = Str(r, lim); if (p == null) { m.Error = "disabledPass"; return m; }
                m.DisabledShaderPasses.Add(p);
            }

            var nTex = Count(r, lim); if (nTex == null) { m.Error = "m_TexEnvs.size"; return m; }
            for (int i = 0; i < nTex.Value; i++)
            {
                var p = Str(r, lim); if (p == null) { m.Error = "texEnv.name"; return m; }
                if (r.P + 28 > lim) { m.Error = "texEnv.value"; return m; }
                var t = new TexEnvEntry { Prop = p, FileId = r.I32(), PathId = r.I64() };
                t.ScaleX = BitConverter.ToSingle(b, r.P); r.P += 4;
                t.ScaleY = BitConverter.ToSingle(b, r.P); r.P += 4;
                t.OffsetX = BitConverter.ToSingle(b, r.P); r.P += 4;
                t.OffsetY = BitConverter.ToSingle(b, r.P); r.P += 4;
                m.TexEnvs.Add(t);
            }

            var nFloats = Count(r, lim); if (nFloats == null) { m.Error = "m_Floats.size"; return m; }
            for (int i = 0; i < nFloats.Value; i++)
            {
                var p = Str(r, lim); if (p == null) { m.Error = "float.name"; return m; }
                if (r.P + 4 > lim) { m.Error = "float.value"; return m; }
                float v = BitConverter.ToSingle(b, r.P); r.P += 4;
                m.Floats.Add((p, v));
            }

            var nColors = Count(r, lim); if (nColors == null) { m.Error = "m_Colors.size"; return m; }
            for (int i = 0; i < nColors.Value; i++)
            {
                var p = Str(r, lim); if (p == null) { m.Error = "color.name"; return m; }
                if (r.P + 16 > lim) { m.Error = "color.value"; return m; }
                float cr = BitConverter.ToSingle(b, r.P); r.P += 4;
                float cg = BitConverter.ToSingle(b, r.P); r.P += 4;
                float cb = BitConverter.ToSingle(b, r.P); r.P += 4;
                float ca = BitConverter.ToSingle(b, r.P); r.P += 4;
                m.Colors.Add((p, cr, cg, cb, ca));
            }

            m.ParseEnd = r.P;
        }
        catch (System.Exception ex) { m.Error = ex.GetType().Name; }
        return m;
    }
}

// Corpus-wide validation and census modes for the layout above (doc 14 SS7.18).
static class MaterialSavedMode
{
    class TexRef
    {
        public string File = "";
        public long PathId;
        public string Name = "";
        public int Width, Height, Format;
        public string Storage = "";      // "inline" | ".resS" | ".resource" | "empty"
        public long Bytes;               // bytes AS STORED (StreamingInfo.size, or inline image_data_size)
        public long GpuBytes;            // bytes once resident: the full mip chain at m_TextureFormat's own
                                         // block size. Differs from Bytes only for the crunched formats,
                                         // whose stored form is an extra lossless compression layer.
    }

    // Per-format block/pixel sizes, from Unity's own published GraphicsEnums.cs -- the same public source
    // doc 14 SS7.4 already uses, reimplemented locally rather than reaching into Texture2D.cs. DXT1Crunched
    // and DXT5Crunched decode to DXT1 and DXT5 respectively, so their resident size follows those.
    static long MipChainBytes(int fmt, int w0, int h0, int mips)
    {
        int bpb = fmt switch { 10 => 8, 28 => 8, 26 => 8, 12 => 16, 29 => 16, 24 => 16, 25 => 16, 27 => 16, _ => 0 };
        int bpp = fmt switch { 1 => 1, 2 => 2, 3 => 3, 4 => 4, 5 => 4, 7 => 2, 9 => 2, 13 => 2, 14 => 4,
                               15 => 2, 16 => 4, 17 => 8, 18 => 4, 19 => 8, 20 => 16, 21 => 2, 22 => 4, _ => 0 };
        long total = 0;
        for (int i = 0; i < Math.Max(1, mips); i++)
        {
            int w = Math.Max(1, w0 >> i), h = Math.Max(1, h0 >> i);
            if (bpb > 0) total += (long)((w + 3) / 4) * ((h + 3) / 4) * bpb;
            else if (bpp > 0) total += (long)w * h * bpp;
            else return -1;
        }
        return total;
    }

    // UnityEngine.TextureFormat members, from Unity's own published GraphicsEnums.cs -- the plausibility
    // allowlist doc 14 SS7.3/SS7.4 already validated against this corpus at 2216 of 2216.
    static readonly HashSet<int> KnownFormats = new(){
        1,2,3,4,5,7,9,10,12,13,14,15,16,17,18,19,20,21,22,24,25,26,27,28,29,
    };

    static readonly System.Text.RegularExpressions.Regex TierName =
        new(@"(Level[0-9]+$|_lvl[0-9]+$)", System.Text.RegularExpressions.RegexOptions.Compiled);

    static byte[] ReadObj(string path, long dataOffset, ObjEntry o)
    {
        var buf = new byte[o.ByteSize];
        using var fs = File.OpenRead(path);
        fs.Seek(dataOffset + o.ByteOffset, SeekOrigin.Begin);
        int got = 0;
        while (got < buf.Length) { int k = fs.Read(buf, got, buf.Length - got); if (k <= 0) break; got += k; }
        return buf;
    }

    // Classify one Texture2D object (doc 14 SS7.3/SS7.4) without ever extracting a pixel: name, dimensions,
    // m_TextureFormat, which of the three storage mechanisms it uses, and its decoded byte footprint.
    static TexRef? Classify(string file, FileIndex fi, ObjEntry o)
    {
        byte[] tb;
        try { tb = ReadObj(fi.Path, fi.DataOffset, o); } catch { return null; }
        var t = Tex2DParser.Parse(tb, 0, tb.Length);
        if (t.Error != null) return null;
        var tr = new TexRef { File = file, PathId = o.PathId, Name = t.Name, Width = t.Width, Height = t.Height, Format = t.TextureFormat };
        if (t.Streamed)
        {
            tr.Storage = t.StreamPath.EndsWith(".resS", StringComparison.OrdinalIgnoreCase) ? ".resS"
                       : t.StreamPath.EndsWith(".resource", StringComparison.OrdinalIgnoreCase) ? ".resource"
                       : "stream:" + Path.GetExtension(t.StreamPath);
            tr.Bytes = t.StreamSize;
        }
        else if (t.ImageDataSizeField > 0) { tr.Storage = "inline"; tr.Bytes = t.ImageDataSizeField; }
        else { tr.Storage = "empty"; tr.Bytes = 0; }
        long gpu = MipChainBytes(t.TextureFormat, t.Width, t.Height, Math.Max(1, t.MipCount));
        tr.GpuBytes = gpu >= 0 ? gpu : tr.Bytes;
        return tr;
    }

    // mode: matprops -- part (a). Every Material object in every file: full parse, slop histogram, empty-block
    // census, property-name recurrence, and the class-agreement oracle on every m_TexEnvs PPtr.
    public static void Props(string[] files, string? whichFile)
    {
        string dataDir = Path.GetDirectoryName(Path.GetFullPath(files[0]))!;
        var targets = whichFile != null
            ? files.Where(x => Path.GetFileName(x).Equals(whichFile, StringComparison.OrdinalIgnoreCase)).ToArray()
            : files;

        var idxCache = new Dictionary<string, FileIndex?>(StringComparer.OrdinalIgnoreCase);
        FileIndex? Idx(string p)
        {
            if (idxCache.TryGetValue(p, out var c)) return c;
            FileIndex? fi = null;
            try { fi = ExternalsMode.IndexFile(p); } catch { }
            idxCache[p] = fi; return fi;
        }

        int total = 0, ok = 0;
        var errs = new Dictionary<string, int>();
        var slop = new Dictionary<long, int>();
        int kwEmpty = 0, tagsEmpty = 0, passesEmpty = 0, texEmpty = 0, floatsEmpty = 0, colorsEmpty = 0;
        var lightmapFlags = new Dictionary<uint, int>();
        var renderQueue = new Dictionary<int, int>();
        var instVariants = new Dictionary<bool, int>();
        var dsgi = new Dictionary<bool, int>();
        var tagKeys = new Dictionary<string, int>();
        var texProps = new Dictionary<string, (int occ, HashSet<string> fs)>();
        var floatProps = new Dictionary<string, (int occ, HashSet<string> fs)>();
        var colorProps = new Dictionary<string, (int occ, HashSet<string> fs)>();
        long texEnvTotal = 0, texNull = 0, texInternal = 0, texExternal = 0;
        long resolvedOk = 0, resolvedWrongClass = 0, unresolvable = 0;
        var wrongClassTally = new Dictionary<int, int>();
        var wrongClassTally2 = new Dictionary<string, int>();
        var scaleTally = new Dictionary<string, int>();
        int nonAsciiProp = 0;
        var texCounts = new Dictionary<int, int>();

        foreach (var f in targets.OrderBy(x => x))
        {
            byte[] b; try { b = File.ReadAllBytes(f); } catch { continue; }
            var pf = SerializedFileParser.Parse(b);
            if (pf.Error != null) continue;
            string fn = Path.GetFileName(f);
            var self = Idx(Path.GetFullPath(f));
            var byPathIdLocal = new Dictionary<long, ObjEntry>();
            foreach (var o0 in pf.Objects) byPathIdLocal[o0.PathId] = o0;
            foreach (var o in pf.Objects)
            {
                if (o.TypeId < 0 || o.TypeId >= pf.Types.Count || pf.Types[o.TypeId].ClassId != 21) continue;
                total++;
                long s = pf.H.DataOffset + o.ByteOffset, e = s + o.ByteSize;
                var m = MaterialFullParser.Parse(b, s, e);
                if (m.Error != null) { errs[m.Error] = errs.TryGetValue(m.Error, out var c) ? c + 1 : 1; continue; }
                ok++;
                long d = e - m.ParseEnd;
                slop[d] = slop.TryGetValue(d, out var sc) ? sc + 1 : 1;

                if (m.ShaderKeywords.Length == 0) kwEmpty++;
                if (m.StringTagMap.Count == 0) tagsEmpty++;
                if (m.DisabledShaderPasses.Count == 0) passesEmpty++;
                if (m.TexEnvs.Count == 0) texEmpty++;
                if (m.Floats.Count == 0) floatsEmpty++;
                if (m.Colors.Count == 0) colorsEmpty++;
                lightmapFlags[m.LightmapFlags] = lightmapFlags.TryGetValue(m.LightmapFlags, out var lc) ? lc + 1 : 1;
                renderQueue[m.CustomRenderQueue] = renderQueue.TryGetValue(m.CustomRenderQueue, out var rq) ? rq + 1 : 1;
                instVariants[m.EnableInstancingVariants] = instVariants.TryGetValue(m.EnableInstancingVariants, out var iv) ? iv + 1 : 1;
                dsgi[m.DoubleSidedGI] = dsgi.TryGetValue(m.DoubleSidedGI, out var dv) ? dv + 1 : 1;
                foreach (var tag in m.StringTagMap) tagKeys[tag.k] = tagKeys.TryGetValue(tag.k, out var tk) ? tk + 1 : 1;
                texCounts[m.TexEnvs.Count] = texCounts.TryGetValue(m.TexEnvs.Count, out var tcc) ? tcc + 1 : 1;

                void Note(Dictionary<string, (int occ, HashSet<string> fs)> d2, string p)
                {
                    if (p.Any(ch => ch < 0x20 || ch > 0x7e)) nonAsciiProp++;
                    if (!d2.TryGetValue(p, out var cur)) cur = (0, new HashSet<string>());
                    cur.fs.Add(fn); d2[p] = (cur.occ + 1, cur.fs);
                }
                foreach (var t in m.TexEnvs) Note(texProps, t.Prop);
                foreach (var fl in m.Floats) Note(floatProps, fl.p);
                foreach (var c2 in m.Colors) Note(colorProps, c2.p);

                foreach (var t in m.TexEnvs)
                {
                    texEnvTotal++;
                    string sk = $"({t.ScaleX},{t.ScaleY})/({t.OffsetX},{t.OffsetY})";
                    scaleTally[sk] = scaleTally.TryGetValue(sk, out var stc) ? stc + 1 : 1;
                    if (t.FileId == 0 && t.PathId == 0) { texNull++; continue; }
                    int cls;
                    if (t.FileId == 0)
                    {
                        texInternal++;
                        if (!byPathIdLocal.TryGetValue(t.PathId, out var to)) { unresolvable++; continue; }
                        cls = (to.TypeId >= 0 && to.TypeId < pf.Types.Count) ? pf.Types[to.TypeId].ClassId : -999;
                    }
                    else
                    {
                        texExternal++;
                        int ei = t.FileId - 1;
                        if (self == null || self.Error != null || ei < 0 || ei >= self.Externals.Count) { unresolvable++; continue; }
                        var tp = ExternalsMode.ResolveExternalPath(dataDir, self.Externals[ei].PathName);
                        if (tp == null) { unresolvable++; continue; }
                        var ti = Idx(tp);
                        if (ti == null || ti.Error != null || !ti.ByPathId.TryGetValue(t.PathId, out var to2)) { unresolvable++; continue; }
                        cls = ti.ClassOf(to2);
                    }
                    if (cls == 28) resolvedOk++;
                    else
                    {
                        // Not a failure until inspected: the field is declared PPtr<Texture>, and Texture has
                        // several concrete subclasses. Record the property name alongside the class so the
                        // reader can see whether the pairing is meaningful (e.g. "_Cube" -> Cubemap) rather
                        // than taking "not 28" as evidence of a misread.
                        resolvedWrongClass++;
                        string wk = $"classId {cls} via \"{t.Prop}\" in {fn} (material \"{m.Name}\")";
                        wrongClassTally2[wk] = wrongClassTally2.TryGetValue(wk, out var wc2) ? wc2 + 1 : 1;
                        wrongClassTally[cls] = wrongClassTally.TryGetValue(cls, out var wc) ? wc + 1 : 1;
                    }
                }
            }
        }

        Console.WriteLine($"Material objects examined       : {total}");
        Console.WriteLine($"  parsed without structural error: {ok} of {total}");
        if (errs.Count > 0) foreach (var kv in errs.OrderByDescending(x => x.Value)) Console.WriteLine($"     ERROR {kv.Key} x{kv.Value}");
        Console.WriteLine("\nslop histogram (objEnd - parseEnd), ALL buckets:");
        foreach (var kv in slop.OrderBy(x => x.Key)) Console.WriteLine($"   diff={kv.Key,-6} x{kv.Value}");

        Console.WriteLine("\nempty-sub-block census (a block empty on EVERY instance is invisible to the byte-consumption oracle):");
        Console.WriteLine($"   m_ShaderKeywords empty          : {kwEmpty} of {ok}");
        Console.WriteLine($"   m_StringTagMap empty            : {tagsEmpty} of {ok}");
        Console.WriteLine($"   m_DisabledShaderPasses empty    : {passesEmpty} of {ok}");
        Console.WriteLine($"   m_TexEnvs empty                 : {texEmpty} of {ok}");
        Console.WriteLine($"   m_Floats empty                  : {floatsEmpty} of {ok}");
        Console.WriteLine($"   m_Colors empty                  : {colorsEmpty} of {ok}");
        Console.WriteLine($"   property names with a non-ASCII char : {nonAsciiProp}");

        void Dist<T>(string label, Dictionary<T, int> d, int take) where T : notnull
        {
            Console.WriteLine($"\n{label} ({d.Count} distinct):");
            foreach (var kv in d.OrderByDescending(x => x.Value).Take(take)) Console.WriteLine($"   {kv.Key,-24} x{kv.Value}");
        }
        Dist("m_LightmapFlags", lightmapFlags, 10);
        Dist("m_CustomRenderQueue", renderQueue, 10);
        Dist("m_EnableInstancingVariants", instVariants, 4);
        Dist("m_DoubleSidedGI", dsgi, 4);
        Dist("m_StringTagMap keys", tagKeys, 10);
        Dist("m_TexEnvs entry count per material", texCounts, 16);
        Dist("m_TexEnvs (scale)/(offset) values", scaleTally, 6);

        void Props2(string label, Dictionary<string, (int occ, HashSet<string> fs)> d2, int take)
        {
            Console.WriteLine($"\n{label}: {d2.Count} distinct names, {d2.Values.Sum(v => v.occ)} occurrences. Top {take} by recurrence:");
            foreach (var kv in d2.OrderByDescending(x => x.Value.occ).Take(take))
                Console.WriteLine($"   x{kv.Value.occ,-7} in {kv.Value.fs.Count,-3} files   \"{kv.Key}\"");
        }
        Props2("m_TexEnvs property names", texProps, 20);
        Props2("m_Floats property names", floatProps, 20);
        Props2("m_Colors property names", colorProps, 20);

        Console.WriteLine($"\nORACLE 1 -- class agreement on every m_TexEnvs PPtr:");
        Console.WriteLine($"   total m_TexEnvs entries          : {texEnvTotal}");
        Console.WriteLine($"   null (fileId=0, pathId=0)        : {texNull}");
        Console.WriteLine($"   internal (fileId==0)             : {texInternal}");
        Console.WriteLine($"   external (fileId!=0)             : {texExternal}");
        Console.WriteLine($"   resolved to classId 28 Texture2D : {resolvedOk} of {texInternal + texExternal}");
        Console.WriteLine($"   resolved to some OTHER class     : {resolvedWrongClass}");
        foreach (var kv in wrongClassTally.OrderByDescending(x => x.Value)) Console.WriteLine($"       classId {kv.Key} x{kv.Value}");
        foreach (var kv in wrongClassTally2.OrderByDescending(x => x.Value)) Console.WriteLine($"         x{kv.Value,-3} {kv.Key}");
        Console.WriteLine($"   did not resolve at all           : {unresolvable}");
    }

    // mode: mattex -- part (c). Where the textures a Material references physically live, per container and
    // for the facility cohort. Never writes or quotes pixel data: counts, dimensions, formats, byte totals.
    // cohortOnly restricts to Materials reachable from the 33 tier-prefab subtrees of doc 17 SS5.2.
    public static void TexCensus(string[] files, bool cohortOnly, string cohortFile)
    {
        string dataDir = Path.GetDirectoryName(Path.GetFullPath(files[0]))!;
        var idxCache = new Dictionary<string, FileIndex?>(StringComparer.OrdinalIgnoreCase);
        FileIndex? Idx(string p)
        {
            if (idxCache.TryGetValue(p, out var c)) return c;
            FileIndex? fi = null; try { fi = ExternalsMode.IndexFile(p); } catch { }
            idxCache[p] = fi; return fi;
        }

        var targets = cohortOnly
            ? files.Where(x => Path.GetFileName(x).Equals(cohortFile, StringComparison.OrdinalIgnoreCase)).ToArray()
            : files;

        var distinct = new Dictionary<string, TexRef>();
        long refOccurrences = 0;
        int materialsInScope = 0, renderersScanned = 0, rootsFound = 0;
        var perContainerRefs = new Dictionary<string, int>();
        int classifyAttempts = 0, unknownFormat = 0;
        var classifyFailed = new HashSet<string>();

        foreach (var f in targets.OrderBy(x => x))
        {
            byte[] b; try { b = File.ReadAllBytes(f); } catch { continue; }
            var pf = SerializedFileParser.Parse(b);
            if (pf.Error != null) continue;
            string fn = Path.GetFileName(f);
            var self = Idx(Path.GetFullPath(f));
            if (self == null || self.Error != null) continue;
            var byPathId = new Dictionary<long, ObjEntry>();
            foreach (var o0 in pf.Objects) byPathId[o0.PathId] = o0;

            List<ObjEntry> mats;
            if (!cohortOnly)
            {
                mats = pf.Objects.Where(o => o.TypeId >= 0 && o.TypeId < pf.Types.Count && pf.Types[o.TypeId].ClassId == 21).ToList();
            }
            else
            {
                // Facility cohort. Roots: GameObjects whose name matches doc 17 SS5.2's tier-prefab pattern.
                // Descend through Transform (doc 14 SS7.9, corpus-validated), collect every renderer component,
                // and blind-scan each renderer's own bytes for a PPtr landing on a classId 21 object. The blind
                // scan is doc 14 SS7.15.3's known-weak technique and is used here ONLY to bound a cohort --
                // part (b) replaces it with a decoded m_Materials array.
                var goInfo = new Dictionary<long, GameObjectInfo>();
                foreach (var o in pf.Objects)
                {
                    if (o.TypeId < 0 || o.TypeId >= pf.Types.Count || pf.Types[o.TypeId].ClassId != 1) continue;
                    long gs = pf.H.DataOffset + o.ByteOffset;
                    var g = GameObjectParser.Parse(b, gs, gs + o.ByteSize);
                    if (g.Error == null) goInfo[o.PathId] = g;
                }
                var transformOf = new Dictionary<long, long>();
                foreach (var kv in goInfo)
                {
                    var first = kv.Value.Components.FirstOrDefault();
                    if (first != null && first.FileId == 0) transformOf[kv.Key] = first.PathId;
                }
                var roots = goInfo.Where(kv => TierName.IsMatch(kv.Value.Name)).Select(kv => kv.Key).ToList();
                rootsFound += roots.Count;
                Console.WriteLine($"   roots in {fn}: " + string.Join(", ", roots.Select(r => "\"" + goInfo[r].Name + "\"").OrderBy(x => x)));

                var matIds = new HashSet<long>();
                var seen = new HashSet<long>();
                var queue = new Queue<long>(roots);
                while (queue.Count > 0)
                {
                    long goId = queue.Dequeue();
                    if (!seen.Add(goId) || !goInfo.TryGetValue(goId, out var g)) continue;
                    foreach (var c in g.Components)
                    {
                        if (c.FileId != 0 || !byPathId.TryGetValue(c.PathId, out var co)) continue;
                        int cid = (co.TypeId >= 0 && co.TypeId < pf.Types.Count) ? pf.Types[co.TypeId].ClassId : -999;
                        if (cid != 23 && cid != 137) continue;
                        renderersScanned++;
                        long rs = pf.H.DataOffset + co.ByteOffset;
                        for (int off = 0; off + 12 <= co.ByteSize; off += 4)
                        {
                            int abs = (int)rs + off;
                            if (BitConverter.ToInt32(b, abs) != 0) continue;
                            long pid = BitConverter.ToInt64(b, abs + 4);
                            if (!byPathId.TryGetValue(pid, out var ro)) continue;
                            int rcid = (ro.TypeId >= 0 && ro.TypeId < pf.Types.Count) ? pf.Types[ro.TypeId].ClassId : -999;
                            if (rcid == 21) matIds.Add(pid);
                        }
                    }
                    if (transformOf.TryGetValue(goId, out var tid) && byPathId.TryGetValue(tid, out var to))
                    {
                        long ts = pf.H.DataOffset + to.ByteOffset;
                        var tr = TransformParser.Parse(b, ts, ts + to.ByteSize);
                        if (tr.Error == null)
                            foreach (var ch in tr.Children)
                            {
                                if (ch.FileId != 0 || !byPathId.TryGetValue(ch.PathId, out var cto)) continue;
                                long cts = pf.H.DataOffset + cto.ByteOffset;
                                var ctr = TransformParser.Parse(b, cts, cts + cto.ByteSize);
                                if (ctr.Error == null && ctr.GameObject.FileId == 0) queue.Enqueue(ctr.GameObject.PathId);
                            }
                    }
                }
                mats = matIds.Select(id => byPathId[id]).ToList();
            }

            foreach (var o in mats)
            {
                materialsInScope++;
                long s = pf.H.DataOffset + o.ByteOffset;
                var m = MaterialFullParser.Parse(b, s, s + o.ByteSize);
                if (m.Error != null) continue;
                foreach (var t in m.TexEnvs)
                {
                    if (t.FileId == 0 && t.PathId == 0) continue;
                    string tfile; FileIndex? ti;
                    if (t.FileId == 0) { tfile = fn; ti = self; }
                    else
                    {
                        int ei = t.FileId - 1;
                        if (ei < 0 || ei >= self.Externals.Count) continue;
                        var tp = ExternalsMode.ResolveExternalPath(dataDir, self.Externals[ei].PathName);
                        if (tp == null) continue;
                        ti = Idx(tp); if (ti == null || ti.Error != null) continue;
                        tfile = ti.Name;
                    }
                    if (ti == null || !ti.ByPathId.TryGetValue(t.PathId, out var tobj)) continue;
                    if (ti.ClassOf(tobj) != 28) continue;
                    refOccurrences++;
                    perContainerRefs[tfile] = perContainerRefs.TryGetValue(tfile, out var pc) ? pc + 1 : 1;
                    string key = tfile + "#" + t.PathId;
                    if (!distinct.ContainsKey(key) && !classifyFailed.Contains(key))
                    {
                        classifyAttempts++;
                        var tr = Classify(tfile, ti, tobj);
                        // ORACLE 3: every resolved target must parse as a Texture2D (doc 14 SS7.3) and carry a
                        // m_TextureFormat Unity's own enum defines. A misaligned m_TexEnvs read would point at
                        // arbitrary objects, which would fail here even when they happened to be class 28.
                        if (tr == null) { classifyFailed.Add(key); }
                        else { distinct[key] = tr; if (!KnownFormats.Contains(tr.Format)) unknownFormat++; }
                    }
                }
            }
        }

        if (cohortOnly) Console.WriteLine($"facility cohort: tier-prefab roots matched={rootsFound}, renderer components scanned={renderersScanned}");
        Console.WriteLine($"Materials in scope                            : {materialsInScope}");
        Console.WriteLine($"m_TexEnvs references resolving to a Texture2D : {refOccurrences}");
        Console.WriteLine($"distinct Texture2D objects referenced         : {distinct.Count}");
        Console.WriteLine($"ORACLE 3 -- of those, parse under doc 14 SS7.3 : {distinct.Count} of {classifyAttempts}   (m_TextureFormat outside Unity's enum: {unknownFormat})");

        Console.WriteLine("\nstorage mechanism, over DISTINCT referenced textures:");
        foreach (var g in distinct.Values.GroupBy(x => x.Storage).OrderByDescending(g => g.Count()))
            Console.WriteLine($"   {g.Key,-12} {g.Count(),-6} of {distinct.Count}   storedBytes={g.Sum(x => x.Bytes),14:N0}   residentBytes={g.Sum(x => x.GpuBytes),14:N0}");

        Console.WriteLine("\nper container holding the referenced textures:");
        foreach (var g in distinct.Values.GroupBy(x => x.File).OrderByDescending(g => g.Sum(x => x.Bytes)))
            Console.WriteLine($"   {g.Key,-26} textures={g.Count(),-6} storedBytes={g.Sum(x => x.Bytes),14:N0}   residentBytes={g.Sum(x => x.GpuBytes),14:N0}   refs={(perContainerRefs.TryGetValue(g.Key, out var rc) ? rc : 0)}");

        Console.WriteLine("\nm_TextureFormat distribution over distinct referenced textures:");
        foreach (var g in distinct.Values.GroupBy(x => x.Format).OrderByDescending(g => g.Count()))
            Console.WriteLine($"   format={g.Key,-4} x{g.Count(),-6} storedBytes={g.Sum(x => x.Bytes),14:N0}   residentBytes={g.Sum(x => x.GpuBytes),14:N0}");

        Console.WriteLine("\ndimension distribution over distinct referenced textures (top 20):");
        foreach (var g in distinct.Values.GroupBy(x => $"{x.Width}x{x.Height}").OrderByDescending(g => g.Count()).Take(20))
            Console.WriteLine($"   {g.Key,-14} x{g.Count()}");

        var biggest = distinct.Values.OrderByDescending(x => x.Bytes).FirstOrDefault();
        Console.WriteLine($"\nTOTAL stored footprint of the distinct referenced textures : {distinct.Values.Sum(x => x.Bytes):N0} bytes ({distinct.Values.Sum(x => x.Bytes) / 1048576.0:F1} MiB)");
        Console.WriteLine($"TOTAL resident (full mip chain) footprint                   : {distinct.Values.Sum(x => x.GpuBytes):N0} bytes ({distinct.Values.Sum(x => x.GpuBytes) / 1048576.0:F1} MiB)");
        if (biggest != null)
            Console.WriteLine($"largest single texture: {biggest.Bytes:N0} bytes, {biggest.Width}x{biggest.Height}, format={biggest.Format}, container={biggest.File}");
    }
}
