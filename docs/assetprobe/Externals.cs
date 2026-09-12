// SerializedFile externals table -- the metadata structure that follows the object table (doc 14 SS5) and
// gives meaning to a PPtr whose m_FileID is nonzero (doc 14 SS7.5). Candidate layout taken from the same
// public, Unity-engine-owned sources this tool already uses for Texture2D/GameObject/Transform layouts
// (AssetStudio's SerializedFile reader), and treated the same way doc 14 SS1 requires: a starting hypothesis
// only, promoted to [C] solely by exact consumption against this corpus plus referential closure.
//
// Two oracles are implemented here, because exact consumption alone is known in this project to be
// necessary-but-not-sufficient (CLAUDE.md "Current state", doc 14 SS1):
//   1. landing   -- the metadata tail must end exactly where the header says the metadata region ends.
//   2. closure   -- every nonzero m_FileID found at an already-validated PPtr position must index a real
//                   externals entry, whose file must exist, and whose pathId must exist in that file's
//                   own object table. Scored under BOTH indexing bases so the off-by-one is decided by
//                   measurement rather than assumption (05 SS4, exhaustive fit).
using System.Text;

class ExternalEntry
{
    public string TempEmpty = "";
    public byte[] Guid = new byte[16];
    public int Type;
    public string PathName = "";
}

class MetadataTail
{
    public List<(int FileIndex, long LocalId)> ScriptTypes = new();
    public List<ExternalEntry> Externals = new();
    public int RefTypeCount = -1;
    public string UserInformation = "";
    public int EndPos = -1;
    public string? Error;
}

static class ExternalsParser
{
    // Reads everything between the end of the object table (ParsedFile.EndPos) and the end of the metadata
    // region. Candidate layout under test:
    //     int32   scriptTypeCount
    //       x:    int32 localSerializedFileIndex ; align4 ; int64 localIdentifierInFile
    //     int32   externalsCount
    //       x:    cstring tempEmpty ; byte[16] guid ; int32 type ; cstring pathName
    //     int32   refTypeCount            (format version >= 20)
    //       x:    int32 classId ; byte isStrippedType ; int16 scriptTypeIndex ;
    //             byte[16] scriptId (only when scriptTypeIndex >= 0) ; byte[16] oldTypeHash
    //     cstring userInformation
    public static MetadataTail Parse(byte[] b, ParsedFile pf)
    {
        var t = new MetadataTail();
        try
        {
            var r = new LE(b, pf.EndPos);
            int scriptTypeCount = r.I32();
            if (scriptTypeCount < 0 || scriptTypeCount > 1_000_000) { t.Error = $"implausible scriptTypeCount {scriptTypeCount}"; return t; }
            for (int i = 0; i < scriptTypeCount; i++)
            {
                int idx = r.I32();
                int rem = r.P % 4; if (rem != 0) r.P += 4 - rem;
                long lid = r.I64();
                t.ScriptTypes.Add((idx, lid));
            }
            int extCount = r.I32();
            if (extCount < 0 || extCount > 100_000) { t.Error = $"implausible externalsCount {extCount}"; return t; }
            for (int i = 0; i < extCount; i++)
            {
                var e = new ExternalEntry { TempEmpty = r.CStr() };
                Array.Copy(b, r.P, e.Guid, 0, 16); r.P += 16;
                e.Type = r.I32();
                e.PathName = r.CStr();
                t.Externals.Add(e);
            }
            int refCount = r.I32();
            if (refCount < 0 || refCount > 100_000) { t.Error = $"implausible refTypeCount {refCount}"; return t; }
            t.RefTypeCount = refCount;
            for (int i = 0; i < refCount; i++)
            {
                r.I32();                     // classId
                r.U8();                      // isStrippedType
                short sti = r.I16();          // scriptTypeIndex
                if (sti >= 0) r.P += 16;      // scriptId
                r.P += 16;                    // oldTypeHash
            }
            t.UserInformation = r.CStr();
            t.EndPos = r.P;
        }
        catch (Exception ex) { t.Error = ex.GetType().Name + ": " + ex.Message; }
        return t;
    }
}

// Object-table-only view of one SerializedFile, built by reading just the metadata prefix (everything below
// dataOffset). Lets the 552 MB file participate in a corpus-wide cross-file resolution check without being
// loaded whole 39 times.
class FileIndex
{
    public string Path = "";
    public string Name = "";
    public uint DataOffset;
    public List<ExternalEntry> Externals = new();
    public Dictionary<long, ObjEntry> ByPathId = new();
    public List<TypeEntry> Types = new();
    public string? Error;

    public int ClassOf(ObjEntry o) =>
        (o.TypeId >= 0 && o.TypeId < Types.Count) ? Types[o.TypeId].ClassId : -999;
}

static class ExternalsMode
{
    // ---- shared helpers -------------------------------------------------------------------------------

