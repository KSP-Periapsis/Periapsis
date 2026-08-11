// Texture2D field layout for Unity 2019.4.18f1, SerializedFile version 21 (this corpus, doc 14 SS3).
// Layout sourced from AssetStudio (github.com/aelurum/AssetStudio, Perfare/AssetStudio), an MIT-licensed,
// independent, public reverse-engineering of Unity's OWN SerializedFile class layouts -- the same category
// of background knowledge doc 08 already uses for UnityFS and doc 14 for class IDs. This is Unity engine
// documentation, not the game's own code; every numeric claim below is separately validated against this
// corpus's actual bytes, not assumed from that source.
using System.Text;

class Tex2DInfo
{
    public string Name = "";
    public int Width, Height;
    public uint CompleteImageSize;
    public int TextureFormat;
    public int MipCount;
    public bool IsReadable, IgnoreMasterTextureLimit, StreamingMipmaps;
    public int StreamingMipmapsPriority, ImageCount, TextureDimension;
    public int FilterMode, Aniso; public float MipBias; public int WrapU, WrapV, WrapW;
    public int LightmapFormat, ColorSpace;
    public int ImageDataSizeField;
    public bool Streamed;
    public long StreamOffset; public uint StreamSize; public string StreamPath = "";
    public long ParseEnd = -1;
    public string? Error;
}

static class Tex2DParser
{
    static void Align(LE r)
    {
        int rem = r.P % 4;
        if (rem != 0) r.P += 4 - rem;
    }

    static string? ReadAlignedString(LE r, int limit)
    {
        if (!r.Can(4)) return null;
        int len = r.I32();
        if (len < 0 || len > 1024 || r.P + len > limit) return null;
        var s = Encoding.ASCII.GetString(r.B, r.P, len);
        r.P += len;
        Align(r);
        return s;
    }

