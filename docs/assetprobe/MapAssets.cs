// Instruments for doc 14 SS7.14. Two modes:
//
//   mapassets <scriptId>  -- validates the "named 2D byte-map asset" layout across every instance of a
//       scriptId. The acceptance test is exact byte consumption (04 SS3): header + name + w/h/bpp + a
//       length-prefixed byte array + one trailing int32 must land precisely on the object's end, and the
//       declared array length must equal w*h*bpp independently. Random bytes cannot satisfy both at once,
//       which is what makes this an oracle rather than a plausible reading (05).
//
//   refsto <pathId,...>   -- reverse reference lookup: which MonoBehaviour instances anywhere in the file
//       carry a PPtr to the given pathIds, at what relative offset, on which GameObject. Needed because the
//       forward scan (scanpptr) can only answer "what does X point at", and the question here is the
//       opposite: "who points at this asset". doc 14 SS7.10's Texture2D-only sweep is exactly the check that
//       missed these, so the reverse direction is the one that closes it.
using System.Text;

static class MapAssets
{
    public static void Run(string[] files, string scriptIdHex)
    {
        var target = Convert.FromHexString(scriptIdHex);
        int total = 0, headerOne = 0, arrayMatchesGeometry = 0, consumesExactly = 0, trailingIsStride = 0;
        var rows = new List<string>();
        var anomalies = new List<string>();
        foreach (var f in files)
        {
            var b = File.ReadAllBytes(f);
            var pf = SerializedFileParser.Parse(b);
            if (pf.Error != null) continue;
            foreach (var o in pf.Objects)
            {
                if (o.TypeId < 0 || o.TypeId >= pf.Types.Count) continue;
                var te = pf.Types[o.TypeId];
                if (te.ClassId != 114 || te.ScriptId == null || !te.ScriptId.AsSpan().SequenceEqual(target)) continue;
                long objStart = pf.H.DataOffset + o.ByteOffset;
                long objEnd = objStart + o.ByteSize;
                var mb = MonoBehaviourBaseParser.Parse(b, objStart, objEnd);
                if (mb.Error != null) { anomalies.Add($"pathId={o.PathId} base parse error {mb.Error}"); continue; }
                int cs = (int)mb.ParseEnd;
                int customLen = (int)(objEnd - cs);
                total++;

                int ver = BitConverter.ToInt32(b, cs);
                if (ver == 1) headerOne++;
                int nameLen = BitConverter.ToInt32(b, cs + 4);
                if (nameLen < 0 || nameLen > 256 || 8 + nameLen > customLen)
                { anomalies.Add($"pathId={o.PathId} implausible inner name length {nameLen}"); continue; }
                string name = Encoding.ASCII.GetString(b, cs + 8, nameLen);
                int p = 8 + nameLen;
                if (p % 4 != 0) p += 4 - p % 4;          // aligned string (doc 14 SS2)
                int w = BitConverter.ToInt32(b, cs + p);
                int h = BitConverter.ToInt32(b, cs + p + 4);
                int bpp = BitConverter.ToInt32(b, cs + p + 8);
                long arrLen = BitConverter.ToInt32(b, cs + p + 12);
                int dataStart = p + 16;
                long geom = (long)w * h * bpp;
                bool geomOk = arrLen == geom;
                if (geomOk) arrayMatchesGeometry++;
                long afterArray = dataStart + arrLen;
                bool exact = afterArray + 4 == customLen;
                if (exact) consumesExactly++;
                long trailing = afterArray + 4 <= customLen ? BitConverter.ToInt32(b, cs + (int)afterArray) : -1;
                bool strideOk = trailing == (long)w * bpp;
                if (strideOk) trailingIsStride++;
                rows.Add($"  {name,-28} {w,6} x {h,-6} bpp={bpp}  arrayLen={arrLen,-11} " +
                         $"geom={(geomOk ? "OK" : $"MISMATCH({geom})"),-16} exact={(exact ? "OK" : $"slack {customLen - afterArray - 4}"),-14} trailing={trailing} ({(strideOk ? "= w*bpp" : "NOT w*bpp")})");
                if (!geomOk || !exact || !strideOk)
                    anomalies.Add($"pathId={o.PathId} \"{name}\" geomOk={geomOk} exact={exact} strideOk={strideOk}");
            }
        }
        Console.WriteLine($"scriptId={scriptIdHex}: {total} instance(s)");
        foreach (var r in rows.OrderBy(x => x)) Console.WriteLine(r);
        Console.WriteLine($"\n  header int32 == 1                                : {headerOne} of {total}");
        Console.WriteLine($"  declared array length == width*height*bpp        : {arrayMatchesGeometry} of {total}");
        Console.WriteLine($"  layout consumes the object EXACTLY (zero slack)  : {consumesExactly} of {total}");
        Console.WriteLine($"  trailing int32 == width*bpp (row stride)         : {trailingIsStride} of {total}");
        if (anomalies.Count > 0) { Console.WriteLine("\nanomalies:"); foreach (var a in anomalies) Console.WriteLine($"   {a}"); }
        else Console.WriteLine("\n  zero anomalies.");
    }