    static byte[] ReadPrefix(string path, int n)
    {
        using var fs = File.OpenRead(path);
        int len = (int)Math.Min(n, fs.Length);
        var buf = new byte[len];
        int got = 0;
        while (got < len) { int k = fs.Read(buf, got, len - got); if (k <= 0) break; got += k; }
        return buf;
    }

    // Read enough of a file to cover its whole metadata region. dataOffset is at a fixed header position,
    // so one small read establishes how much to read.
    public static byte[]? ReadMetadata(string path)
    {
        var head = ReadPrefix(path, 64);
        if (head.Length < 20) return null;
        uint dataOffset = (uint)(head[12] << 24 | head[13] << 16 | head[14] << 8 | head[15]);
        if (dataOffset == 0 || dataOffset > 64 * 1024 * 1024) return null;
        return ReadPrefix(path, (int)dataOffset);
    }

    public static FileIndex? IndexFile(string path)
    {
        path = System.IO.Path.GetFullPath(path);
        var b = ReadMetadata(path);
        if (b == null) return null;
        var pf = SerializedFileParser.Parse(b);
        if (pf.Error != null) return new FileIndex { Path = path, Name = System.IO.Path.GetFileName(path), Error = pf.Error };
        var tail = ExternalsParser.Parse(b, pf);
        var fi = new FileIndex
        {
            Path = path,
            Name = System.IO.Path.GetFileName(path),
            DataOffset = pf.H.DataOffset,
            Externals = tail.Externals,
            Types = pf.Types,
            Error = tail.Error,
        };
        foreach (var o in pf.Objects) fi.ByPathId[o.PathId] = o;
        return fi;
    }

    // An externals pathName is an editor-side path (e.g. "Library/unity default resources",
    // "Resources/unity_builtin_extra", "archive:/CAB-x/CAB-x"). Map it onto a shipped file by basename,
    // trying the data directory itself and then its Resources/ subdirectory. Pure filesystem lookup --
    // nothing about the mapping is hardcoded to a particular install.
    public static string? ResolveExternalPath(string dataDir, string pathName)
    {
        if (string.IsNullOrEmpty(pathName)) return null;
        string basename = pathName.Replace('\\', '/');
        int slash = basename.LastIndexOf('/');
        if (slash >= 0) basename = basename.Substring(slash + 1);
        string a = System.IO.Path.Combine(dataDir, basename);
        if (File.Exists(a)) return System.IO.Path.GetFullPath(a);
        string r = System.IO.Path.Combine(dataDir, "Resources", basename);
        if (File.Exists(r)) return System.IO.Path.GetFullPath(r);
        return null;
    }

    // Reads a NamedObject-family object's leading m_Name, from a random-access read of just that object.
    // Returns null when the leading int32 is not a plausible aligned-string length of printable ASCII --
    // which is itself informative (GameObject, Transform and other non-NamedObject classes have no name
    // in first position; doc 14 SS7/SS7.5).
    public static string? ReadLeadingName(string path, long dataOffset, ObjEntry o)
    {
        int want = (int)Math.Min(o.ByteSize, 520u);
        var buf = new byte[want];
        using (var fs = File.OpenRead(path))
        {
            fs.Seek(dataOffset + o.ByteOffset, SeekOrigin.Begin);
            int got = 0;
            while (got < want) { int k = fs.Read(buf, got, want - got); if (k <= 0) break; got += k; }
            if (got < 4) return null;
        }
        int len = BitConverter.ToInt32(buf, 0);
        if (len <= 0 || len > 255 || 4 + len > buf.Length) return null;
        for (int i = 0; i < len; i++) { byte c = buf[4 + i]; if (c < 0x20 || c > 0x7e) return null; }
        return Encoding.ASCII.GetString(buf, 4, len);
    }

    // Every PPtr this tool can locate from an already-corpus-validated layout (doc 14 SS7.5 GameObject,
    // SS7.8 MonoBehaviour base, SS7.9 Transform, SS7.11 Material, doc 17 SS6 MeshFilter). Blind byte scanning
    // is deliberately NOT used as the denominator here: it would manufacture false PPtrs out of float data
    // and make the closure statistic meaningless.
    public record PPtrHit(string Source, int FileId, long PathId, long OwnerPathId);