    public static Tex2DInfo Parse(byte[] b, long objStart, long objEnd, bool verbose = false)
    {
        var t = new Tex2DInfo();
        void V(string label, object val, int pos) { if (verbose) Console.WriteLine($"   @{pos,-8} {label,-28} = {val}"); }
        try
        {
            var r = new LE(b, (int)objStart);
            var name = ReadAlignedString(r, (int)objEnd);
            if (name == null) { t.Error = "name"; return t; }
            t.Name = name;

            // Texture base (version >= 2017.3, < 2023.2): m_ForcedFallbackFormat, m_DownscaleFallback, align
            if (!r.Can(5)) { t.Error = "base-fields"; return t; }
            r.I32();               // m_ForcedFallbackFormat
            r.U8();                // m_DownscaleFallback
            Align(r);

            if (!r.Can(4 * 4)) { t.Error = "core-fixed"; return t; }
            int p0 = r.P; t.Width = r.I32(); V("m_Width", t.Width, p0);
            p0 = r.P; t.Height = r.I32(); V("m_Height", t.Height, p0);
            p0 = r.P; t.CompleteImageSize = r.U32(); V("m_CompleteImageSize", t.CompleteImageSize, p0);
            p0 = r.P; t.TextureFormat = r.I32(); V("m_TextureFormat", t.TextureFormat, p0);
            p0 = r.P; t.MipCount = r.I32(); V("m_MipCount", t.MipCount, p0);
            p0 = r.P; t.IsReadable = r.U8() != 0; V("m_IsReadable", t.IsReadable, p0);
            p0 = r.P; t.IgnoreMasterTextureLimit = r.U8() != 0; V("m_IgnoreMasterTextureLimit", t.IgnoreMasterTextureLimit, p0);
            p0 = r.P; t.StreamingMipmaps = r.U8() != 0; V("m_StreamingMipmaps", t.StreamingMipmaps, p0);
            Align(r);
            if (!r.Can(4)) { t.Error = "streamingMipmapsPriority"; return t; }
            p0 = r.P; t.StreamingMipmapsPriority = r.I32(); V("m_StreamingMipmapsPriority", t.StreamingMipmapsPriority, p0);
            if (!r.Can(8)) { t.Error = "imageCount/dimension"; return t; }
            p0 = r.P; t.ImageCount = r.I32(); V("m_ImageCount", t.ImageCount, p0);
            p0 = r.P; t.TextureDimension = r.I32(); V("m_TextureDimension", t.TextureDimension, p0);

            if (!r.Can(24)) { t.Error = "GLTextureSettings"; return t; }
            p0 = r.P; t.FilterMode = r.I32(); V("m_FilterMode", t.FilterMode, p0);
            p0 = r.P; t.Aniso = r.I32(); V("m_Aniso", t.Aniso, p0);
            p0 = r.P; t.MipBias = BitConverter.ToSingle(b, r.P); r.P += 4; V("m_MipBias", t.MipBias, p0);
            p0 = r.P; t.WrapU = r.I32(); V("m_WrapU", t.WrapU, p0);
            p0 = r.P; t.WrapV = r.I32(); V("m_WrapV", t.WrapV, p0);
            p0 = r.P; t.WrapW = r.I32(); V("m_WrapW", t.WrapW, p0);

            if (!r.Can(8)) { t.Error = "lightmap/colorspace"; return t; }
            p0 = r.P; t.LightmapFormat = r.I32(); V("m_LightmapFormat", t.LightmapFormat, p0);
            p0 = r.P; t.ColorSpace = r.I32(); V("m_ColorSpace", t.ColorSpace, p0);
            // m_PlatformBlob skipped: version < 2020.2

            if (!r.Can(4)) { t.Error = "image_data_size"; return t; }
            p0 = r.P; t.ImageDataSizeField = r.I32(); V("image_data_size", t.ImageDataSizeField, p0);

            // Corrected from an earlier hypothesis (see 14 SS7 for the correction record): the raw pixel
            // array, length = image_data_size, is inline HERE when non-zero, and the StreamingInfo trailer
            // (offset, size, path) follows it -- not the reverse. Falsified by a "streamingInfo-path" parse
            // failure whose next bytes decoded as plausible RGBA32 pixel values for a 40x18/fmt=4 texture
            // (2880 bytes = 40*18*4, matching image_data_size exactly).
            if (t.ImageDataSizeField > 0)
            {
                if (!r.Can(t.ImageDataSizeField)) { t.Error = "inline-pixel-data"; return t; }
                r.P += t.ImageDataSizeField;
            }

            if (!r.Can(8)) { t.Error = "streamingInfo-fixed"; return t; }
            int preStreamPos = r.P;
            t.StreamOffset = r.U32();   // version < 2020: uint32, not int64
            t.StreamSize = r.U32();
            var path = ReadAlignedString(r, (int)objEnd);
            if (path == null)
            {
                t.Error = "streamingInfo-path";
                t.ParseEnd = preStreamPos;   // stash for diagnostics
                return t;
            }
            t.StreamPath = path;
            t.Streamed = path.Length > 0;
            t.ParseEnd = r.P;
        }
        catch (Exception ex) { t.Error = ex.GetType().Name; }
        return t;
    }
}

static class Texture2DMode
{
    // Unity's public TextureFormat enum -- a small, known set. Used only as a plausibility
    // check (is the decoded value one Unity could actually emit), not as ground truth.
    static readonly HashSet<int> KnownFormats = new(){
        1,2,3,4,5,7,9,10,11,12,13,14,15,16,17,18,19,20,22,24,25,26,27,28,29,30,31,32,33,34,35,36,37,38,39,
        41,42,43,44,45,46,47,48,49,50,51,52,53,54,55,56,57,60,61,62,63,64,65,66,67,68,69,70,71,72,73,
        74,75,76,77,78,79,80,81,82,83,84,85,86,87,88,89,90,96,97,98,99,100,101,102,103,104,105,106,107,
        108,109,110,111,112
    };

    public static void RunVerbose(string[] files, string fileMatch, string nameMatch)
    {
        foreach (var f in files)
        {
            if (!Path.GetFileName(f).Equals(fileMatch, StringComparison.OrdinalIgnoreCase)) continue;
            var b = File.ReadAllBytes(f);
            var pf = SerializedFileParser.Parse(b);
            if (pf.Error != null) { Console.WriteLine($"parse error: {pf.Error}"); return; }
            foreach (var o in pf.Objects)
            {
                if (o.TypeId < 0 || o.TypeId >= pf.Types.Count) continue;
                if (pf.Types[o.TypeId].ClassId != 28) continue;
                long objStart = pf.H.DataOffset + o.ByteOffset;
                long objEnd = objStart + o.ByteSize;
                // peek name first without verbose to filter
                var probe = Tex2DParser.Parse(b, objStart, objEnd);
                if (probe.Name != nameMatch) continue;
                Console.WriteLine($"=== pathId={o.PathId} objStart={objStart} objEnd={objEnd} (byteSize={o.ByteSize}) ===");
                Tex2DParser.Parse(b, objStart, objEnd, verbose: true);
                return;
            }
            Console.WriteLine($"no Texture2D named \"{nameMatch}\" found in {fileMatch}");
        }
    }

