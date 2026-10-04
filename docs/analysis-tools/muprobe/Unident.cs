// Investigates several still-unidentified fields (doc 02 SS10 item 3), corpus-wide:
//   a) the 8 mystery bytes in tag 9 (skinned mesh) between bone weights and bind poses
//   c) the trailing uint32 on texture-table entries
//   d) material property type tags 1 and 2 (0/3/4 already confirmed; 1/2 never observed?)
//   e) whether the mesh header's constant 13 is truly invariant
static class Unident
{
    // ---- (a) tag 9's 8 mystery bytes ----
    public static void TagNineGap(string[] files)
    {
        var asU32Pair = new Dictionary<(uint,uint),int>();
        var asFloatPair = new List<(uint,uint,uint,uint,string)>();
        int n = 0;
        int matchesBones = 0, total2 = 0;
        foreach (var f in files)
        {
            var b = File.ReadAllBytes(f);
            int treeEnd = Anchor.ObjectTreeEnd(b);
            foreach (var (s, e) in MeshProbe.EnumSpans(b, treeEnd))
            {
                int p = s;
                while (p < e)
                {
                    long end = Walk.ChunkEnd(b, p, e, out uint tag);
                    if (tag == 9)
                    {
                        long got = T9Final.Parse(b, p, e);
                        if (got >= 0)
                        {
                            // re-derive the gap position the same way T9Final does
                            int q = p + 4 + 8 + 24 + 4 + 1;
                            uint bones = BitConverter.ToUInt32(b, q); q += 4;
                            for (uint i = 0; i < bones; i++) T2Parse.StrictStr(b, ref q, e);
                            uint vc = BitConverter.ToUInt32(b, q + 4);
                            long r = q + 12;
                            var comps = new Dictionary<uint,int>(){ {14,3},{15,2},{16,2},{17,3},{18,4} };
                            while (true)
                            {
                                uint t = BitConverter.ToUInt32(b, (int)r);
                                if (t == 20) { r += 4 + (long)vc * 32; break; }
                                r += 4 + (long)vc * comps[t] * 4;
                            }
                            // r now points at the 8 mystery bytes
                            uint u0 = BitConverter.ToUInt32(b, (int)r), u1 = BitConverter.ToUInt32(b, (int)r + 4);
                            asU32Pair[(u0,u1)] = asU32Pair.TryGetValue((u0,u1), out var c) ? c + 1 : 1;
                            if (asFloatPair.Count < 30) asFloatPair.Add((u0, u1, vc, bones, Path.GetFileName(f)));
                            n++;
                            total2++;
                            if (u1 == bones) matchesBones++;
                        }
                        break;
                    }
                    if (end < 0 || end > e) break;
                    p = (int)end;
                }
            }
        }
        Console.WriteLine($"=== (a) tag 9's 8 mystery bytes: {n} skinned meshes ===");
        Console.WriteLine("as two uint32s:");
        foreach (var kv in asU32Pair.OrderByDescending(x => x.Value).Take(15))
            Console.WriteLine($"   ({kv.Key.Item1}, {kv.Key.Item2})  x{kv.Value}");
        Console.WriteLine($"\nsecond uint32 equals boneCount: {matchesBones} of {total2}");
        Console.WriteLine("sample rows (u0, u1, vertexCount, boneCount, file):");
        foreach (var (u0, u1, vc, bones, name) in asFloatPair)
            Console.WriteLine($"   ({u0}, {u1})  vc={vc} bones={bones}  {name}");
        Console.WriteLine();
    }

