// Probes Unity SerializedFile-format main data files (KSP_x64_Data/*.assets, level*, globalgamemanagers,
// resources.assets), as distinct from the UnityFS AssetBundle format already documented in doc 08.
// Not a game loader; an instrument for deriving the spec that will live in format-docs/09-*.md.
using System.Text;

class BE
{
    public byte[] B; public int P;
    public BE(byte[] b, int p = 0) { B = b; P = p; }
    public uint U32() { uint v = (uint)(B[P] << 24 | B[P + 1] << 16 | B[P + 2] << 8 | B[P + 3]); P += 4; return v; }
    public byte U8() => B[P++];
    public string CStr() { int s = P; while (P < B.Length && B[P] != 0) P++; var r = Encoding.ASCII.GetString(B, s, P - s); P++; return r; }
}

class LE
{
    public byte[] B; public int P;
    public LE(byte[] b, int p = 0) { B = b; P = p; }
    public uint U32() { var v = BitConverter.ToUInt32(B, P); P += 4; return v; }
    public int I32() { var v = BitConverter.ToInt32(B, P); P += 4; return v; }
    public long I64() { var v = BitConverter.ToInt64(B, P); P += 8; return v; }
    public short I16() { var v = BitConverter.ToInt16(B, P); P += 2; return v; }
    public byte U8() => B[P++];
    public bool Can(int n) => P + n <= B.Length;
    public string CStr() { int s = P; while (P < B.Length && B[P] != 0) P++; var r = Encoding.ASCII.GetString(B, s, P - s); P++; return r; }
}

class Header
{
    public uint MetadataSize, FileSize, Version, DataOffset;
    public byte Endianness;
    public string UnityVersion = "";
    public int TargetPlatform;
    public bool EnableTypeTree;
    public int TypeCount;
    public int TypeTableStart;   // offset where per-type entries begin

    public static Header Read(byte[] b)
    {
        var r = new BE(b, 0);
        var h = new Header
        {
            MetadataSize = r.U32(),
            FileSize = r.U32(),
            Version = r.U32(),
            DataOffset = r.U32(),
        };
        h.Endianness = r.U8();
        r.P += 3;   // reserved
        h.UnityVersion = r.CStr();
        var le = new LE(b, r.P);
        h.TargetPlatform = le.I32();
        h.EnableTypeTree = le.U8() != 0;
        h.TypeCount = le.I32();
        h.TypeTableStart = le.P;
        return h;
    }
}

class TypeEntry
{
    public int ClassId;
    public bool IsStrippedType;
    public short ScriptTypeIndex;
    public byte[]? ScriptId;   // 16 bytes, only for classId < 0 or == 114 (MonoBehaviour)
    public byte[] OldTypeHash = Array.Empty<byte>();   // 16 bytes
}

static class Types
{
    // Public, Unity-engine-owned class IDs (documented in Unity's own scripting API,
    // "Class ID Reference") -- not derived from the game's decompiled source, and used
    // here the same way doc 08 uses public knowledge of the UnityFS container format.
    public static readonly Dictionary<int, string> Known = new()
    {
        {1,"GameObject"},{4,"Transform"},{21,"Material"},{23,"MeshRenderer"},{25,"Renderer"},
        {28,"Texture2D"},{33,"MeshFilter"},{43,"Mesh"},{48,"Shader"},{83,"AudioClip"},
        {114,"MonoBehaviour"},{115,"MonoScript"},{128,"Font"},{142,"AssetBundle"},
        {156,"TerrainData"},{213,"Sprite"},{224,"RectTransform"},
        // Added for doc 17: the collider/animation/renderer classes that actually occur in the
        // ground-facility subtrees. Same provenance as the rows above -- Unity's public Class ID
        // Reference, not this corpus, hence [P] in the document until independently corroborated.
        {20,"Camera"},{49,"TextAsset"},{54,"Rigidbody"},{64,"MeshCollider"},{65,"BoxCollider"},
        {74,"AnimationClip"},{81,"AudioListener"},{82,"AudioSource"},{95,"Animator"},{108,"Light"},
        {111,"Animation"},{120,"LineRenderer"},{135,"SphereCollider"},{136,"CapsuleCollider"},
        {137,"SkinnedMeshRenderer"},{198,"ParticleSystem"},{199,"ParticleSystemRenderer"},
    };
}