    // UnityEngine.TextureFormat, from Unity's own published source (github.com/Unity-Technologies/
    // UnityCsReference, GraphicsEnums.cs) -- public Unity engine API, not the game's own code. [P] until
    // corpus-validated by ResSCheck below.
    static readonly Dictionary<int,string> FormatNames = new(){
        {1,"Alpha8"},{2,"ARGB4444"},{3,"RGB24"},{4,"RGBA32"},{5,"ARGB32"},{7,"RGB565"},{9,"R16"},
        {10,"DXT1"},{12,"DXT5"},{13,"RGBA4444"},{14,"BGRA32"},{15,"RHalf"},{16,"RGHalf"},{17,"RGBAHalf"},
        {18,"RFloat"},{19,"RGFloat"},{20,"RGBAFloat"},{21,"YUY2"},{22,"RGB9e5Float"},
        {24,"BC6H"},{25,"BC7"},{26,"BC4"},{27,"BC5"},{28,"DXT1Crunched"},{29,"DXT5Crunched"},
    };
    static readonly Dictionary<int,int> BppUncompressed = new(){
        {1,1},{2,2},{3,3},{4,4},{5,4},{7,2},{9,2},{13,2},{14,4},{15,2},{16,4},{17,8},{18,4},{19,8},{20,16},{21,2},{22,4},
    };
    static readonly Dictionary<int,int> BytesPerBlock4x4 = new(){
        {10,8},{12,16},{24,16},{25,16},{26,8},{27,16},
    };
    static readonly HashSet<int> Crunched = new(){28,29};

    static long ComputeMipChainBytes(int fmt, int width, int height, int mipCount)
    {
        long total = 0;
        for (int i = 0; i < mipCount; i++)
        {
            int w = Math.Max(1, width >> i), h = Math.Max(1, height >> i);
            if (BppUncompressed.TryGetValue(fmt, out var bpp)) total += (long)w * h * bpp;
            else if (BytesPerBlock4x4.TryGetValue(fmt, out var bpb)) total += (long)((w + 3) / 4) * ((h + 3) / 4) * bpb;
            else return -1;   // unhandled format (e.g. crunched -- size isn't predictable from dims)
        }
        return total;
    }

    public static void NamesForPathIds(string[] files, HashSet<long> pathIds)
    {
        foreach (var f in files)
        {
            var b = File.ReadAllBytes(f);
            var pf = SerializedFileParser.Parse(b);
            if (pf.Error != null) continue;
            foreach (var o in pf.Objects)
            {
                if (!pathIds.Contains(o.PathId)) continue;
                if (o.TypeId < 0 || o.TypeId >= pf.Types.Count || pf.Types[o.TypeId].ClassId != 28) continue;
                long objStart = pf.H.DataOffset + o.ByteOffset;
                var t = Tex2DParser.Parse(b, objStart, objStart + o.ByteSize);
                Console.WriteLine($"{Path.GetFileName(f)}: pathId={o.PathId} name=\"{t.Name}\" {t.Width}x{t.Height} fmt={t.TextureFormat}");
            }
        }
    }

    public static void FormatTally(string[] files)
    {
        var tally = new Dictionary<int,int>();
        foreach (var f in files)
        {
            var b = File.ReadAllBytes(f);
            var pf = SerializedFileParser.Parse(b);
            if (pf.Error != null) continue;
            foreach (var o in pf.Objects)
            {
                if (o.TypeId < 0 || o.TypeId >= pf.Types.Count) continue;
                if (pf.Types[o.TypeId].ClassId != 28) continue;
                long objStart = pf.H.DataOffset + o.ByteOffset;
                var t = Tex2DParser.Parse(b, objStart, objStart + o.ByteSize);
                if (t.Error != null) continue;
                tally[t.TextureFormat] = tally.TryGetValue(t.TextureFormat, out var c) ? c + 1 : 1;
            }
        }
        foreach (var kv in tally.OrderByDescending(x => x.Value))
            Console.WriteLine($"fmt={kv.Key,-4} count={kv.Value}");
    }

