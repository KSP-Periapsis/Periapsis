// .mu structural prober. Derives the format spec from shipped binaries; not a game loader.
using System.Text;

class R
{
    public byte[] B; public int P;
    public R(byte[] b, int p = 0) { B = b; P = p; }
    public bool Can(int n) => P + n <= B.Length;
    public uint U32() { var v = BitConverter.ToUInt32(B, P); P += 4; return v; }
    public uint PeekU32(int off = 0) => BitConverter.ToUInt32(B, P + off);
    public float F32() { var v = BitConverter.ToSingle(B, P); P += 4; return v; }
    public string? Str()
    {
        int len = 0, shift = 0, q = P;
        while (true)
        {
            if (q >= B.Length) return null;
            byte c = B[q++];
            len |= (c & 0x7F) << shift;
            if ((c & 0x80) == 0) break;
            shift += 7; if (shift > 21) return null;
        }
        if (len < 1 || len > 255 || q + len > B.Length) return null;
        for (int i = q; i < q + len; i++) if (B[i] < 0x20 || B[i] > 0x7E) return null;
        P = q + len; return Encoding.ASCII.GetString(B, q, len);
    }
    public string? PeekStr() { int s = P; var v = Str(); P = s; return v; }
}

static class Prog
{
    static int FindTextureTable(byte[] b, out int nTex)
    {
        nTex = 0;
        for (int o = 12; o + 8 <= b.Length; o++)
        {
            if (BitConverter.ToUInt32(b, o) != 12) continue;
            var r = new R(b, o + 4);
            if (!r.Can(4)) continue;
            uint count = r.U32();
            if (count == 0 || count > 64) continue;
            bool ok = true;
            for (uint i = 0; i < count; i++)
            {
                var s = r.Str(); if (s == null) { ok = false; break; }
                if (!r.Can(4)) { ok = false; break; }
                r.U32();
            }
            if (ok && r.P == b.Length) { nTex = (int)count; return o; }
        }
        return -1;
    }

    static int FindMatStart(byte[] b, int limit)
    {
        for (int o = limit - 8; o >= 12; o--)
        {
            if (BitConverter.ToUInt32(b, o) != 10) continue;
            var r = new R(b, o + 4);
            uint count = r.U32();
            if (count == 0 || count > 256) continue;
            if (r.PeekStr() == null) continue;
            return o;
        }
        return -1;
    }

    // End of object tree = start of material table, or start of texture table if no materials,
    // or EOF if neither.
    static int ObjectTreeEnd(byte[] b, out int matOff, out int texOff)
    {
        texOff = FindTextureTable(b, out _);
        matOff = FindMatStart(b, texOff > 0 ? texOff : b.Length);
        if (matOff > 0) return matOff;
        if (texOff > 0) return texOff;
        return b.Length;
    }