    public static List<PPtrHit> CollectPPtrs(byte[] b, ParsedFile pf)
    {
        var hits = new List<PPtrHit>();
        foreach (var o in pf.Objects)
        {
            if (o.TypeId < 0 || o.TypeId >= pf.Types.Count) continue;
            int cid = pf.Types[o.TypeId].ClassId;
            long s = pf.H.DataOffset + o.ByteOffset, e = s + o.ByteSize;
            switch (cid)
            {
                case 1:   // GameObject.m_Component[]
                {
                    var g = GameObjectParser.Parse(b, s, e);
                    if (g.Error != null) break;
                    foreach (var c in g.Components) hits.Add(new PPtrHit("GameObject.m_Component", c.FileId, c.PathId, o.PathId));
                    break;
                }
                case 4:   // Transform.m_GameObject / m_Children[] / m_Father
                {
                    var t = TransformParser.Parse(b, s, e);
                    if (t.Error != null) break;
                    hits.Add(new PPtrHit("Transform.m_GameObject", t.GameObject.FileId, t.GameObject.PathId, o.PathId));
                    foreach (var c in t.Children) hits.Add(new PPtrHit("Transform.m_Children", c.FileId, c.PathId, o.PathId));
                    hits.Add(new PPtrHit("Transform.m_Father", t.Father.FileId, t.Father.PathId, o.PathId));
                    break;
                }
                case 114: // MonoBehaviour.m_GameObject / m_Script
                {
                    var m = MonoBehaviourBaseParser.Parse(b, s, e);
                    if (m.Error != null) break;
                    hits.Add(new PPtrHit("MonoBehaviour.m_GameObject", m.GameObject.FileId, m.GameObject.PathId, o.PathId));
                    hits.Add(new PPtrHit("MonoBehaviour.m_Script", m.Script.FileId, m.Script.PathId, o.PathId));
                    break;
                }
                case 21:  // Material.m_Shader
                {
                    var mat = MaterialParser.Parse(b, s, e);
                    if (mat.Error != null) break;
                    hits.Add(new PPtrHit("Material.m_Shader", mat.Shader.FileId, mat.Shader.PathId, o.PathId));
                    break;
                }
                case 33:  // MeshFilter: PPtr m_GameObject then PPtr m_Mesh (doc 17 SS6)
                {
                    if (o.ByteSize < 24) break;
                    int p = (int)s;
                    hits.Add(new PPtrHit("MeshFilter.m_GameObject", BitConverter.ToInt32(b, p), BitConverter.ToInt64(b, p + 4), o.PathId));
                    hits.Add(new PPtrHit("MeshFilter.m_Mesh", BitConverter.ToInt32(b, p + 12), BitConverter.ToInt64(b, p + 16), o.PathId));
                    break;
                }
            }
        }
        return hits;
    }

    // ---- mode: externals ------------------------------------------------------------------------------

    public static void Run(string[] files, string? which)
    {
        var targets = which != null
            ? files.Where(x => Path.GetFileName(x).Equals(which, StringComparison.OrdinalIgnoreCase)).ToArray()
            : files;

        int total = 0, tailOk = 0, landsAtMetadataEnd = 0, landsAtDataOffset = 0;
        var pathNameCounts = new Dictionary<string, int>();
        var extCountHist = new Dictionary<int, int>();
        var typeHist = new Dictionary<int, int>();
        var tempEmptyNonBlank = 0;
        var refTypeNonZero = 0;
        var userInfoNonBlank = 0;

        foreach (var f in targets)
        {
            var b = ReadMetadata(f);
            if (b == null) { Console.WriteLine($"{Path.GetFileName(f),-28} <not a SerializedFile>"); continue; }
            var pf = SerializedFileParser.Parse(b);
            if (pf.Error != null) { Console.WriteLine($"{Path.GetFileName(f),-28} object-table error: {pf.Error}"); continue; }
            total++;
            var t = ExternalsParser.Parse(b, pf);
            // Where the metadata region ends. The base was DERIVED, not assumed: an initial reading of
            // metadataSize as counting from offset 16 (the end of the four big-endian uint32s) left this
            // parse overshooting by exactly 4 bytes on all 39 files -- a constant, not a distribution, which
            // says the count starts after the endianness byte and its 3 reserved bytes too. Base 20.
            long metaEnd = 20 + pf.H.MetadataSize;
            if (t.Error != null)
            {
                Console.WriteLine($"{Path.GetFileName(f),-28} TAIL ERROR: {t.Error}  (objTableEnd={pf.EndPos} metaEnd={metaEnd} dataOffset={pf.H.DataOffset})");
                continue;
            }
            tailOk++;
            if (t.EndPos == metaEnd) landsAtMetadataEnd++;
            if (t.EndPos == pf.H.DataOffset) landsAtDataOffset++;
            if (t.ScriptTypes.Count > 0 && t.Externals.Count == 0) { /* nothing */ }
            foreach (var e in t.Externals)
            {
                pathNameCounts[e.PathName] = pathNameCounts.TryGetValue(e.PathName, out var c) ? c + 1 : 1;
                typeHist[e.Type] = typeHist.TryGetValue(e.Type, out var tc) ? tc + 1 : 1;
                if (e.TempEmpty.Length != 0) tempEmptyNonBlank++;
            }
            extCountHist[t.Externals.Count] = extCountHist.TryGetValue(t.Externals.Count, out var ec) ? ec + 1 : 1;
            if (t.RefTypeCount != 0) refTypeNonZero++;
            if (t.UserInformation.Length != 0) userInfoNonBlank++;

            Console.WriteLine($"{Path.GetFileName(f),-28} scriptTypes={t.ScriptTypes.Count,-5} externals={t.Externals.Count,-3} refTypes={t.RefTypeCount,-3} " +
                              $"userInfo=\"{t.UserInformation}\" endPos={t.EndPos} metaEnd={metaEnd} dataOffset={pf.H.DataOffset} " +
                              $"[{(t.EndPos == metaEnd ? "LANDS-EXACT" : "LANDS-OFF by " + (metaEnd - t.EndPos))}]");
            for (int i = 0; i < t.Externals.Count; i++)
            {
                var e = t.Externals[i];
                Console.WriteLine($"      [{i}] fileId={i + 1}  type={e.Type}  guid={BitConverter.ToString(e.Guid).Replace("-", "")}  path=\"{e.PathName}\"  tempEmpty=\"{e.TempEmpty}\"");
            }
        }

        Console.WriteLine($"\nfiles scanned={total}  metadata tail parsed={tailOk}  " +
                          $"lands exactly at 20+metadataSize={landsAtMetadataEnd}  lands exactly at dataOffset={landsAtDataOffset}");
        Console.WriteLine($"externals-count histogram (count -> files): {string.Join(", ", extCountHist.OrderBy(x => x.Key).Select(x => $"{x.Key}->{x.Value}"))}");
        Console.WriteLine($"entry `type` field histogram: {string.Join(", ", typeHist.OrderBy(x => x.Key).Select(x => $"{x.Key}->{x.Value}"))}");
        Console.WriteLine($"entries with a non-empty leading cstring: {tempEmptyNonBlank}   files with refTypeCount != 0: {refTypeNonZero}   files with non-empty userInformation: {userInfoNonBlank}");
        // Name-plausibility oracle (05 SS1): a correctly-read table names real files. Resolving each distinct
        // pathName against the data directory turns "the strings look sane" into a countable check.
        string dd = Path.GetDirectoryName(Path.GetFullPath(files[0]))!;
        int resolvable = pathNameCounts.Keys.Count(p => ResolveExternalPath(dd, p) != null);
        Console.WriteLine($"\ndistinct external pathNames ({pathNameCounts.Count}), of which {resolvable} name a file present in the data directory:");
        foreach (var kv in pathNameCounts.OrderByDescending(x => x.Value).ThenBy(x => x.Key))
            Console.WriteLine($"   x{kv.Value,-4} \"{kv.Key}\"   -> {(ResolveExternalPath(dd, kv.Key) is string rp ? Path.GetFileName(rp) : "<NOT FOUND>")}");
    }