    public static void ResSCheck(string[] files)
    {
        int streamedTotal = 0, sizeFieldsAgree = 0, boundsOk = 0, formulaMatch = 0, formulaAttempted = 0;
        int crunchedSeen = 0, unknownFmtNoFormula = 0, nonDegenerateChecked = 0, nonDegenerate = 0;
        var lengthCache = new Dictionary<string,long>();
        var mismatches = new List<string>();
        var missingStream = new List<string>();
        var degenerate = new List<string>();
        foreach (var f in files)
        {
            var dir = Path.GetDirectoryName(f)!;
            var b = File.ReadAllBytes(f);
            var pf = SerializedFileParser.Parse(b);
            if (pf.Error != null) continue;
            foreach (var o in pf.Objects)
            {
                if (o.TypeId < 0 || o.TypeId >= pf.Types.Count) continue;
                if (pf.Types[o.TypeId].ClassId != 28) continue;
                long objStart = pf.H.DataOffset + o.ByteOffset;
                var t = Tex2DParser.Parse(b, objStart, objStart + o.ByteSize);
                if (t.Error != null || !t.Streamed) continue;
                streamedTotal++;

                if (t.StreamSize == t.CompleteImageSize) sizeFieldsAgree++;

                var streamFile = Path.Combine(dir, t.StreamPath);
                if (!lengthCache.TryGetValue(streamFile, out var len))
                {
                    len = File.Exists(streamFile) ? new FileInfo(streamFile).Length : -1;
                    lengthCache[streamFile] = len;
                }
                if (len < 0) { missingStream.Add($"{Path.GetFileName(f)}: \"{t.Name}\" -> missing {t.StreamPath}"); continue; }
                if (t.StreamOffset + (long)t.StreamSize <= len) boundsOk++;
                else mismatches.Add($"{Path.GetFileName(f)}: \"{t.Name}\" offset={t.StreamOffset} size={t.StreamSize} exceeds {t.StreamPath} length={len}");

                if (Crunched.Contains(t.TextureFormat)) { crunchedSeen++; continue; }
                var computed = ComputeMipChainBytes(t.TextureFormat, t.Width, t.Height, Math.Max(1, t.MipCount));
                if (computed < 0) { unknownFmtNoFormula++; continue; }
                formulaAttempted++;
                if (computed == t.StreamSize)
                {
                    formulaMatch++;
                    if (nonDegenerateChecked < 200)
                    {
                        nonDegenerateChecked++;
                        var streamBytes = File.ReadAllBytes(streamFile);
                        int from = (int)t.StreamOffset, to = from + Math.Min(4096, (int)t.StreamSize);
                        var distinct = new HashSet<byte>();
                        for (int i = from; i < to; i++) distinct.Add(streamBytes[i]);
                        if (distinct.Count <= 1) degenerate.Add($"{Path.GetFileName(f)}: \"{t.Name}\" first {to - from} bytes all == {(distinct.Count == 1 ? distinct.First() : 0)}");
                        else nonDegenerate++;
                    }
                }
                else mismatches.Add($"{Path.GetFileName(f)}: \"{t.Name}\" fmt={t.TextureFormat} {t.Width}x{t.Height} mips={t.MipCount} computed={computed} streamSize={t.StreamSize}");
            }
        }
        Console.WriteLine($"Streamed Texture2D objects: {streamedTotal}");
        Console.WriteLine($"  StreamingInfo.size == m_CompleteImageSize : {sizeFieldsAgree} of {streamedTotal}");
        Console.WriteLine($"  offset+size within referenced .resS/.resource file length : {boundsOk} of {streamedTotal - missingStream.Count}");
        Console.WriteLine($"  missing referenced stream file : {missingStream.Count}");
        Console.WriteLine($"  crunched formats (no size formula, skipped) : {crunchedSeen}");
        Console.WriteLine($"  unhandled formats (no size formula) : {unknownFmtNoFormula}");
        Console.WriteLine($"  computed mip-chain byte size == StreamingInfo.size, exact : {formulaMatch} of {formulaAttempted}");
        Console.WriteLine($"  non-degenerate bytes at referenced offset (sampled) : {nonDegenerate} of {nonDegenerateChecked}");
        if (mismatches.Count > 0) { Console.WriteLine("\nmismatches:"); foreach (var m in mismatches.Take(20)) Console.WriteLine($"   {m}"); }
        if (missingStream.Count > 0) { Console.WriteLine("\nmissing streams:"); foreach (var m in missingStream.Take(20)) Console.WriteLine($"   {m}"); }
        if (degenerate.Count > 0) { Console.WriteLine("\ndegenerate samples:"); foreach (var m in degenerate.Take(20)) Console.WriteLine($"   {m}"); }
    }

