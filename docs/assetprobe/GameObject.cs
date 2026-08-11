// GameObject field layout for Unity 2019.4.18f1, SerializedFile version 21 (this corpus, doc 14 SS3).
// Layout sourced from AssetRipper/TypeTreeDumps (github.com/AssetRipper/TypeTreeDumps), an independent,
// public archive of Unity's own struct layouts, exact version match (2019.4.18f1). Same provenance category
// doc 14 SS7.3 already uses for Texture2D: Unity engine documentation, not the game's own code. Every claim
// below is separately validated against this corpus's actual bytes (SS4 GameObject validation), not assumed.
using System.Text;

class ComponentRef
{
    public int FileId;
    public long PathId;
}

class GameObjectInfo
{
    public List<ComponentRef> Components = new();
    public uint Layer;
    public string Name = "";
    public ushort Tag;
    public bool IsActive;
    public long ParseEnd = -1;
    public string? Error;
}

static class GameObjectParser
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

    public static GameObjectInfo Parse(byte[] b, long objStart, long objEnd)
    {
        var g = new GameObjectInfo();
        try
        {
            var r = new LE(b, (int)objStart);
            if (!r.Can(4)) { g.Error = "componentCount"; return g; }
            int count = r.I32();
            if (count < 0 || count > 64) { g.Error = "componentCount-implausible"; return g; }
            for (int i = 0; i < count; i++)
            {
                if (!r.Can(12)) { g.Error = "componentPair"; return g; }
                var c = new ComponentRef { FileId = r.I32(), PathId = r.I64() };
                g.Components.Add(c);
            }
            if (!r.Can(4)) { g.Error = "layer"; return g; }
            g.Layer = r.U32();
            var name = ReadAlignedString(r, (int)objEnd);
            if (name == null) { g.Error = "name"; return g; }
            g.Name = name;
            if (!r.Can(3)) { g.Error = "tag/isActive"; return g; }
            g.Tag = (ushort)r.I16();
            g.IsActive = r.U8() != 0;
            g.ParseEnd = r.P;
        }
        catch (Exception ex) { g.Error = ex.GetType().Name; }
        return g;
    }
}

