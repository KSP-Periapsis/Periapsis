// audiorefs -- which serialized objects point at each AudioClip (doc 29 SS8 Q2, OBS-2026-11-03).
//
// For every AudioClip (classId 83) in the corpus, find every 12-byte PPtr (int32 fileId, int64 pathId) in any
// object of any file that resolves to it: fileId 0 within the clip's own file, or fileId k>0 whose externals
// entry k-1 resolves (ExternalsMode.ResolveExternalPath, the indexing base doc 14 SS7.17 measured) to the clip's
// file. Scanned at 4-byte alignment over every object's bytes. Prints, per hit: referencing file, classId,
// owning GameObject name, for a MonoBehaviour its script's m_Name (MonoScript, classId 115, same file or
// external), and the byte offset of the hit inside the object -- so a fixed-position field (AudioSource
// m_audioClip) can be told from a scan coincidence. Then a census of AudioSource (classId 82) objects whose
// clip slot is null. Statistics and identifiers only; no audio bytes.
using System.Text;

static class AudioRefs
{
    record Clip(string File, long PathId, string Name);

    public static void Run(string[] files)
    {
        string dataDir = Path.GetDirectoryName(Path.GetFullPath(files[0]))!;
        var clips = new Dictionary<(string, long), Clip>();
        var loaded = new Dictionary<string, (byte[] B, ParsedFile Pf)>();

        byte[] Load(string f) => File.ReadAllBytes(f);

        // pass 1: clips
        foreach (var f in files)
        {
            byte[] b; try { b = Load(f); } catch { continue; }
            var pf = SerializedFileParser.Parse(b);
            if (pf.Error != null) continue;
            string fn = Path.GetFileName(f);
            foreach (var o in pf.Objects)
            {
                if (o.TypeId < 0 || o.TypeId >= pf.Types.Count || pf.Types[o.TypeId].ClassId != 83) continue;
                long s = pf.H.DataOffset + o.ByteOffset;
                var a = AudioClipParser.Parse(b, s, s + o.ByteSize);
                clips[(fn, o.PathId)] = new Clip(fn, o.PathId, a.Error == null ? a.Name : "?");
            }
        }
        Console.WriteLine($"AudioClip objects: {clips.Count}");

        // MonoScript names, keyed by (file, pathId), filled lazily
        var scriptName = new Dictionary<(string, long), string>();
        string ScriptName(string file, long pid)
        {
            if (scriptName.TryGetValue((file, pid), out var n)) return n;
            n = "?";
            try
            {
                var b = Load(Path.Combine(dataDir, file));
                var pf = SerializedFileParser.Parse(b);
                var o = pf.Objects.FirstOrDefault(x => x.PathId == pid);
                if (o != null)
                {
                    var r = new LE(b, (int)(pf.H.DataOffset + o.ByteOffset));
                    int len = r.I32();
                    if (len > 0 && len < 256) n = Encoding.ASCII.GetString(b, r.P, len);
                }
            }
            catch { }
            return scriptName[(file, pid)] = n;
        }

        int hits = 0, nullSources = 0, sources = 0;
        var referenced = new HashSet<(string, long)>();
        var nullSourceOwners = new List<string>();
        foreach (var f in files)
        {
            byte[] b; try { b = Load(f); } catch { continue; }
            var pf = SerializedFileParser.Parse(b);
            if (pf.Error != null) continue;
            string fn = Path.GetFileName(f);
            var tail = ExternalsParser.Parse(b, pf);
            var extName = tail.Externals.Select(e => { var p = ExternalsMode.ResolveExternalPath(dataDir, e.PathName); return p == null ? "" : Path.GetFileName(p); }).ToList();
            string? FileFor(int fid) => fid == 0 ? fn : (fid - 1 < extName.Count ? extName[fid - 1] : null);

            var ownerOf = new Dictionary<long, string>();
            var siblings = new Dictionary<long, List<ComponentRef>>();
            var byPid = pf.Objects.ToDictionary(x => x.PathId);
            string SiblingScripts(long pid)
            {
                if (!siblings.TryGetValue(pid, out var comps)) return "";
                var names = new List<string>();
                foreach (var c in comps)
                {
                    if (c.FileId != 0 || !byPid.TryGetValue(c.PathId, out var so) || pf.Types[so.TypeId].ClassId != 114) continue;
                    long ss = pf.H.DataOffset + so.ByteOffset;
                    var mb = MonoBehaviourBaseParser.Parse(b, ss, ss + so.ByteSize);
                    var sf = mb.Error == null ? FileFor(mb.Script.FileId) : null;
                    names.Add(sf == null ? "?" : ScriptName(sf, mb.Script.PathId));
                }
                return string.Join(",", names);
            }
            foreach (var o in pf.Objects)
            {
                if (o.TypeId < 0 || o.TypeId >= pf.Types.Count || pf.Types[o.TypeId].ClassId != 1) continue;
                long gs = pf.H.DataOffset + o.ByteOffset;
                var g = GameObjectParser.Parse(b, gs, gs + o.ByteSize);
                if (g.Error != null) continue;
                foreach (var c in g.Components) if (c.FileId == 0) { ownerOf[c.PathId] = g.Name; siblings[c.PathId] = g.Components; }
            }

            foreach (var o in pf.Objects)
            {
                if (o.TypeId < 0 || o.TypeId >= pf.Types.Count) continue;
                int cls = pf.Types[o.TypeId].ClassId;
                if (cls == 83 || o.ByteSize > 8_000_000) continue;
                int s = (int)(pf.H.DataOffset + o.ByteOffset), e = s + (int)o.ByteSize;
                string owner = ownerOf.GetValueOrDefault(o.PathId, "<none>");
                if (cls == 82)
                {
                    sources++;
                    // AudioSource: m_GameObject(12) m_Enabled(1,align4) m_OutputAudioMixerGroup(12) m_audioClip(12)
                    long cp = BitConverter.ToInt64(b, s + 32);
                    if (cp == 0) { nullSources++; nullSourceOwners.Add($"{fn}:{owner}"); }
                    // m_audioClip at +28; then m_PlayOnAwake(1,align4) +40, m_Volume +44, m_Pitch +48, Loop +52 (public engine layout, AssetStudio)
                    int cfid = BitConverter.ToInt32(b, s + 28);
                    var cf = FileFor(cfid);
                    string cn = cp == 0 ? "<null>" : (cf != null && clips.TryGetValue((cf, cp), out var cc) ? cc.Name : $"?{cfid}:{cp}");
                    Console.WriteLine($"SOURCE	{fn}	GO=\"{owner}\"	clip=\"{cn}\"	playOnAwake={b[s + 40]}	vol={BitConverter.ToSingle(b, s + 44):0.###}	pitch={BitConverter.ToSingle(b, s + 48):0.###}	loop={b[s + 52]}	siblingScripts={SiblingScripts(o.PathId)}");
                }
                string script = "";
                if (cls == 114)
                {
                    var mb = MonoBehaviourBaseParser.Parse(b, s, e);
                    if (mb.Error == null) { var sf = FileFor(mb.Script.FileId); script = sf == null ? "?" : ScriptName(sf, mb.Script.PathId); }
                }
                for (int off = 0; off + 12 <= o.ByteSize; off += 4)
                {
                    int fid = BitConverter.ToInt32(b, s + off);
                    if (fid < 0 || fid > extName.Count) continue;
                    long pid = BitConverter.ToInt64(b, s + off + 4);
                    if (pid == 0) continue;
                    var tf = FileFor(fid);
                    if (tf == null || !clips.TryGetValue((tf, pid), out var clip)) continue;
                    hits++; referenced.Add((tf, pid));
                    if (cls == 147)   // ResourceManager m_Container: pair<string, PPtr>; the key string ends, aligned, at the hit
                        for (int back = 8; back <= 400 && off - back >= 0; back += 4)
                        {
                            int L = BitConverter.ToInt32(b, s + off - back);
                            if (L > 0 && ((L + 3) & ~3) == back - 4) { script = "key=" + Encoding.ASCII.GetString(b, s + off - back + 4, L); break; }
                        }
                    Console.WriteLine($"{fn}\tclass={cls}\tscript={script}\tGO=\"{owner}\"\tpathId={o.PathId}\t+{off}\t-> \"{clip.Name}\" ({tf}:{pid})");
                }
            }
        }
        Console.WriteLine($"\nPPtr hits: {hits}; distinct clips referenced: {referenced.Count} of {clips.Count}");
        Console.WriteLine($"AudioSource objects: {sources}; with null m_audioClip: {nullSources}");
        foreach (var g in nullSourceOwners.GroupBy(x => x).OrderByDescending(g => g.Count())) Console.WriteLine($"   null-clip source  {g.Count(),4}  {g.Key}");
        Console.WriteLine("\nunreferenced clips:");
        foreach (var c in clips.Values.Where(c => !referenced.Contains((c.File, c.PathId))).OrderBy(c => c.Name)) Console.WriteLine($"   {c.File}:{c.PathId}\t\"{c.Name}\"");
    }
}