    // ---- mode: extresolve -----------------------------------------------------------------------------

    public static void Resolve(string[] files)
    {
        string dataDir = Path.GetDirectoryName(Path.GetFullPath(files[0]))!;

        // Phase 1: index every corpus file plus every file any external entry names, by object table only.
        var index = new Dictionary<string, FileIndex>(StringComparer.OrdinalIgnoreCase);
        foreach (var f in files)
        {
            var fi = IndexFile(f);
            if (fi != null) index[fi.Path] = fi;
        }
        var extra = new List<string>();
        foreach (var fi in index.Values.ToList())
            foreach (var e in fi.Externals)
            {
                var p = ResolveExternalPath(dataDir, e.PathName);
                if (p != null && !index.ContainsKey(p)) extra.Add(p);
            }
        foreach (var p in extra.Distinct())
        {
            var fi = IndexFile(p);
            if (fi != null) index[fi.Path] = fi;
        }

        // Interlude: doc 14 SS4's correction established that a type entry's scriptTypeIndex is "a plain 0-based
        // index into an internal per-file script list" without saying what that list IS. The scriptTypes array
        // that precedes the externals table is the candidate. Two falsifiable predictions, both testable here:
        // its length must equal the file's MonoBehaviour type-entry count, and each of its (fileIndex, localId)
        // pairs must resolve -- under the SAME indexing rule as a PPtr -- to a MonoScript (classId 115).
        {
            int filesChecked = 0, lenMatches = 0, idxInRange = 0, idxChecked = 0;
            long stTotal = 0, stResolve = 0, stIsMonoScript = 0;
            foreach (var f in files.OrderBy(x => x))
            {
                var mb = ReadMetadata(f);
                if (mb == null) continue;
                var mpf = SerializedFileParser.Parse(mb);
                if (mpf.Error != null) continue;
                var tail = ExternalsParser.Parse(mb, mpf);
                if (tail.Error != null) continue;
                var fi = index[Path.GetFullPath(f)];
                filesChecked++;
                int mbTypes = mpf.Types.Count(t => t.ClassId == 114);
                if (mbTypes == tail.ScriptTypes.Count) lenMatches++;
                foreach (var t in mpf.Types.Where(t => t.ClassId == 114))
                {
                    idxChecked++;
                    if (t.ScriptTypeIndex >= 0 && t.ScriptTypeIndex < tail.ScriptTypes.Count) idxInRange++;
                }
                foreach (var (fidx, lid) in tail.ScriptTypes)
                {
                    stTotal++;
                    FileIndex? ti = null;
                    if (fidx == 0) ti = fi;
                    else if (fidx - 1 >= 0 && fidx - 1 < fi.Externals.Count)
                    {
                        var tp = ResolveExternalPath(dataDir, fi.Externals[fidx - 1].PathName);
                        if (tp != null) index.TryGetValue(tp, out ti);
                    }
                    if (ti == null || !ti.ByPathId.TryGetValue(lid, out var to)) continue;
                    stResolve++;
                    if (ti.ClassOf(to) == 115) stIsMonoScript++;
                }
            }
            Console.WriteLine($"scriptTypes array vs type table, across {filesChecked} files:");
            Console.WriteLine($"   files where scriptTypeCount == that file's MonoBehaviour type-entry count : {lenMatches} of {filesChecked}");
            Console.WriteLine($"   MonoBehaviour type entries whose scriptTypeIndex is in range of it        : {idxInRange} of {idxChecked}");
            Console.WriteLine($"   scriptTypes entries resolving as a PPtr (1-based externals)               : {stResolve} of {stTotal}");
            Console.WriteLine($"   of those, target classId == 115 (MonoScript)                              : {stIsMonoScript} of {stTotal}\n");
        }

        // Phase 2: walk every known-layout PPtr and score both indexing bases.
        long refsTotal = 0, refsInternal = 0, refsNull = 0, refsExternal = 0;
        var perBase = new Dictionary<int, (long inRange, long fileFound, long pathResolves)> { { 0, (0, 0, 0) }, { 1, (0, 0, 0) } };
        var bySource = new Dictionary<string, long>();
        var byTarget = new Dictionary<string, long>();
        var outOfRangeExamples = new List<string>();
        var unresolvedPathExamples = new List<string>();
        var fileIdHist = new Dictionary<int, long>();
        var maxFileIdVsCount = new List<string>();
        long classChecked = 0, classAgrees = 0;
        var classMismatch = new List<string>();

        foreach (var f in files.OrderBy(x => x))
        {
            var b = File.ReadAllBytes(f);
            var pf = SerializedFileParser.Parse(b);
            if (pf.Error != null) continue;
            var self = index[Path.GetFullPath(f)];
            var hits = CollectPPtrs(b, pf);
            int maxFileId = 0;
            foreach (var h in hits)
            {
                refsTotal++;
                if (h.FileId == 0) { if (h.PathId == 0) refsNull++; else refsInternal++; continue; }
                refsExternal++;
                fileIdHist[h.FileId] = fileIdHist.TryGetValue(h.FileId, out var fc) ? fc + 1 : 1;
                if (h.FileId > maxFileId) maxFileId = h.FileId;
                bySource[h.Source] = bySource.TryGetValue(h.Source, out var sc) ? sc + 1 : 1;

                foreach (int bse in new[] { 0, 1 })
                {
                    int idx = h.FileId - bse;
                    var cur = perBase[bse];
                    if (idx < 0 || idx >= self.Externals.Count)
                    {
                        if (bse == 1 && outOfRangeExamples.Count < 10)
                            outOfRangeExamples.Add($"{self.Name}: fileId={h.FileId} externalsCount={self.Externals.Count} src={h.Source} ownerPathId={h.OwnerPathId}");
                        perBase[bse] = cur;
                        continue;
                    }
                    cur.inRange++;
                    var target = ResolveExternalPath(dataDir, self.Externals[idx].PathName);
                    if (target != null && index.TryGetValue(target, out var ti) && ti.Error == null)
                    {
                        cur.fileFound++;
                        if (ti.ByPathId.TryGetValue(h.PathId, out var tobj))
                        {
                            cur.pathResolves++;
                            // Independent corroboration the table is being read right: nothing in the
                            // externals table knows what CLASS a reference ought to have, yet a field
                            // declared PPtr<Shader> must land on a Shader. Scored only for 1-based.
                            if (bse == 1)
                            {
                                int want = ExpectedClass(h.Source);
                                if (want != 0) { classChecked++; if (ti.ClassOf(tobj) == want) classAgrees++; else if (classMismatch.Count < 10) classMismatch.Add($"{self.Name}: {h.Source} -> pathId={h.PathId} got classId={ti.ClassOf(tobj)} want {want}"); }
                            }
                        }
                        else if (bse == 1 && unresolvedPathExamples.Count < 10)
                            unresolvedPathExamples.Add($"{self.Name}: fileId={h.FileId} -> \"{self.Externals[idx].PathName}\" pathId={h.PathId} NOT in target object table (src={h.Source})");
                        if (bse == 1) byTarget[ti.Name] = byTarget.TryGetValue(ti.Name, out var tc2) ? tc2 + 1 : 1;
                    }
                    perBase[bse] = cur;
                }
            }
            if (maxFileId > 0)
                maxFileIdVsCount.Add($"{self.Name,-28} maxFileId={maxFileId,-3} externalsCount={self.Externals.Count,-3} {(maxFileId == self.Externals.Count ? "<- attains count (0-based would be out of range)" : "")}");
        }

        Console.WriteLine($"PPtrs examined at corpus-validated layout positions : {refsTotal}");
        Console.WriteLine($"   null   (m_FileID==0, m_PathID==0)                : {refsNull}");
        Console.WriteLine($"   internal (m_FileID==0, m_PathID!=0)              : {refsInternal}");
        Console.WriteLine($"   external (m_FileID!=0)                           : {refsExternal}");
        Console.WriteLine($"\nExhaustive fit of the two indexing bases, denominator = {refsExternal} external refs:");
        foreach (int bse in new[] { 1, 0 })
        {
            var v = perBase[bse];
            string label = bse == 1 ? "1-based (externals[m_FileID - 1])" : "0-based (externals[m_FileID])";
            Console.WriteLine($"   {label,-36}  index in range: {v.inRange} of {refsExternal}   target file present: {v.fileFound}   target pathId resolves: {v.pathResolves}");
        }
        Console.WriteLine($"\nClass agreement (1-based): target classId matches the class the source field declares: {classAgrees} of {classChecked}");
        foreach (var e in classMismatch) Console.WriteLine($"   MISMATCH {e}");
        Console.WriteLine($"\nm_FileID value histogram (external refs): {string.Join(", ", fileIdHist.OrderBy(x => x.Key).Select(x => $"{x.Key}->{x.Value}"))}");
        Console.WriteLine("\nby source field:");
        foreach (var kv in bySource.OrderByDescending(x => x.Value)) Console.WriteLine($"   {kv.Key,-30} {kv.Value}");
        Console.WriteLine("\n1-based resolution, by target file:");
        foreach (var kv in byTarget.OrderByDescending(x => x.Value)) Console.WriteLine($"   {kv.Key,-36} {kv.Value}");
        Console.WriteLine("\nper-file max observed m_FileID vs that file's externalsCount:");
        foreach (var l in maxFileIdVsCount) Console.WriteLine($"   {l}");
        if (outOfRangeExamples.Count > 0) { Console.WriteLine("\n1-based out-of-range examples:"); foreach (var e in outOfRangeExamples) Console.WriteLine($"   {e}"); }
        if (unresolvedPathExamples.Count > 0) { Console.WriteLine("\n1-based unresolved-pathId examples:"); foreach (var e in unresolvedPathExamples) Console.WriteLine($"   {e}"); }
    }