    static void Main(string[] args)
    {
        if (args.Length < 1)
        {
            Console.Error.WriteLine("usage: muprobe <GameData-path> [mode]");
            Console.Error.WriteLine("  <GameData-path>  GameData directory of a reference install (not bundled)");
            Console.Error.WriteLine("  modes: matidx spans meshhdr stride subtag arrays normals diag solve2 final confirm trace tagscan");
            Console.Error.WriteLine("  termination probes: recurse stop sibtest zerorun poprun popdiag stopreason nakedhead nakeddiag nakedstop");
            Console.Error.WriteLine("  tag-8 / depth probes: tag8 hexat <file> <start> <end>  depthcheck  namedump <file> [name,name,...]");
            Console.Error.WriteLine("  unidentified-field probes: unident  (tag9 8-byte gap, texture trailer, material prop types, mesh const 13)");
            Console.Error.WriteLine("  object transforms: xforms <file|pathSuffix|*|--selftest> [nameSubstr,nameSubstr,...]");
            Console.Error.WriteLine("  parent/child attachment: parenting [A|P|both]   chunkseq <file>   ptree <file> [A]   xformsp <sel> [names]   t2trail");
            Console.Error.WriteLine("  composed mesh bounds: bbox [<file|pathSuffix|*>]");
            Environment.Exit(2);
        }
        string root = args[0];
        string mode = args.Length > 1 ? args[1] : "matidx";
        var files = Directory.GetFiles(root, "*.mu", SearchOption.AllDirectories);

        if (mode == "spans") { Spans.Run(files); return; }
        if (mode == "meshhdr") { MeshProbe.Headers(files); return; }
        if (mode == "meshsolve") { MeshProbe.Solve(files); return; }
        if (mode == "stride") { Mesh2.Run(files); return; }
        if (mode == "subtag") { Mesh3.Run(files); return; }
        if (mode == "arrays") { Mesh4.Run(files); return; }
        if (mode == "normals") { Normals.Run(files); return; }
        if (mode == "diag") { Diag.Run(files); return; }
        if (mode == "solve2") { Solve2.Run(files); return; }
        if (mode == "final") { Final.Run(files); return; }
        if (mode == "confirm") { Confirm.Run(files); return; }
        if (mode == "after") { Next.After(files); return; }
        if (mode == "t25") { Next.T25(files); return; }
        if (mode == "t25b") { T25b.Run(files); return; }
        if (mode == "term") { Term.Run(files); return; }
        if (mode == "t22") { T22.Run(files); return; }
        if (mode == "sizes") { Sizes.Run(files); return; }
        if (mode == "dump") { Dump.Run(files); return; }
        if (mode == "walk") { Walk.Run(files); return; }
        if (mode == "t2") { T2.Run(files); return; }
        if (mode == "probe3") { Probe3.Run(files); return; }
        if (mode == "bundles") { Bundle.Run(root); return; }
        if (mode == "t932") { T932.Run(files); return; }
        if (mode == "extent") { Extent.Run(files); return; }
        if (mode == "t2full") { T2Full.Run(files); return; }
        if (mode == "t2parse") { T2Parse.Run(files); return; }
        if (mode == "t2diag") { T2Diag.Run(files); return; }
        if (mode == "t2diag2") { T2Diag2.Run(files); return; }
        if (mode == "t2tail") { T2Tail.Run(files); return; }
        if (mode == "t32") { T32.Run(files); return; }
        if (mode == "t9") { T9.Run(files); return; }
        if (mode == "t9p") { T9Parse.Run(files); return; }
        if (mode == "t9dbg") { T9Dbg.Run(files); return; }
        if (mode == "t9sub") { T9Sub.Run(files); return; }
        if (mode == "t20") { T20.Run(files); return; }
        if (mode == "t20b") { T20b.Run(files); return; }
        if (mode == "t20c") { T20c.Run(files); return; }
        if (mode == "t9f") { T9Final.Run(files); return; }
        if (mode == "recurse") { Recurse.Run(files); return; }
        if (mode == "stop") { Stop.Run(files); return; }
        if (mode == "sibtest") { SibTest.Run(files); return; }
        if (mode == "zerorun") { ZeroRun.Run(files); return; }
        if (mode == "poprun") { PopRun.Run(files); return; }
        if (mode == "popdiag") { PopDiag.Run(files, args.Length > 2 ? args[2] : ""); return; }
        if (mode == "stopreason") { StopReason.Run(files); return; }
        if (mode == "nakedhead") { NakedHead.Run(files); return; }
        if (mode == "nakeddiag") { NakedDiag.Run(files, args.Length > 2 ? args[2] : ""); return; }
        if (mode == "nakedstop") { NakedStopReason.Run(files); return; }
        if (mode == "tag8") { Tag8.Run(files); return; }
        if (mode == "hexat") { HexAt.Run(files, args[2], int.Parse(args[3]), int.Parse(args[4])); return; }
        if (mode == "depthcheck") { DepthCheck.Run(files); return; }
        if (mode == "namedump") { NameDump.Run(files, args[2], args.Length > 3 ? args[3].Split(',') : Array.Empty<string>()); return; }
        if (mode == "unident") { Unident.Run(files); return; }
        if (mode == "xformsp") { XformP.Run(files, root, args.Length > 2 ? args[2] : "*", args.Length > 3 ? args[3] : ""); return; }
        if (mode == "ptree") { PTree.Run(files, args[2], args.Length > 3 && args[3] == "A"); return; }
        if (mode == "parenting") { Parenting.Run(files, args.Length > 2 ? args[2] : "both"); return; }
        if (mode == "t2trail") { T2Trail.Run(files); return; }
        if (mode == "chunkseq") { ChunkSeq.Run(files, args[2]); return; }
        if (mode == "xforms") { Xform.Run(files, root, args.Length > 2 ? args[2] : "*", args.Length > 3 ? args[3] : ""); return; }
        if (mode == "bbox") { BBox.Run(files, root, args.Length > 2 ? args[2] : "*"); return; }

        if (mode == "matidx")
        {
            // For versions 0-3: group material payload signatures by shader index.
            var sig = new Dictionary<string, int>();
            var byIdx = new Dictionary<uint, HashSet<int>>();
            var namesByIdx = new Dictionary<uint, HashSet<string>>();
            foreach (var f in files)
            {
                var b = File.ReadAllBytes(f);
                uint ver = BitConverter.ToUInt32(b, 4);
                if (ver > 3) continue;
                int end = ObjectTreeEnd(b, out int matOff, out int texOff);
                if (matOff < 0) continue;
                int stop = texOff > 0 ? texOff : b.Length;
                var r = new R(b, matOff + 4);
                uint count = r.U32();
                for (uint i = 0; i < count && r.P < stop; i++)
                {
                    var name = r.Str(); if (name == null) break;
                    if (!r.Can(4)) break;
                    uint idx = r.U32();
                    // measure payload until next material name or stop
                    int start = r.P, payload = 0;
                    while (r.P < stop)
                    {
                        if (i + 1 < count && r.PeekStr() is string nxt && nxt.Length > 1) break;
                        if (!r.Can(4)) break;
                        r.P += 4; payload += 4;
                    }
                    if (!byIdx.TryGetValue(idx, out var set)) byIdx[idx] = set = new();
                    set.Add(payload);
                    if (!namesByIdx.TryGetValue(idx, out var ns)) namesByIdx[idx] = ns = new();
                    if (ns.Count < 6) ns.Add(name);
                    string k = $"{idx}:{payload}";
                    sig[k] = sig.TryGetValue(k, out var c) ? c + 1 : 1;
                }
            }
            Console.WriteLine("shaderIdx  payloadBytes(floats)  occurrences   sample material names");
            foreach (var kv in sig.OrderBy(k => int.Parse(k.Key.Split(':')[0])).ThenBy(k => int.Parse(k.Key.Split(':')[1])))
            {
                var parts = kv.Key.Split(':');
                uint idx = uint.Parse(parts[0]); int pay = int.Parse(parts[1]);
                var ns = namesByIdx.TryGetValue(idx, out var s) ? string.Join(", ", s.Take(4)) : "";
                Console.WriteLine($"{idx,9}  {pay,6} ({pay / 4,2} vals)  {kv.Value,11}   {ns}");
            }
        }
        else if (mode == "trace")
        {
            // Token trace of the object-tree region of one file.
            string target = args.Length > 2 ? args[2] : "";
            var f = files.First(x => Path.GetFileName(x).Equals(target, StringComparison.OrdinalIgnoreCase)
                                   || x.EndsWith(target, StringComparison.OrdinalIgnoreCase));
            var b = File.ReadAllBytes(f);
            uint ver = BitConverter.ToUInt32(b, 4);
            int end = ObjectTreeEnd(b, out int matOff, out int texOff);
            Console.WriteLine($"{Path.GetFileName(f)}  ver={ver}  len={b.Length}  objectTree=[8,{end})  mat@{matOff} tex@{texOff}");
            var r = new R(b, 8);
            int limit = args.Length > 3 ? int.Parse(args[3]) : 60;
            int shown = 0;
            while (r.P < end && shown < limit)
            {
                int at = r.P;
                var s = r.PeekStr();
                if (s != null && s.Length >= 2) { r.Str(); Console.WriteLine($"  @{at,7} STR   \"{s}\""); shown++; continue; }
                if (!r.Can(4)) break;
                uint u = r.PeekU32(); float fl = BitConverter.ToSingle(b, at); r.P += 4;
                string fs = (Math.Abs(fl) > 1e-8 && Math.Abs(fl) < 1e9) ? fl.ToString("0.####") : "-";
                Console.WriteLine($"  @{at,7} u32={u,-11} f32={fs}");
                shown++;
            }
            Console.WriteLine($"  ... stopped at {r.P} (tree end {end})");
        }
        else if (mode == "tagscan")
        {
            // After each object's tag24 chunk (tag string + layer), record the NEXT u32.
            // That is a chunk tag in this version. Builds the per-version tag vocabulary.
            var byVer = new Dictionary<uint, Dictionary<uint, int>>();
            foreach (var f in files)
            {
                var b = File.ReadAllBytes(f);
                uint ver = BitConverter.ToUInt32(b, 4);
                int end = ObjectTreeEnd(b, out _, out _);
                if (!byVer.TryGetValue(ver, out var d)) byVer[ver] = d = new();
                // scan for the literal pattern: u32==24, string, u32 layer, u32 nextTag
                for (int o = 8; o + 12 < end; o++)
                {
                    if (BitConverter.ToUInt32(b, o) != 24) continue;
                    var r = new R(b, o + 4);
                    var tag = r.Str();
                    if (tag == null) continue;
                    if (!r.Can(8)) continue;
                    uint layer = r.U32();
                    if (layer > 31) continue;
                    uint next = r.U32();
                    d[next] = d.TryGetValue(next, out var c) ? c + 1 : 1;
                }
            }
            Console.WriteLine("tag value observed immediately after the tag-24 (tag,layer) chunk, per version:\n");
            foreach (var kv in byVer.OrderBy(k => k.Key))
            {
                Console.WriteLine($"--- version {kv.Key} ---");
                foreach (var t in kv.Value.OrderByDescending(x => x.Value))
                    Console.WriteLine($"    tag {t.Key,4}  x{t.Value}");
            }
        }
    }
}