    // ---- (c) texture-table trailing uint32 ----
    public static void TexTrailer(string[] files)
    {
        var dist = new Dictionary<uint,int>();
        var nonZeroExamples = new List<string>();
        int total = 0;
        foreach (var f in files)
        {
            var b = File.ReadAllBytes(f);
            for (int o = 12; o + 8 <= b.Length; o++)
            {
                if (BitConverter.ToUInt32(b, o) != 12) continue;
                var r = new R(b, o + 4);
                if (!r.Can(4)) continue;
                uint count = r.U32();
                if (count == 0 || count > 64) continue;
                bool ok = true;
                var entries = new List<(string,uint)>();
                for (uint i = 0; i < count; i++)
                {
                    var name = r.Str();
                    if (name == null) { ok = false; break; }
                    if (!r.Can(4)) { ok = false; break; }
                    uint trailer = r.U32();
                    entries.Add((name, trailer));
                }
                if (ok && r.P == b.Length)
                {
                    foreach (var (name, trailer) in entries)
                    {
                        dist[trailer] = dist.TryGetValue(trailer, out var c) ? c + 1 : 1;
                        total++;
                        if (trailer != 0 && nonZeroExamples.Count < 200)
                            nonZeroExamples.Add($"{Path.GetFileName(f)}: \"{name}\" -> {trailer}");
                    }
                    break;   // found the real, EOF-terminated texture table for this file
                }
                // not a match at this offset -- keep scanning forward for the real table
            }
        }
        Console.WriteLine($"=== (c) texture-table trailing uint32: {total} entries ===");
        foreach (var kv in dist.OrderByDescending(x => x.Value).Take(10))
            Console.WriteLine($"   value={kv.Key}  x{kv.Value}");
        if (nonZeroExamples.Count > 0)
        {
            Console.WriteLine("non-zero examples:");
            foreach (var e in nonZeroExamples) Console.WriteLine($"   {e}");
        }
        Console.WriteLine();
    }

    public static void TexTrailerHypothesis(string[] files)
    {
        string[] normalHints = { "normal", "nrm", "_n.", "_n_" };
        int val1Total = 0, val1LooksNormal = 0, val0Total = 0, val0LooksNormal = 0;
        var val0NormalExamples = new List<string>();
        foreach (var f in files)
        {
            var b = File.ReadAllBytes(f);
            for (int o = 12; o + 8 <= b.Length; o++)
            {
                if (BitConverter.ToUInt32(b, o) != 12) continue;
                var r = new R(b, o + 4);
                if (!r.Can(4)) continue;
                uint count = r.U32();
                if (count == 0 || count > 64) continue;
                bool ok = true;
                var entries = new List<(string,uint)>();
                for (uint i = 0; i < count; i++)
                {
                    var name = r.Str();
                    if (name == null) { ok = false; break; }
                    if (!r.Can(4)) { ok = false; break; }
                    entries.Add((name, r.U32()));
                }
                if (ok && r.P == b.Length)
                {
                    foreach (var (name, trailer) in entries)
                    {
                        string lower = name.ToLowerInvariant();
                        bool looksNormal = normalHints.Any(h => lower.Contains(h));
                        if (trailer == 1) { val1Total++; if (looksNormal) val1LooksNormal++; }
                        else { val0Total++; if (looksNormal) { val0LooksNormal++; if (val0NormalExamples.Count < 10) val0NormalExamples.Add($"{Path.GetFileName(f)}: \"{name}\" -> 0"); } }
                    }
                    break;
                }
            }
        }
        Console.WriteLine("=== (c continued) does trailer==1 predict a normal-map-looking filename? ===");
        Console.WriteLine($"   trailer=1: {val1Total} total, {val1LooksNormal} look like normal maps ({(val1Total>0?val1LooksNormal*100.0/val1Total:0):0.0}%)");
        Console.WriteLine($"   trailer=0: {val0Total} total, {val0LooksNormal} look like normal maps ({(val0Total>0?val0LooksNormal*100.0/val0Total:0):0.0}%)");
        if (val0NormalExamples.Count > 0)
        {
            Console.WriteLine("   trailer=0 but normal-map-looking name (exceptions):");
            foreach (var e in val0NormalExamples) Console.WriteLine($"      {e}");
        }
        Console.WriteLine();
    }

