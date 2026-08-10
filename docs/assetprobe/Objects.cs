// SerializedFile object-table parser. Type-entry and object-entry layouts derived and
// cross-checked against: (a) the file-size oracle in the header, (b) object byteOffset+
// byteSize tiling exactly to end-of-file for a single-object file, (c) the well-known
// Unity string "Library/unity default resources" landing exactly where the externals
// table predicts it. See format-docs/09-*.md for the write-up.
using System.Text;

class ObjEntry
{
    public long PathId;
    public uint ByteOffset;
    public uint ByteSize;
    public int TypeId;
}

class ParsedFile
{
    public Header H = new();
    public List<TypeEntry> Types = new();
    public List<ObjEntry> Objects = new();
    public string? Error;
    public int EndPos;   // where parsing stopped (for tiling checks)
}

static class SerializedFileParser
{
    public static ParsedFile Parse(byte[] b)
    {
        var pf = new ParsedFile();
        try
        {
            var h = Header.Read(b);
            pf.H = h;
            var le = new LE(b, h.TypeTableStart);
            for (int i = 0; i < h.TypeCount; i++)
            {
                var t = new TypeEntry { ClassId = le.I32() };
                t.IsStrippedType = le.U8() != 0;
                t.ScriptTypeIndex = le.I16();
                if (t.ClassId == 114)
                {
                    t.ScriptId = new byte[16];
                    Array.Copy(b, le.P, t.ScriptId, 0, 16);
                    le.P += 16;
                }
                t.OldTypeHash = new byte[16];
                Array.Copy(b, le.P, t.OldTypeHash, 0, 16);
                le.P += 16;
                pf.Types.Add(t);
            }
            int objectCount = le.I32();
            if (objectCount < 0 || objectCount > 2_000_000) { pf.Error = $"implausible objectCount {objectCount}"; return pf; }
            int rem = le.P % 4;
            if (rem != 0) le.P += 4 - rem;   // align to 4 bytes before the object array (hypothesis, being tested)
            for (int i = 0; i < objectCount; i++)
            {
                var o = new ObjEntry
                {
                    PathId = le.I64(),
                    ByteOffset = le.U32(),
                    ByteSize = le.U32(),
                    TypeId = le.I32(),
                };
                pf.Objects.Add(o);
            }
            pf.EndPos = le.P;
        }
        catch (Exception ex) { pf.Error = ex.GetType().Name + ": " + ex.Message; }
        return pf;
    }
}

static class Objects
{
    public static void Run(string[] files, string? which)
    {
        var targets = which != null ? files.Where(x => Path.GetFileName(x).Equals(which, StringComparison.OrdinalIgnoreCase)).ToArray() : files;
        int total = 0, ok = 0, fail = 0, tileMismatch = 0;
        var classCounts = new Dictionary<int,int>();
        var failReasons = new Dictionary<string,int>();
        var scriptTypeIdxSeen = new HashSet<short>();
        foreach (var f in targets)
        {
            var b = File.ReadAllBytes(f);
            var pf = SerializedFileParser.Parse(b);
            total++;
            if (pf.Error != null) { fail++; failReasons[pf.Error] = failReasons.TryGetValue(pf.Error, out var c) ? c + 1 : 1; continue; }
            foreach (var t in pf.Types) scriptTypeIdxSeen.Add(t.ScriptTypeIndex);

            // tiling oracle: sort objects by byteOffset, check they don't overlap and
            // that the last one's end matches fileSize - dataOffset
            var sorted = pf.Objects.OrderBy(o => o.ByteOffset).ToList();
            bool tileOk = true;
            long expectEnd = pf.H.FileSize - pf.H.DataOffset;
            long cursor = 0;
            foreach (var o in sorted)
            {
                if (o.ByteOffset < cursor) { tileOk = false; break; }
                // Unity pads each object to 8-byte alignment; allow the gap but not an overlap
                cursor = o.ByteOffset + o.ByteSize;
            }
            if (sorted.Count > 0 && cursor != expectEnd)
            {
                // allow up to 7 bytes of trailing alignment padding
                if (expectEnd - cursor < 0 || expectEnd - cursor > 7) tileOk = false;
            }
            if (!tileOk) tileMismatch++; else ok++;

            foreach (var o in pf.Objects)
            {
                int cid = (o.TypeId >= 0 && o.TypeId < pf.Types.Count) ? pf.Types[o.TypeId].ClassId : -999;
                classCounts[cid] = classCounts.TryGetValue(cid, out var c2) ? c2 + 1 : 1;
            }

            if (which != null)
            {
                Console.WriteLine($"file={Path.GetFileName(f)} objects={pf.Objects.Count} tileOk={tileOk} endPos={pf.EndPos} (metadataSize={pf.H.MetadataSize})");
                foreach (var o in pf.Objects.Take(20))
                {
                    int cid = (o.TypeId >= 0 && o.TypeId < pf.Types.Count) ? pf.Types[o.TypeId].ClassId : -999;
                    string name = Types.Known.TryGetValue(cid, out var n) ? n : $"class{cid}";
                    Console.WriteLine($"   pathId={o.PathId,-8} byteOffset={o.ByteOffset,-10} byteSize={o.ByteSize,-10} typeId={o.TypeId,-3} class={cid,-5} ({name})");
                }
            }
        }
        Console.WriteLine($"\nfiles={total}  parsedOk(struct)={total-fail}  parseFail={fail}  tileExact={ok}  tileMismatch={tileMismatch}");
        if (failReasons.Count > 0) { Console.WriteLine("fail reasons:"); foreach (var kv in failReasons) Console.WriteLine($"   {kv.Key} x{kv.Value}"); }
        Console.WriteLine($"\ndistinct scriptTypeIndex values seen across all type entries: {string.Join(",", scriptTypeIdxSeen.OrderBy(x=>x))}");
        Console.WriteLine("\nobject counts by class ID (across all files scanned):");
        foreach (var kv in classCounts.OrderByDescending(x => x.Value).Take(25))
        {
            string name = Types.Known.TryGetValue(kv.Key, out var n) ? n : "?";
            Console.WriteLine($"   class={kv.Key,-6} x{kv.Value,-8} {name}");
        }
    }
}
