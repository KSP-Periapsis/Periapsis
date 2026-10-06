// Part-animation census (doc 02 SS8.10 container; semantics study). Instrument only.
//   dotnet run --project docs/analysis-tools/animcensus -- <GameData-path> <clips.jsonl> [objects.jsonl]
// For every .mu: decodes tag-2 chunks with Periapsis.Data's clean-room reader, then re-reads each chunk's raw
// bytes (anchored by the decoded first clip name + clipCount) to recover the fields that reader skips:
// the 7 x uint32 clip block and the 3 x uint32 per-curve block. Emits one JSON object per clip.
using System.Text; using System.Text.Json; using Periapsis.Data.Model;
var root = args[0]; using var outF = new StreamWriter(args[1]); using var objOut = args.Length > 2 ? new StreamWriter(args[2]) : null;
int files = 0, withAnim = 0, chunks = 0, anchored = 0, clipsN = 0, mismatch = 0, failed = 0;
foreach (var path in Directory.EnumerateFiles(root, "*.mu", SearchOption.AllDirectories).OrderBy(p => p, StringComparer.Ordinal))
{
    files++; var rel = Path.GetRelativePath(root, path).Replace(Path.DirectorySeparatorChar, '/');
    ModelExtract ex; try { ex = MuMeshExtractor.ExtractFile(path); } catch { failed++; continue; }
    if (objOut != null)
    {
        var names = new List<string>(); var paths = new List<string>(); var trs = new List<float[]>();
        void W(ObjectNode? n, string p) { if (n == null) return; var cp = string.IsNullOrEmpty(p) ? n.Name : p + "/" + n.Name; names.Add(n.Name); paths.Add(cp); trs.Add(n.Position.Concat(n.Rotation).Concat(n.Scale).ToArray()); foreach (var c in n.Children) W(c, cp); } W(ex.RootObject, "");
        objOut.WriteLine(JsonSerializer.Serialize(new { file = rel, objects = names, paths, trs, clipFile = ex.Animations.Count > 0 }));
    }
    if (ex.Animations.Count == 0) continue;
    withAnim++; var bytes = File.ReadAllBytes(path); int searchFrom = 0;
    foreach (var anim in ex.Animations)
    {
        chunks++;
        int at = Anchor(bytes, anim, searchFrom);
        List<(uint[] meta, List<uint[]> trip)>? raw = null;
        if (at >= 0) { raw = ParseRaw(bytes, at, anim, out int end); if (raw != null) { anchored++; searchFrom = end; } }
        for (int ci = 0; ci < anim.Clips.Count; ci++)
        {
            var c = anim.Clips[ci]; clipsN++;
            var curves = c.Curves.Select((cv, k) => new
            {
                path = cv.TargetPath, prop = cv.Property, keys = cv.Keys.Count,
                t0 = cv.Keys.Count > 0 ? cv.Keys[0].Time : 0, t1 = cv.Keys.Count > 0 ? cv.Keys[^1].Time : 0,
                v0 = cv.Keys.Count > 0 ? cv.Keys[0].Value : 0, v1 = cv.Keys.Count > 0 ? cv.Keys[^1].Value : 0,
                tm = cv.Keys.Select(x => x.TangentMode).Distinct().OrderBy(x => x).ToArray(),
                trip = raw?[ci].trip[k],
            }).ToArray();
            outF.WriteLine(JsonSerializer.Serialize(new { file = rel, clip = c.Name, isDefault = c.Name == anim.DefaultClipName, defaultClip = anim.DefaultClipName,
                duration = c.Duration, ownerPath = anim.OwnerPath, meta = raw?[ci].meta, curves }));
        }
    }
}
Console.WriteLine($"mu files {files}, failed {failed}, with animation {withAnim}, tag-2 chunks {chunks}, raw-anchored {anchored}, clips {clipsN}");
return 0;

static int Anchor(byte[] b, ModelAnimation a, int from)
{
    if (a.Clips.Count == 0) return -1;
    var name = Enc(a.Clips[0].Name);
    for (int i = Math.Max(from, 4); i + name.Length <= b.Length; i++)
    {
        if (!b.AsSpan(i, name.Length).SequenceEqual(name)) continue;
        if (BitConverter.ToUInt32(b, i - 4) != a.Clips.Count) continue;
        if (i + name.Length + 32 > b.Length) continue;
        if (BitConverter.ToUInt32(b, i + name.Length + 28) != a.Clips[0].Curves.Count) continue;
        return i - 4;
    }
    return -1;
}
static byte[] Enc(string s) { var ms = new List<byte>(); uint v = (uint)s.Length; while (v >= 0x80) { ms.Add((byte)(v | 0x80)); v >>= 7; } ms.Add((byte)v); ms.AddRange(Encoding.ASCII.GetBytes(s)); return ms.ToArray(); }
static List<(uint[] meta, List<uint[]> trip)>? ParseRaw(byte[] b, int p, ModelAnimation a, out int end)
{
    end = p; var res = new List<(uint[], List<uint[]>)>();
    uint U() { var v = BitConverter.ToUInt32(b, p); p += 4; return v; }
    string S() { int len = 0, sh = 0; byte x; do { x = b[p++]; len |= (x & 0x7F) << sh; sh += 7; } while ((x & 0x80) != 0); var s = Encoding.ASCII.GetString(b, p, len); p += len; return s; }
    try
    {
        if (U() != a.Clips.Count) return null;
        foreach (var c in a.Clips)
        {
            if (S() != c.Name) return null;
            var meta = new uint[7]; for (int i = 0; i < 7; i++) meta[i] = U();
            if (U() != c.Curves.Count) return null;
            var trips = new List<uint[]>();
            foreach (var cv in c.Curves)
            {
                if (S() != cv.TargetPath || S() != cv.Property) return null;
                trips.Add(new[] { U(), U(), U() });
                uint k = U(); if (k != cv.Keys.Count) return null; p += (int)k * 20;
            }
            res.Add((meta, trips));
        }
        end = p; return res;
    }
    catch { return null; }
}