static class Program
{
    static void Main(string[] args)
    {
        if (args.Length < 1)
        {
            Console.Error.WriteLine("usage: assetprobe <path-to-file-or-KSP_x64_Data-dir> [mode]");
            Console.Error.WriteLine("  modes: header (default)  typeraw  objects  strings <needle>");
            Environment.Exit(2);
        }
        // Every number this tool prints is evidence quoted in a specification, so formatting must not depend
        // on the operator's machine locale -- on a Norwegian-locale host "-593738.2" printed as "-593738,2",
        // which is indistinguishable from a two-component tuple in the tree output.
        System.Globalization.CultureInfo.DefaultThreadCurrentCulture = System.Globalization.CultureInfo.InvariantCulture;
        System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.InvariantCulture;

        string target = args[0];
        string mode = args.Length > 1 ? args[1] : "header";

        var files = Directory.Exists(target)
            ? Directory.GetFiles(target, "*", SearchOption.TopDirectoryOnly)
                .Where(f => !f.EndsWith(".resS") && !f.EndsWith(".resource") && !Path.GetFileName(f).Contains('.'))
                .Concat(Directory.GetFiles(target, "*.assets"))
                .Distinct().OrderBy(f => f).ToArray()
            : new[] { target };

        if (mode == "header") { foreach (var f in files) PrintHeader(f); return; }
        if (mode == "typeraw") { TypeRaw(files, args.Length > 2 ? args[2] : null); return; }
        if (mode == "typewalk") { TypeWalk(files, args.Length > 2 ? args[2] : null); return; }
        if (mode == "objects") { Objects.Run(files, args.Length > 2 ? args[2] : null); return; }
        if (mode == "strings") { Strings.Run(files, args.Length > 2 ? args[2] : "Kerbin"); return; }
        if (mode == "correlate") { Correlate.Run(files, args.Length > 2 ? args[2] : "Kerbin"); return; }
        if (mode == "names") { NamedObjects.Run(files, args.Length > 2 ? int.Parse(args[2]) : 28, args.Length > 3 ? args[3] : null); return; }
        if (mode == "texture2d") { Texture2DMode.Run(files, args.Length > 2 ? args[2] : null); return; }
        if (mode == "texture2dv") { Texture2DMode.RunVerbose(files, args[2], args[3]); return; }
        if (mode == "fmttally") { Texture2DMode.FormatTally(files); return; }
        if (mode == "resscheck") { Texture2DMode.ResSCheck(files); return; }
        if (mode == "gameobject") { GameObjectMode.Run(files, args.Length > 2 ? args[2] : null); return; }
        if (mode == "components") { GameObjectMode.Components(files, args.Length > 2 ? args[2] : ""); return; }
        if (mode == "scriptowners") { GameObjectMode.ScriptIdOwners(files, args[2]); return; }
        if (mode == "scanpptr") { GameObjectMode.ScanPPtr(files, args[2]); return; }
        if (mode == "namesforpaths") { Texture2DMode.NamesForPathIds(files, args[2].Split(',').Select(long.Parse).ToHashSet()); return; }
        if (mode == "monobase") { MonoBehaviourBaseMode.Run(files); return; }
        if (mode == "scriptbases") { MonoBehaviourBaseMode.ScriptIdBases(files, args[2]); return; }
        if (mode == "diffcustom") { ByteDiffMode.DiffCustomData(files, args[2]); return; }
        if (mode == "scandoubles")
        {
            NumericScanMode.ScanDoubles(files, args[2], double.Parse(args[3]), double.Parse(args[4]));
            return;
        }
        if (mode == "finduniqueperbody")
        {
            NumericScanMode.FindUniquePerBody(files, args[2], args.Length > 3 ? int.Parse(args[3]) : 10);
            return;
        }
        if (mode == "fxprefabs") { FxPrefabs.Run(files, args[2]); return; }
        if (mode == "transform") { TransformMode.Run(files); return; }
        if (mode == "atmovisual") { AtmoVisual.Run(files, args.Length > 2 ? args[2] : "336B6C216939DF4710FA42DF36EECF85", args.Length > 3 ? args[3] : "6BC69BCE55E9D444B0588E4B1BF2B148"); return; }
        if (mode == "matsbyshader") { MaterialMode.ByShader(files, args[2], args[3].Split(',').Select(long.Parse).ToHashSet()); return; }
        if (mode == "matone") { MaterialMode.One(files, args[2], args[3].Split(',').Select(long.Parse).ToHashSet()); return; }
        if (mode == "resolveshaders") { MaterialMode.ResolveShaders(files, args[2].Split(',').Select(long.Parse).ToHashSet()); return; }
        if (mode == "shadertally") { MaterialMode.TallyShaders(files); return; }
        if (mode == "materialdebug") { MaterialMode.Debug(files, args.Length > 2 ? int.Parse(args[2]) : 10); return; }
        if (mode == "scaledspacechain") { MaterialMode.ResolveScaledSpaceChain(files, args[2]); return; }
        // doc 14 SS7.18: m_SavedProperties layout validation, and the texture-location census it enables.
        if (mode == "matprops") { MaterialSavedMode.Props(files, args.Length > 2 ? args[2] : null); return; }
        if (mode == "mattex") { MaterialSavedMode.TexCensus(files, args.Length > 2 && args[2] == "facility", args.Length > 3 ? args[3] : "sharedassets9.assets"); return; }
        if (mode == "dxtpeek")
        {
            DxtPeek.PeekTexture(target, args[2], args[3], args.Length > 4 ? int.Parse(args[4]) : 8);
            return;
        }
        if (mode == "hexat") { MaterialMode.HexAt(files, args[2], long.Parse(args[3]), args.Length > 4 ? int.Parse(args[4]) : 32); return; }
        if (mode == "ancestry") { PqsProbe.Ancestry(files, args[2]); return; }
        if (mode == "atmocurve")
        {
            AtmoCurve.Run(files, args.Length > 2 ? args[2] : AtmoCurve.CelestialBodyScriptId, args.Length > 3 ? args[3] : null);
            return;
        }
        if (mode == "curvescan")
        {
            CurveScan.Run(files, args.Length > 2 ? args[2] : AtmoCurve.CelestialBodyScriptId, args.Length > 3 ? args[3] : null);
            return;
        }
        if (mode == "blobprobe") { BlobProbe.Run(files, args[2], long.Parse(args[3]), args.Length > 4 ? int.Parse(args[4]) : 64); return; }
        if (mode == "blobchannels") { BlobChannels.Run(files, args[2], long.Parse(args[3]), int.Parse(args[4]), int.Parse(args[5])); return; }
        if (mode == "objat") { ObjAt.Run(files, args[2], args[3].Split(',').Select(long.Parse)); return; }
        if (mode == "biomemaps") { BiomeMaps.Run(files, args[2], args.Length > 3 ? args[3] : null); return; }
        if (mode == "biomealign") { BiomeAlign.Run(args[2], args[3], args[4], args[5], args[6].Split(',')); return; }
        if (mode == "mapassets") { MapAssets.Run(files, args[2]); return; }
        if (mode == "decaldump") { Decal.Dump(files, args[2]); return; }
        if (mode == "objstrings") { ObjFields.Strings(files, args[2], long.Parse(args[3]), args.Length > 4 ? int.Parse(args[4]) : 3); return; }
        if (mode == "objrgb") { ObjFields.Rgb(files, args[2], long.Parse(args[3]), args.Length > 4 ? int.Parse(args[4]) : 4); return; }
        if (mode == "objfloats") { ObjFields.Floats(files, args[2], long.Parse(args[3]), int.Parse(args[4]), int.Parse(args[5])); return; }
        if (mode == "refsto") { MapAssets.RefsTo(files, args[2].Split(',').Select(long.Parse).ToHashSet()); return; }
        if (mode == "pqsbase") { PqsBase.Run(files, args.Length > 2 ? args[2] : "27D4F45C3AD0190BC3F3190912BC1215"); return; }
        if (mode == "customtable")
        {
            PqsProbe.CustomTable(files, args[2], args.Length > 3 ? int.Parse(args[3]) : 1, args.Length > 4 ? int.Parse(args[4]) : 0);
            return;
        }
        if (mode == "refnames") { PqsProbe.RefNames(files, args[2], args.Length > 3 ? int.Parse(args[3]) : 1); return; }
        if (mode == "scanstrings")
        {
            StringScanMode.ScanStrings(files, args[2], args.Length > 3 ? int.Parse(args[3]) : 2, args.Length > 4 ? int.Parse(args[4]) : 32);
            return;
        }
        if (mode == "procmods") { if (args[2] == "census") ProcMods.Census(files); else if (args[2] == "goscripts") ProcMods.GoScripts(files, args[3], args[4]); else if (args[2] == "cbspin") ProcMods.CbSpin(files, args.Length > 3 && args[3] == "full"); else if (args[2] == "cbdoubles") ProcMods.CbDoubles(files, double.Parse(args[3]), double.Parse(args[4]), !(args.Length > 5 && args[5] == "all")); else if (args[2] == "bodylist") ProcMods.BodyList(files, args[3]); else if (args[2] == "table") ProcMods.Table(files, args[3], args[4]); else ProcMods.Dump(files, args[2], args.Length > 3 && args[3] != "-" ? args[3] : null, args.Length > 4 ? args[4] : "rows"); return; }
        if (mode == "walkchildren")
        {
            TransformMode.WalkChildren(files, args[2], args.Length > 3 ? int.Parse(args[3]) : 3);
            return;
        }
        if (mode == "latlonscan") { KscProbe.LatLonScan(files, args[2], args.Length > 3 ? double.Parse(args[3]) : 90, args.Length > 4 ? double.Parse(args[4]) : 180); return; }
        if (mode == "sitecoords") { KscProbe.SiteCoords(files, args[2]); return; }
        if (mode == "facilitymap") { KscProbe.FacilityMap(files, args[2]); return; }
        if (mode == "radialscan") { KscProbe.RadialScan(files, args[2], args.Length > 3 ? double.Parse(args[3]) : 1e4, args.Length > 4 ? double.Parse(args[4]) : 1e7); return; }
        if (mode == "facilitytally") { KscProbe.FacilityTally(files, args[2], args[3], !(args.Length > 4 && args[4] == "all")); return; }
        if (mode == "numrange") { KscProbe.NumRange(files, double.Parse(args[2]), double.Parse(args[3]), args.Length > 4 && args[4] == "f32"); return; }
        if (mode == "findgo") { KscProbe.FindGo(files, args[2], args.Length > 3 && args[3] == "exact"); return; }
        if (mode == "subtree") { KscProbe.Subtree(files, args[2], long.Parse(args[3]), args.Length > 4 ? int.Parse(args[4]) : 16); return; }
        if (mode == "worldpos") { KscProbe.WorldPos(files, args[2], long.Parse(args[3])); return; }
        if (mode == "meshsizes") { KscProbe.MeshSizes(files, args[2], args.Length > 3 ? args[3] : ""); return; }
        if (mode == "mesh") { MeshMode.Run(files, !(args.Length > 2 && args[2] == "nobbox")); return; }
        if (mode == "meshone") { MeshMode.RunOne(files, args[2], args.Length > 3 ? args[3] : ""); return; }
        if (mode == "meshgap") { MeshMode.Gap(files, args.Length > 2 ? int.Parse(args[2]) : 512); return; }
        if (mode == "meshdigest") { MeshMode.Digest(files); return; }
        if (mode == "meshextern") { MeshMode.Extern(files, args.Length > 2 ? args[2] : null); return; }
        if (mode == "subtreembs") { KscProbe.SubtreeMbs(files, args[2], long.Parse(args[3])); return; }
        if (mode == "externals") { ExternalsMode.Run(files, args.Length > 2 ? args[2] : null); return; }
        if (mode == "extresolve") { ExternalsMode.Resolve(files); return; }
        if (mode == "extlookup") { ExternalsMode.Lookup(files, args[2], int.Parse(args[3]), args[4].Split(',').Select(long.Parse)); return; }
        if (mode == "extrefs") { ExternalsMode.Refs(files, args.Length > 2 ? int.Parse(args[2]) : 0, args.Length > 3 ? args[3] : null); return; }
        if (mode == "extmesh") { ExternalsMode.MeshRefs(files, args[2], args[3]); return; }
        if (mode == "renderer") { RendererMode.Run(files, args.Length > 2 ? int.Parse(args[2]) : 23); return; }
        if (mode == "rendererksc") { RendererMode.Ksc(files, args[2], args.Length > 3 ? args[3] : "(Level[0-9]+$|_lvl[0-9]+$)"); return; }
        if (mode == "rendererhex") { RendererMode.Hex(files, args[2], long.Parse(args[3])); return; }
        if (mode == "collider") { ColliderMode.Run(files); return; }
        if (mode == "skinnedtail") { SkinnedTailMode.Run(files); return; }
        if (mode == "skinnedtailksc") { SkinnedTailMode.Ksc(files, args[2], args.Length > 3 ? args[3] : "(Level[0-9]+$|_lvl[0-9]+$)"); return; }
        if (mode == "skinnedtailhex") { SkinnedTailMode.Hex(files, args[2], long.Parse(args[3])); return; }

        // doc 14 SS7.20 / doc 08 SS2.2: AudioClip layout and the FSB5 banks its pointers land in.
        if (mode == "animclip") { AnimClipMode.Run(files, args.Length > 2 ? args[2] : null); return; }
        if (mode == "animbind") { AnimBindMode.Run(files, args[2], long.Parse(args[3]), args.Length > 4 && args[4] == "v"); return; }
        if (mode == "mecbind") { MecBindMode.Run(files, args[2], args.Length > 3 && args[3] == "v"); return; }
        if (mode == "mecvalues") { MecValuesMode.Run(files, args.Length > 2 && args[2] == "v"); return; }
        if (mode == "clipkeys") { AmbientCrew.ClipKeys(files, args[2], long.Parse(args[3])); return; }
        if (mode == "ambientcrew") { AmbientCrew.Run(files, args[2], args[3]); return; }
        if (mode == "animatorscan") { AnimatorScanMode.Run(files, args[2]); return; }
        if (mode == "animcomp") { CrewFigure.RunAnimComp(files, args.Length > 2 ? args[2] : null); return; }
        if (mode == "audioclip") { AudioClipMode.Run(files); return; }
        if (mode == "audiorefs") { AudioRefs.Run(files); return; }
        if (mode == "audiores") { AudioClipMode.Run2(files, args.Length > 2 && args[2] == "list"); return; }
        if (mode == "audioone") { AudioClipMode.One(files, args[2]); return; }
        if (mode == "audioscan") { AudioClipMode.Scan(files, args[2]); return; }
        if (mode == "scanpptrpath")
        {
            int cid = int.Parse(args[2]);
            var ids = args[3].Split(',').Select(long.Parse).ToHashSet();
            int? onlyRef = args.Length > 4 ? int.Parse(args[4]) : null;
            GameObjectMode.ScanPPtrForPathIds(files, cid, ids, onlyRef);
            return;
        }
    }