    // ---- (c continued) cross-reference texture-table trailer against which MATERIAL
    // PROPERTY actually binds each texture index (a much stronger signal than filename) ----
    public static void TexTrailerVsBumpMap(string[] files)
    {
        var trailerByPropName = new Dictionary<string, (int zero, int one)>();
        int filesUsed = 0;
        int boundZero = 0, boundOne = 0, unboundZero = 0, unboundOne = 0;
        foreach (var f in files)
        {
            var b = File.ReadAllBytes(f);
            uint ver = BitConverter.ToUInt32(b, 4);
            if (ver < 4) continue;   // named-shader scheme + named texture-table needed together

            // texture table: must be findable and end exactly at EOF
            int texOff = -1; var texTrailers = new List<uint>();
            for (int o = 12; o + 8 <= b.Length; o++)
            {
                if (BitConverter.ToUInt32(b, o) != 12) continue;
                var r = new R(b, o + 4);
                if (!r.Can(4)) continue;
                uint count = r.U32();
                if (count == 0 || count > 64) continue;
                bool ok = true; var trailers = new List<uint>();
                for (uint i = 0; i < count; i++)
                {
                    if (r.Str() == null) { ok = false; break; }
                    if (!r.Can(4)) { ok = false; break; }
                    trailers.Add(r.U32());
                }
                if (ok && r.P == b.Length) { texOff = o; texTrailers = trailers; break; }
            }
            if (texOff < 0) continue;

            int matOff = Anchor.FindMatStart(b, texOff);
            if (matOff < 0) continue;
            filesUsed++;

            var referenced = new bool[texTrailers.Count];
            var r2 = new R(b, matOff + 4);
            if (!r2.Can(4)) continue;
            uint matCount = r2.U32();
            for (uint m = 0; m < matCount && r2.P < texOff; m++)
            {
                if (r2.Str() == null) break;
                if (r2.Str() == null) break;
                if (!r2.Can(4)) break;
                uint propCount = r2.U32();
                if (propCount > 64) break;
                bool bad = false;
                for (uint pI = 0; pI < propCount && !bad; pI++)
                {
                    var pname = r2.Str(); if (pname == null) { bad = true; break; }
                    if (!r2.Can(4)) { bad = true; break; }
                    uint ptype = r2.U32();
                    if (ptype == 4)
                    {
                        if (!r2.Can(20)) { bad = true; break; }
                        uint texIdx = r2.U32(); r2.P += 16;
                        if (texIdx < texTrailers.Count)
                        {
                            referenced[texIdx] = true;
                            uint tr = texTrailers[(int)texIdx];
                            trailerByPropName.TryGetValue(pname, out var cur);
                            trailerByPropName[pname] = tr == 0 ? (cur.zero + 1, cur.one) : (cur.zero, cur.one + 1);
                        }
                    }
                    else
                    {
                        int payload = ptype switch { 0 => 16, 3 => 4, _ => -1 };
                        if (payload < 0) { bad = true; break; }
                        if (!r2.Can(payload)) { bad = true; break; }
                        r2.P += payload;
                    }
                }
                if (bad) break;
            }
            for (int i = 0; i < texTrailers.Count; i++)
            {
                bool bound = referenced[i]; uint tr = texTrailers[i];
                if (bound && tr == 0) boundZero++; else if (bound && tr == 1) boundOne++;
                else if (!bound && tr == 0) unboundZero++; else if (!bound && tr == 1) unboundOne++;
            }
        }
        Console.WriteLine($"=== (c continued) texture-table trailer by the material property that binds it ({filesUsed} files) ===");
        foreach (var kv in trailerByPropName.OrderByDescending(x => x.Value.zero + x.Value.one))
            Console.WriteLine($"   {kv.Key,-24} trailer=0: {kv.Value.zero,-5} trailer=1: {kv.Value.one}");
        Console.WriteLine($"\n   bound-by-some-property & trailer=0   : {boundZero}");
        Console.WriteLine($"   bound-by-some-property & trailer=1   : {boundOne}");
        Console.WriteLine($"   unbound (no property references it) & trailer=0 : {unboundZero}");
        Console.WriteLine($"   unbound (no property references it) & trailer=1 : {unboundOne}");
        Console.WriteLine();
    }