    public static void Run(string[] files, string? which)
    {
        int total = 0, parseOk = 0, tilesExact = 0, formatPlausible = 0, streamed = 0, inline = 0;
        var mismatches = new List<string>();
        var sizeCheck = new List<(string file, Tex2DInfo t, long computed)>();
        var errors = new Dictionary<string,int>();
        var errorExamples = new Dictionary<string,string>();
        foreach (var f in files)
        {
            var b = File.ReadAllBytes(f);
            var pf = SerializedFileParser.Parse(b);
            if (pf.Error != null) continue;
            foreach (var o in pf.Objects)
            {
                if (o.TypeId < 0 || o.TypeId >= pf.Types.Count) continue;
                if (pf.Types[o.TypeId].ClassId != 28) continue;
                long objStart = pf.H.DataOffset + o.ByteOffset;
                long objEnd = objStart + o.ByteSize;
                total++;
                var t = Tex2DParser.Parse(b, objStart, objEnd);
                if (t.Error != null)
                {
                    errors[t.Error] = errors.TryGetValue(t.Error, out var ec) ? ec + 1 : 1;
                    if (!errorExamples.ContainsKey(t.Error))
                    {
                        int at = (int)(t.ParseEnd >= 0 ? t.ParseEnd : objStart);
                        int from = Math.Max(0, at - 16), to = Math.Min(b.Length, at + 32);
                        var sb = new StringBuilder();
                        for (int o2 = from; o2 < to; o2++) { if (o2 == at) sb.Append("|| "); sb.Append(b[o2].ToString("X2") + " "); }
                        errorExamples[t.Error] = $"{Path.GetFileName(f)}: pathId={o.PathId} byteSize={o.ByteSize} name=\"{t.Name}\" w={t.Width} h={t.Height} fmt={t.TextureFormat} @{at}: {sb}";
                    }
                    continue;
                }
                parseOk++;
                bool tileOk = t.ParseEnd == objEnd;
                if (tileOk) tilesExact++; else if (mismatches.Count < 20) mismatches.Add($"{Path.GetFileName(f)}: \"{t.Name}\" end={t.ParseEnd} objEnd={objEnd} diff={objEnd - t.ParseEnd} w={t.Width} h={t.Height} fmt={t.TextureFormat}");
                if (KnownFormats.Contains(t.TextureFormat)) formatPlausible++;
                if (t.Streamed) streamed++; else inline++;

                if (which != null && Path.GetFileName(f).Equals(which, StringComparison.OrdinalIgnoreCase))
                {
                    Console.WriteLine($"\"{t.Name}\" {t.Width}x{t.Height} fmt={t.TextureFormat} mips={t.MipCount} completeImageSize={t.CompleteImageSize} " +
                                       $"streamed={t.Streamed} streamPath=\"{t.StreamPath}\" streamOffset={t.StreamOffset} streamSize={t.StreamSize} " +
                                       $"tileOk={tileOk} (parseEnd={t.ParseEnd} objEnd={objEnd})");
                }
                sizeCheck.Add((Path.GetFileName(f), t, 0));
            }
        }
        Console.WriteLine($"Texture2D objects found: {total}");
        Console.WriteLine($"  parsed without structural error : {parseOk}");
        Console.WriteLine($"  parse lands exactly on object end (tiling oracle) : {tilesExact} of {parseOk}");
        Console.WriteLine($"  m_TextureFormat is a known enum value : {formatPlausible} of {parseOk}");
        Console.WriteLine($"  externally streamed (.resS/.resource) : {streamed}    inline : {inline}");
        if (mismatches.Count > 0)
        {
            Console.WriteLine("\nmismatch examples:");
            foreach (var m in mismatches) Console.WriteLine($"   {m}");
        }
        if (errors.Count > 0)
        {
            Console.WriteLine("\nstructural parse errors:");
            foreach (var kv in errors.OrderByDescending(x => x.Value))
                Console.WriteLine($"   {kv.Key} x{kv.Value}   e.g. {errorExamples[kv.Key]}");
        }
    }
}