static class GameObjectMode
{
    public static void Run(string[] files, string? which)
    {
        int total = 0, parseOk = 0, tilesExact = 0;
        int compRefsTotal = 0, compRefsInternal = 0, compRefsResolve = 0, firstIsTransform = 0, hasAnyComponent = 0;
        var mismatches = new List<string>();
        var errors = new Dictionary<string,int>();
        var errorExamples = new Dictionary<string,string>();
        var diffHist = new Dictionary<long,int>();
        foreach (var f in files)
        {
            var b = File.ReadAllBytes(f);
            var pf = SerializedFileParser.Parse(b);
            if (pf.Error != null) continue;
            var byPathId = pf.Objects.ToDictionary(o => o.PathId);
            foreach (var o in pf.Objects)
            {
                if (o.TypeId < 0 || o.TypeId >= pf.Types.Count) continue;
                if (pf.Types[o.TypeId].ClassId != 1) continue;
                long objStart = pf.H.DataOffset + o.ByteOffset;
                long objEnd = objStart + o.ByteSize;
                total++;
                var g = GameObjectParser.Parse(b, objStart, objEnd);
                if (g.Error != null)
                {
                    errors[g.Error] = errors.TryGetValue(g.Error, out var ec) ? ec + 1 : 1;
                    errorExamples.TryAdd(g.Error, $"{Path.GetFileName(f)}: pathId={o.PathId} byteSize={o.ByteSize}");
                    continue;
                }
                parseOk++;
                long diff = objEnd - g.ParseEnd;
                diffHist[diff] = diffHist.TryGetValue(diff, out var dc) ? dc + 1 : 1;
                bool tileOk = diff >= 0 && diff <= 7;   // same 8-byte object-alignment tolerance as SS5
                if (tileOk) tilesExact++;
                else if (mismatches.Count < 20) mismatches.Add($"{Path.GetFileName(f)}: \"{g.Name}\" end={g.ParseEnd} objEnd={objEnd} diff={diff} components={g.Components.Count}");

                if (g.Components.Count > 0) hasAnyComponent++;
                foreach (var c in g.Components)
                {
                    compRefsTotal++;
                    if (c.FileId != 0) continue;
                    compRefsInternal++;
                    if (byPathId.ContainsKey(c.PathId)) compRefsResolve++;
                }
                if (g.Components.Count > 0)
                {
                    var first = g.Components[0];
                    if (first.FileId == 0 && byPathId.TryGetValue(first.PathId, out var fo) &&
                        fo.TypeId >= 0 && fo.TypeId < pf.Types.Count &&
                        (pf.Types[fo.TypeId].ClassId == 4 || pf.Types[fo.TypeId].ClassId == 224))
                        firstIsTransform++;
                }

                if (which != null && Path.GetFileName(f).Equals(which, StringComparison.OrdinalIgnoreCase))
                {
                    Console.WriteLine($"pathId={o.PathId} \"{g.Name}\" layer={g.Layer} tag={g.Tag} active={g.IsActive} " +
                                       $"components={g.Components.Count} tileOk={tileOk} (parseEnd={g.ParseEnd} objEnd={objEnd})");
                }
            }
        }
        Console.WriteLine($"GameObject objects found: {total}");
        Console.WriteLine($"  parsed without structural error : {parseOk}");
        Console.WriteLine($"  parse lands within object end, <=7-byte tolerance (tiling oracle) : {tilesExact} of {parseOk}");
        Console.WriteLine("  diff (objEnd - parseEnd) histogram:");
        foreach (var kv in diffHist.OrderBy(x => x.Key)) Console.WriteLine($"    diff={kv.Key,-4} count={kv.Value}");
        Console.WriteLine($"  GameObjects with >=1 component : {hasAnyComponent} of {parseOk}");
        Console.WriteLine($"  component refs: internal (fileId==0) : {compRefsInternal} of {compRefsTotal}");
        Console.WriteLine($"  internal component refs that resolve to a real object in-file : {compRefsResolve} of {compRefsInternal}");
        Console.WriteLine($"  GameObjects (with components) whose first component resolves to Transform/RectTransform : {firstIsTransform} of {hasAnyComponent}");
        if (mismatches.Count > 0) { Console.WriteLine("\nmismatches:"); foreach (var m in mismatches) Console.WriteLine($"   {m}"); }
        if (errors.Count > 0)
        {
            Console.WriteLine("\nstructural parse errors:");
            foreach (var kv in errors.OrderByDescending(x => x.Value))
                Console.WriteLine($"   {kv.Key} x{kv.Value}   e.g. {errorExamples[kv.Key]}");
        }
    }

    // Corpus-wide reverse lookup: every MonoBehaviour instance of the given scriptId, with the name and
    // layer of whichever GameObject owns it (found by scanning every GameObject's own m_Component list --
    // there is no child-to-parent pointer on the MonoBehaviour side to follow forward).
    public static void ScriptIdOwners(string[] files, string scriptIdHex)
    {
        var target = Convert.FromHexString(scriptIdHex);
        foreach (var f in files)
        {
            var b = File.ReadAllBytes(f);
            var pf = SerializedFileParser.Parse(b);
            if (pf.Error != null) continue;
            var byPathId = pf.Objects.ToDictionary(o => o.PathId);
            var scriptOwner = new Dictionary<long,(long pathId, int size)>();
            foreach (var o in pf.Objects)
            {
                if (o.TypeId < 0 || o.TypeId >= pf.Types.Count) continue;
                var te = pf.Types[o.TypeId];
                if (te.ClassId != 114 || te.ScriptId == null) continue;
                if (!te.ScriptId.AsSpan().SequenceEqual(target)) continue;
                scriptOwner[o.PathId] = (o.PathId, (int)o.ByteSize);
            }
            if (scriptOwner.Count == 0) continue;
            foreach (var o in pf.Objects)
            {
                if (o.TypeId < 0 || o.TypeId >= pf.Types.Count || pf.Types[o.TypeId].ClassId != 1) continue;
                long objStart = pf.H.DataOffset + o.ByteOffset;
                var g = GameObjectParser.Parse(b, objStart, objStart + o.ByteSize);
                if (g.Error != null) continue;
                foreach (var c in g.Components)
                {
                    if (c.FileId != 0 || !scriptOwner.TryGetValue(c.PathId, out var hit)) continue;
                    Console.WriteLine($"{Path.GetFileName(f)}: owner=\"{g.Name}\" layer={g.Layer} active={g.IsActive} -> MonoBehaviour pathId={hit.pathId} size={hit.size}");
                }
            }
        }
    }