    // ---- (d) material property type tags ----
    public static void PropTypes(string[] files)
    {
        var typeDist = new Dictionary<uint,int>();
        var typeExamples = new Dictionary<uint, List<string>>();
        foreach (var f in files)
        {
            var b = File.ReadAllBytes(f);
            uint ver = BitConverter.ToUInt32(b, 4);
            if (ver < 4) continue;   // named-shader scheme only (SS7.1)
            int matOff = Anchor.FindMatStart(b, b.Length);
            if (matOff < 0) continue;
            var r = new R(b, matOff + 4);
            if (!r.Can(4)) continue;
            uint matCount = r.U32();
            for (uint m = 0; m < matCount && r.P < b.Length; m++)
            {
                var name = r.Str(); if (name == null) break;
                var shader = r.Str(); if (shader == null) break;
                if (!r.Can(4)) break;
                uint propCount = r.U32();
                if (propCount > 64) break;
                bool bad = false;
                for (uint pI = 0; pI < propCount && !bad; pI++)
                {
                    var pname = r.Str(); if (pname == null) { bad = true; break; }
                    if (!r.Can(4)) { bad = true; break; }
                    uint ptype = r.U32();
                    int payload = ptype switch { 0 => 16, 3 => 4, 4 => 20, _ => -1 };
                    if (payload < 0)
                    {
                        typeDist[ptype] = typeDist.TryGetValue(ptype, out var c) ? c + 1 : 1;
                        if (!typeExamples.TryGetValue(ptype, out var lst)) typeExamples[ptype] = lst = new();
                        // measure payload size by finding where the NEXT thing that looks
                        // like a valid property-name string (or end of this material's
                        // property list) begins, scanning forward byte by byte
                        int measuredSize = -1;
                        for (int cand = r.P; cand < r.P + 64 && cand < b.Length; cand++)
                        {
                            var rr = new R(b, cand);
                            var maybeName = rr.PeekStr();
                            if (maybeName != null && maybeName.Length >= 3 && maybeName.All(ch => char.IsLetter(ch) || ch=='_' || char.IsDigit(ch)))
                            { measuredSize = cand - r.P; break; }
                        }
                        if (lst.Count < 5) lst.Add($"{Path.GetFileName(f)}: material=\"{name}\" shader=\"{shader}\" prop=\"{pname}\"  measuredPayloadBytes={measuredSize}");
                        bad = true; break;   // can't know payload size for sure, stop scanning this material safely
                    }
                    if (!r.Can(payload)) { bad = true; break; }
                    r.P += payload;
                }
                if (bad) break;
            }
        }
        Console.WriteLine("=== (d) material property type tags other than 0/3/4 ===");
        if (typeDist.Count == 0) Console.WriteLine("   none found -- types 1 and 2 do not occur anywhere in the corpus");
        foreach (var kv in typeDist.OrderByDescending(x => x.Value))
        {
            Console.WriteLine($"   type={kv.Key}  x{kv.Value}");
            foreach (var e in typeExamples[kv.Key]) Console.WriteLine($"      {e}");
        }
        Console.WriteLine();
    }

    // ---- (e) mesh header constant 13 ----
    public static void MeshConst13(string[] files)
    {
        var dist = new Dictionary<uint,int>();
        int total = 0;
        foreach (var f in files)
        {
            var b = File.ReadAllBytes(f);
            int treeEnd = Anchor.ObjectTreeEnd(b);
            foreach (var (s, e) in MeshProbe.EnumSpans(b, treeEnd))
            {
                if (BitConverter.ToUInt32(b, s) != 7 || s + 8 > e) continue;
                uint v = BitConverter.ToUInt32(b, s + 4);
                dist[v] = dist.TryGetValue(v, out var c) ? c + 1 : 1;
                total++;
            }
        }
        Console.WriteLine($"=== (e) mesh header 'constant 13' across {total} tag-7 chunks ===");
        foreach (var kv in dist.OrderByDescending(x => x.Value).Take(10))
            Console.WriteLine($"   value={kv.Key}  x{kv.Value}");
    }

    public static void Run(string[] files)
    {
        TagNineGap(files);
        TexTrailer(files);
        TexTrailerHypothesis(files);
        TexTrailerVsBumpMap(files);
        PropTypes(files);
        MeshConst13(files);
    }
}