    public static void RefsTo(string[] files, HashSet<long> pathIds)
    {
        foreach (var f in files)
        {
            var b = File.ReadAllBytes(f);
            var pf = SerializedFileParser.Parse(b);
            if (pf.Error != null) continue;
            var byPathId = pf.Objects.ToDictionary(o => o.PathId);
            if (!pathIds.Any(byPathId.ContainsKey)) continue;

            // owning GameObject name for each component pathId, plus each target's own m_Name
            var ownerOf = new Dictionary<long, string>();
            foreach (var o in pf.Objects)
            {
                if (o.TypeId < 0 || o.TypeId >= pf.Types.Count || pf.Types[o.TypeId].ClassId != 1) continue;
                long gs = pf.H.DataOffset + o.ByteOffset;
                var g = GameObjectParser.Parse(b, gs, gs + o.ByteSize);
                if (g.Error != null) continue;
                foreach (var c in g.Components) if (c.FileId == 0) ownerOf[c.PathId] = g.Name;
            }
            var targetName = new Dictionary<long, string>();
            foreach (var id in pathIds)
            {
                if (!byPathId.TryGetValue(id, out var t)) continue;
                long ts = pf.H.DataOffset + t.ByteOffset;
                var tm = MonoBehaviourBaseParser.Parse(b, ts, ts + t.ByteSize);
                targetName[id] = tm.Error == null ? tm.Name : "?";
            }

            foreach (var o in pf.Objects)
            {
                if (o.TypeId < 0 || o.TypeId >= pf.Types.Count) continue;
                var te = pf.Types[o.TypeId];
                if (te.ClassId != 114) continue;
                long objStart = pf.H.DataOffset + o.ByteOffset;
                long objEnd = objStart + o.ByteSize;
                if (o.ByteSize > 4_000_000) continue;     // skip the map payloads themselves
                var mb = MonoBehaviourBaseParser.Parse(b, objStart, objEnd);
                if (mb.Error != null) continue;
                int cs = (int)mb.ParseEnd;
                int customLen = (int)(objEnd - cs);
                for (int off = 0; off + 12 <= customLen; off += 4)
                {
                    if (BitConverter.ToInt32(b, cs + off) != 0) continue;
                    long pid = BitConverter.ToInt64(b, cs + off + 4);
                    if (!pathIds.Contains(pid)) continue;
                    string sid = te.ScriptId != null ? BitConverter.ToString(te.ScriptId).Replace("-", "") : "?";
                    string owner = ownerOf.TryGetValue(o.PathId, out var on) ? on : "<none>";
                    Console.WriteLine($"{Path.GetFileName(f)}: scriptId={sid} size={o.ByteSize,-7} onGO=\"{owner}\" pathId={o.PathId,-7} +{off,-5} -> \"{targetName.GetValueOrDefault(pid, "?")}\" (pathId={pid})");
                }
            }
        }
    }
}