    // Blind byte-pattern scan for embedded PPtr<Object> references inside a MonoBehaviour's own raw payload
    // (game-authored script, no public field schema -- see doc 14 SS7.6). At every 4-byte-aligned offset,
    // interpret the next 12 bytes as {int32 m_FileID, int64 m_PathID} (the same PPtr shape validated for
    // GameObject.m_Component, SS7.5) and keep it only if m_FileID==0 and m_PathID resolves to a real object
    // in the same file. Recurrence of a hit at the SAME relative offset across many independent instances is
    // the falsification-style evidence (05's method), not any single hit.
    public static void ScanPPtr(string[] files, string scriptIdHex)
    {
        var target = Convert.FromHexString(scriptIdHex);
        var offsetHits = new Dictionary<int, List<string>>();
        foreach (var f in files)
        {
            var b = File.ReadAllBytes(f);
            var pf = SerializedFileParser.Parse(b);
            if (pf.Error != null) continue;
            var byPathId = pf.Objects.ToDictionary(o => o.PathId);
            foreach (var o in pf.Objects)
            {
                if (o.TypeId < 0 || o.TypeId >= pf.Types.Count) continue;
                var te = pf.Types[o.TypeId];
                if (te.ClassId != 114 || te.ScriptId == null || !te.ScriptId.AsSpan().SequenceEqual(target)) continue;
                long objStart = pf.H.DataOffset + o.ByteOffset;
                int size = (int)o.ByteSize;
                for (int off = 0; off + 12 <= size; off += 4)
                {
                    int abs = (int)objStart + off;
                    int fileId = BitConverter.ToInt32(b, abs);
                    if (fileId != 0) continue;
                    long pathId = BitConverter.ToInt64(b, abs + 4);
                    if (!byPathId.TryGetValue(pathId, out var refObj) || refObj.TypeId < 0 || refObj.TypeId >= pf.Types.Count) continue;
                    int cid = pf.Types[refObj.TypeId].ClassId;
                    string cls = Types.Known.TryGetValue(cid, out var n) ? $"{n}({cid})" : cid.ToString();
                    if (!offsetHits.TryGetValue(off, out var list)) offsetHits[off] = list = new();
                    list.Add($"{Path.GetFileName(f)} pathId={o.PathId} size={size} -> ref pathId={pathId} class={cls}");
                }
            }
        }
        Console.WriteLine($"Offsets (relative to MonoBehaviour start) with >=1 resolving PPtr-shaped hit, by recurrence:");
        foreach (var kv in offsetHits.OrderByDescending(x => x.Value.Count))
        {
            Console.WriteLine($"  offset={kv.Key,-5} hits={kv.Value.Count}");
            foreach (var e in kv.Value.Take(5)) Console.WriteLine($"      {e}");
        }
    }