    static void PrintHeader(string f)
    {
        var b = File.ReadAllBytes(f);
        var h = Header.Read(b);
        bool sizeOk = h.FileSize == (uint)b.Length;
        Console.WriteLine($"{Path.GetFileName(f),-28} len={b.Length,-12} metadataSize={h.MetadataSize,-8} fileSize={h.FileSize,-10} " +
                           $"[{(sizeOk ? "OK" : "MISMATCH")}] version={h.Version} dataOffset={h.DataOffset} endian={h.Endianness} " +
                           $"unity=\"{h.UnityVersion}\" platform={h.TargetPlatform} enableTypeTree={h.EnableTypeTree} typeCount={h.TypeCount}");
    }

    static void TypeWalk(string[] files, string? which)
    {
        var f = which != null ? files.First(x => Path.GetFileName(x).Equals(which, StringComparison.OrdinalIgnoreCase)) : files[0];
        var b = File.ReadAllBytes(f);
        var h = Header.Read(b);
        Console.WriteLine($"file={Path.GetFileName(f)} typeTableStart={h.TypeTableStart} typeCount={h.TypeCount}");
        var le = new LE(b, h.TypeTableStart);
        for (int i = 0; i < h.TypeCount; i++)
        {
            int start = le.P;
            int classId = le.I32();
            byte stripped = le.U8();
            short scriptIdx = le.I16();
            string extra = "";
            if (classId == 114)
            {
                var hash16 = new byte[16]; Array.Copy(b, le.P, hash16, 0, 16); le.P += 16;
                extra = " scriptId=" + BitConverter.ToString(hash16).Replace("-", "");
            }
            var oldHash = new byte[16]; Array.Copy(b, le.P, oldHash, 0, 16); le.P += 16;
            Console.WriteLine($"  [{i,3}] @{start,-7} classId={classId,-8} stripped={stripped} scriptIdx={scriptIdx,-5}{extra} oldHash={BitConverter.ToString(oldHash).Replace("-","")}");
        }
        Console.WriteLine($"type table ends at {le.P}");
        int objCount = new LE(b, le.P).I32();
        Console.WriteLine($"objectCount field @ {le.P} = {objCount}");
    }

    static void TypeRaw(string[] files, string? which)
    {
        var f = which != null ? files.First(x => Path.GetFileName(x).Equals(which, StringComparison.OrdinalIgnoreCase)) : files[0];
        var b = File.ReadAllBytes(f);
        var h = Header.Read(b);
        Console.WriteLine($"file={Path.GetFileName(f)} typeTableStart={h.TypeTableStart} typeCount={h.TypeCount}");
        var sb = new StringBuilder();
        int from = h.TypeTableStart, to = Math.Min(b.Length, from + 256);
        for (int o = from; o < to; o++)
        {
            if ((o - from) % 16 == 0) { if (o != from) sb.Append('\n'); sb.Append($"{o,7}: "); }
            sb.Append(b[o].ToString("X2")).Append(' ');
        }
        Console.WriteLine(sb.ToString());
    }
}