    // ---- mode: extlookup ------------------------------------------------------------------------------

    // Resolve specific external references by hand: which file does <fileId> name in <filename>'s externals
    // table, and what does each pathId name over there.
    public static void Lookup(string[] files, string which, int fileId, IEnumerable<long> pathIds)
    {
        string dataDir = Path.GetDirectoryName(Path.GetFullPath(files[0]))!;
        var src = files.FirstOrDefault(x => Path.GetFileName(x).Equals(which, StringComparison.OrdinalIgnoreCase));
        if (src == null) { Console.Error.WriteLine($"no such file: {which}"); return; }
        var fi = IndexFile(src);
        if (fi == null || fi.Error != null) { Console.Error.WriteLine($"index error: {fi?.Error}"); return; }
        int idx = fileId - 1;
        if (idx < 0 || idx >= fi.Externals.Count) { Console.Error.WriteLine($"fileId {fileId} out of range (externalsCount={fi.Externals.Count})"); return; }
        var ext = fi.Externals[idx];
        var targetPath = ResolveExternalPath(dataDir, ext.PathName);
        Console.WriteLine($"{fi.Name}: m_FileID={fileId} -> externals[{idx}] pathName=\"{ext.PathName}\" type={ext.Type} -> {(targetPath ?? "<not found on disk>")}");
        if (targetPath == null) return;
        var ti = IndexFile(targetPath);
        if (ti == null || ti.Error != null) { Console.Error.WriteLine($"target index error: {ti?.Error}"); return; }
        Console.WriteLine($"   target holds {ti.ByPathId.Count} objects");
        foreach (var pid in pathIds)
        {
            if (!ti.ByPathId.TryGetValue(pid, out var o)) { Console.WriteLine($"   pathId={pid,-10} <NOT PRESENT in target object table>"); continue; }
            int cid = ti.ClassOf(o);
            string cls = Types.Known.TryGetValue(cid, out var n) ? $"{n}({cid})" : cid.ToString();
            string? nm = ReadLeadingName(targetPath, ti.DataOffset, o);
            Console.WriteLine($"   pathId={pid,-10} class={cls,-18} byteSize={o.ByteSize,-9} m_Name={(nm == null ? "<no leading name>" : "\"" + nm + "\"")}");
        }
    }

    // ---- mode: extmesh --------------------------------------------------------------------------------

    // Reproduces doc 17 SS6's MeshFilter accounting over the prefab roster that document's name oracle
    // defines, and adds the one column it could not fill: what each EXTERNAL m_Mesh actually names. Walks
    // every scene-root GameObject in one file whose name matches the regex, then its whole Transform
    // subtree, classifying every MeshFilter's m_Mesh as internal / external / null and resolving the
    // externals through this file's externals table.
    public static void MeshRefs(string[] files, string which, string pattern)
    {
        string dataDir = Path.GetDirectoryName(Path.GetFullPath(files[0]))!;
        var src = files.FirstOrDefault(x => Path.GetFileName(x).Equals(which, StringComparison.OrdinalIgnoreCase));
        if (src == null) { Console.Error.WriteLine($"no such file: {which}"); return; }
        var rx = new System.Text.RegularExpressions.Regex(pattern);
        var b = File.ReadAllBytes(src);
        var pf = SerializedFileParser.Parse(b);
        if (pf.Error != null) { Console.Error.WriteLine(pf.Error); return; }
        var self = IndexFile(src)!;
        var byPathId = pf.Objects.ToDictionary(o => o.PathId);

        var go = new Dictionary<long, GameObjectInfo>();
        var tr = new Dictionary<long, TransformInfo>();
        var trOfGo = new Dictionary<long, long>();
        foreach (var o in pf.Objects)
        {
            if (o.TypeId < 0 || o.TypeId >= pf.Types.Count) continue;
            long s = pf.H.DataOffset + o.ByteOffset, e = s + o.ByteSize;
            int cid = pf.Types[o.TypeId].ClassId;
            if (cid == 1) { var g = GameObjectParser.Parse(b, s, e); if (g.Error == null) go[o.PathId] = g; }
            else if (cid == 4) { var t = TransformParser.Parse(b, s, e); if (t.Error == null) { tr[o.PathId] = t; if (t.GameObject.FileId == 0) trOfGo[t.GameObject.PathId] = o.PathId; } }
        }

        var targetIdx = new Dictionary<string, FileIndex>(StringComparer.OrdinalIgnoreCase);
        int roots = 0, filters = 0, internalOk = 0, nullRef = 0, external = 0, dangling = 0;
        var extTally = new Dictionary<string, int>();
        foreach (var (pid, g) in go.OrderBy(x => x.Value.Name, StringComparer.Ordinal))
        {
            if (!rx.IsMatch(g.Name)) continue;
            if (!trOfGo.TryGetValue(pid, out var tp) || !tr.TryGetValue(tp, out var rt)) continue;
            if (!(rt.Father.FileId == 0 && rt.Father.PathId == 0)) continue;   // scene roots only
            roots++;
            var stack = new Stack<long>(); stack.Push(tp);
            while (stack.Count > 0)
            {
                if (!tr.TryGetValue(stack.Pop(), out var t)) continue;
                foreach (var c in t.Children) if (c.FileId == 0) stack.Push(c.PathId);
                if (t.GameObject.FileId != 0 || !go.TryGetValue(t.GameObject.PathId, out var node)) continue;
                foreach (var c in node.Components)
                {
                    if (c.FileId != 0 || !byPathId.TryGetValue(c.PathId, out var co)) continue;
                    if (co.TypeId < 0 || co.TypeId >= pf.Types.Count || pf.Types[co.TypeId].ClassId != 33) continue;
                    if (co.ByteSize < 24) continue;
                    filters++;
                    int p = (int)(pf.H.DataOffset + co.ByteOffset);
                    int fid = BitConverter.ToInt32(b, p + 12);
                    long mpid = BitConverter.ToInt64(b, p + 16);
                    if (fid == 0) { if (mpid == 0) nullRef++; else if (byPathId.ContainsKey(mpid)) internalOk++; else dangling++; continue; }
                    external++;
                    int ei = fid - 1;
                    string extName = (ei >= 0 && ei < self.Externals.Count) ? self.Externals[ei].PathName : "<OUT OF RANGE>";
                    string cls = "<unresolved>", nm = "";
                    var tpth = (ei >= 0 && ei < self.Externals.Count) ? ResolveExternalPath(dataDir, extName) : null;
                    if (tpth != null)
                    {
                        if (!targetIdx.TryGetValue(tpth, out var ti2)) { ti2 = IndexFile(tpth)!; targetIdx[tpth] = ti2; }
                        if (ti2.ByPathId.TryGetValue(mpid, out var to))
                        {
                            int tc = ti2.ClassOf(to);
                            cls = Types.Known.TryGetValue(tc, out var n) ? $"{n}({tc})" : tc.ToString();
                            nm = ReadLeadingName(tpth, ti2.DataOffset, to) ?? "<no leading name>";
                        }
                        else cls = "<pathId not in target>";
                    }
                    string key = $"m_FileID={fid} -> \"{extName}\"  pathId={mpid,-8} {cls,-12} \"{nm}\"";
                    extTally[key] = extTally.TryGetValue(key, out var k) ? k + 1 : 1;
                }
            }
        }
        Console.WriteLine($"{which}: scene roots matching /{pattern}/ : {roots}");
        Console.WriteLine($"MeshFilters in those subtrees            : {filters}");
        Console.WriteLine($"  m_Mesh internal (m_FileID==0, resolves): {internalOk}");
        Console.WriteLine($"  m_Mesh external (m_FileID!=0)          : {external}");
        Console.WriteLine($"  m_Mesh null                            : {nullRef}");
        Console.WriteLine($"  m_Mesh dangling internal               : {dangling}");
        Console.WriteLine($"  accounted                              : {internalOk + external + nullRef + dangling} of {filters}");
        Console.WriteLine($"\ndistinct external m_Mesh references: {extTally.Count}, total occurrences {extTally.Values.Sum()}");
        foreach (var kv in extTally.OrderByDescending(x => x.Value).ThenBy(x => x.Key))
            Console.WriteLine($"   x{kv.Value,-4} {kv.Key}");
        Console.WriteLine($"distinct m_FileID values used: {string.Join(", ", extTally.Keys.Select(k => k.Split(' ')[0]).Distinct().OrderBy(x => x))}");
    }

    // ---- mode: extrefs --------------------------------------------------------------------------------

    // Every external (m_FileID != 0) reference reachable from a given class's validated layout, fully
    // resolved: source file, source object, target file, target class, target m_Name. classId filter
    // optional; 0 means all supported classes.
    public static void Refs(string[] files, int classFilter, string? whichFile)
    {
        string dataDir = Path.GetDirectoryName(Path.GetFullPath(files[0]))!;
        var targets = whichFile != null
            ? files.Where(x => Path.GetFileName(x).Equals(whichFile, StringComparison.OrdinalIgnoreCase)).ToArray()
            : files;
        var indexCache = new Dictionary<string, FileIndex>(StringComparer.OrdinalIgnoreCase);
        FileIndex? Idx(string p)
        {
            if (indexCache.TryGetValue(p, out var c)) return c;
            var fi = IndexFile(p);
            if (fi != null) indexCache[p] = fi;
            return fi;
        }

        var tally = new Dictionary<string, int>();
        foreach (var f in targets.OrderBy(x => x))
        {
            var b = File.ReadAllBytes(f);
            var pf = SerializedFileParser.Parse(b);
            if (pf.Error != null) continue;
            var self = Idx(Path.GetFullPath(f));
            if (self == null || self.Error != null) continue;
            foreach (var h in CollectPPtrs(b, pf))
            {
                if (h.FileId == 0) continue;
                if (classFilter != 0 && !SourceMatchesClass(h.Source, classFilter)) continue;
                int idx = h.FileId - 1;
                string ext = (idx >= 0 && idx < self.Externals.Count) ? self.Externals[idx].PathName : "<OUT OF RANGE>";
                string? tp = (idx >= 0 && idx < self.Externals.Count) ? ResolveExternalPath(dataDir, ext) : null;
                string cls = "?", nm = "?";
                if (tp != null)
                {
                    var ti = Idx(tp);
                    if (ti != null && ti.Error == null && ti.ByPathId.TryGetValue(h.PathId, out var o))
                    {
                        int cid = ti.ClassOf(o);
                        cls = Types.Known.TryGetValue(cid, out var n) ? $"{n}({cid})" : cid.ToString();
                        nm = ReadLeadingName(tp, ti.DataOffset, o) ?? "<no leading name>";
                    }
                    else cls = "<pathId not in target>";
                }
                string key = $"{self.Name} | {h.Source} | fileId={h.FileId} -> \"{ext}\" | pathId={h.PathId} | {cls} | \"{nm}\"";
                tally[key] = tally.TryGetValue(key, out var tc) ? tc + 1 : 1;
            }
        }
        Console.WriteLine($"distinct external references ({tally.Count}), with occurrence counts:");
        foreach (var kv in tally.OrderByDescending(x => x.Value).ThenBy(x => x.Key))
            Console.WriteLine($"   x{kv.Value,-4} {kv.Key}");
    }

    // The class a PPtr field is declared to point at, from the already-validated layouts. 0 = no constraint.
    static int ExpectedClass(string source) => source switch
    {
        "MonoBehaviour.m_Script" => 115,     // MonoScript
        "Material.m_Shader" => 48,           // Shader
        "MeshFilter.m_Mesh" => 43,           // Mesh
        "MeshFilter.m_GameObject" => 1,
        "MonoBehaviour.m_GameObject" => 1,
        "Transform.m_GameObject" => 1,
        "GameObject.m_Component" => 0,       // any Component subclass
        _ => 0,
    };

    static bool SourceMatchesClass(string source, int classId) => classId switch
    {
        1 => source.StartsWith("GameObject."),
        4 => source.StartsWith("Transform."),
        21 => source.StartsWith("Material."),
        33 => source.StartsWith("MeshFilter."),
        114 => source.StartsWith("MonoBehaviour."),
        43 => source == "MeshFilter.m_Mesh",
        _ => true,
    };
}