    // Same blind PPtr scan as ScanPPtr, generalised to any classId (not just a MonoBehaviour scriptId) and
    // restricted to a specific set of source pathIds -- used to check what a specific Material references.
    public static void ScanPPtrForPathIds(string[] files, int classId, HashSet<long> pathIds, int? onlyRefClassId)
    {
        var hits = new Dictionary<int, List<string>>();
        foreach (var f in files)
        {
            var b = File.ReadAllBytes(f);
            var pf = SerializedFileParser.Parse(b);
            if (pf.Error != null) continue;
            var byPathId = pf.Objects.ToDictionary(o => o.PathId);
            foreach (var o in pf.Objects)
            {
                if (o.TypeId < 0 || o.TypeId >= pf.Types.Count) continue;
                if (pf.Types[o.TypeId].ClassId != classId) continue;
                if (!pathIds.Contains(o.PathId)) continue;
                long objStart = pf.H.DataOffset + o.ByteOffset;
                int size = (int)o.ByteSize;
                for (int off = 0; off + 12 <= size; off += 4)
                {
                    int abs = (int)objStart + off;
                    int fileId = BitConverter.ToInt32(b, abs);
                    if (fileId != 0) continue;
                    long pathId = BitConverter.ToInt64(b, abs + 4);
                    if (!byPathId.TryGetValue(pathId, out var refObj) || refObj.TypeId < 0 || refObj.TypeId >= pf.Types.Count) continue;
                    int cid = pf.Types[refObj.TypeId].ClassId;
                    if (onlyRefClassId != null && cid != onlyRefClassId) continue;
                    string cls = Types.Known.TryGetValue(cid, out var n) ? $"{n}({cid})" : cid.ToString();
                    if (!hits.TryGetValue(off, out var list)) hits[off] = list = new();
                    list.Add($"{Path.GetFileName(f)} srcPathId={o.PathId} -> ref pathId={pathId} class={cls}");
                }
            }
        }
        foreach (var kv in hits.OrderByDescending(x => x.Value.Count))
        {
            Console.WriteLine($"  offset={kv.Key,-5} hits={kv.Value.Count}");
            foreach (var e in kv.Value.Take(10)) Console.WriteLine($"      {e}");
        }
    }

    // classId==1 GameObject, name filter, printing each match's attached component (classId,pathId) list --
    // resolved to a human-readable class name via Types.Known where available.
    public static void Components(string[] files, string nameFilter)
    {
        foreach (var f in files)
        {
            var b = File.ReadAllBytes(f);
            var pf = SerializedFileParser.Parse(b);
            if (pf.Error != null) continue;
            var byPathId = pf.Objects.ToDictionary(o => o.PathId);
            foreach (var o in pf.Objects)
            {
                if (o.TypeId < 0 || o.TypeId >= pf.Types.Count) continue;
                if (pf.Types[o.TypeId].ClassId != 1) continue;
                long objStart = pf.H.DataOffset + o.ByteOffset;
                var g = GameObjectParser.Parse(b, objStart, objStart + o.ByteSize);
                if (g.Error != null) continue;
                if (!g.Name.Contains(nameFilter, StringComparison.OrdinalIgnoreCase)) continue;
                Console.WriteLine($"{Path.GetFileName(f)}: GameObject \"{g.Name}\" pathId={o.PathId} layer={g.Layer} active={g.IsActive}, {g.Components.Count} component(s):");
                foreach (var c in g.Components)
                {
                    string cls = "?"; string extra = "";
                    if (c.FileId == 0 && byPathId.TryGetValue(c.PathId, out var co) && co.TypeId >= 0 && co.TypeId < pf.Types.Count)
                    {
                        var te = pf.Types[co.TypeId];
                        cls = Types.Known.TryGetValue(te.ClassId, out var n) ? $"{n}({te.ClassId})" : te.ClassId.ToString();
                        extra = $" size={co.ByteSize}";
                        if (te.ClassId == 114 && te.ScriptId != null) extra += $" scriptId={BitConverter.ToString(te.ScriptId).Replace("-", "")}";
                    }
                    else if (c.FileId != 0) cls = $"<external fileId={c.FileId}>";
                    Console.WriteLine($"    fileId={c.FileId} pathId={c.PathId} -> {cls}{extra}");
                }
            }
        }
    }
}
