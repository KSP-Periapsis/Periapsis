// Blind scan for an aligned string (int32 length prefix + printable ASCII payload, doc14 SS2's encoding)
// inside a MonoBehaviour's own custom data -- same category of technique as NumericScan, just for strings.
static class StringScanMode
{
    public static void ScanStrings(string[] files, string scriptIdHex, int minLen, int maxLen)
    {
        var target = System.Convert.FromHexString(scriptIdHex);
        var byOffset = new SortedDictionary<int, List<(string owner, string val)>>();
        foreach (var f in files)
        {
            var b = File.ReadAllBytes(f);
            var pf = SerializedFileParser.Parse(b);
            if (pf.Error != null) continue;
            var ownerName = new Dictionary<long, string>();
            foreach (var o2 in pf.Objects)
            {
                if (o2.TypeId < 0 || o2.TypeId >= pf.Types.Count || pf.Types[o2.TypeId].ClassId != 1) continue;
                long gs = pf.H.DataOffset + o2.ByteOffset;
                var g = GameObjectParser.Parse(b, gs, gs + o2.ByteSize);
                if (g.Error != null) continue;
                foreach (var c in g.Components) if (c.FileId == 0) ownerName[c.PathId] = g.Name;
            }
            foreach (var o in pf.Objects)
            {
                if (o.TypeId < 0 || o.TypeId >= pf.Types.Count) continue;
                var te = pf.Types[o.TypeId];
                if (te.ClassId != 114 || te.ScriptId == null || !te.ScriptId.AsSpan().SequenceEqual(target)) continue;
                long objStart = pf.H.DataOffset + o.ByteOffset;
                long objEnd = objStart + o.ByteSize;
                var m = MonoBehaviourBaseParser.Parse(b, objStart, objEnd);
                if (m.Error != null) continue;
                string owner = ownerName.TryGetValue(o.PathId, out var n) ? n : $"pathId={o.PathId}";
                long customStart = m.ParseEnd;
                int customLen = (int)(objEnd - customStart);
                for (int off = 0; off + 4 <= customLen; off += 4)
                {
                    int abs = (int)customStart + off;
                    int len = BitConverter.ToInt32(b, abs);
                    if (len < minLen || len > maxLen) continue;
                    if (abs + 4 + len > (int)objEnd) continue;
                    bool printable = true;
                    for (int k = 0; k < len; k++)
                    {
                        byte c = b[abs + 4 + k];
                        if (c < 0x20 || c > 0x7E) { printable = false; break; }
                    }
                    if (!printable) continue;
                    string s = System.Text.Encoding.ASCII.GetString(b, abs + 4, len);
                    if (!byOffset.TryGetValue(off, out var list)) byOffset[off] = list = new();
                    list.Add((owner, s));
                }
            }
        }
        foreach (var kv in byOffset)
        {
            Console.WriteLine($"offset={kv.Key} hits={kv.Value.Count}");
            foreach (var (owner, val) in kv.Value.OrderBy(x => x.owner))
                Console.WriteLine($"    {owner,-14} = \"{val}\"");
        }
    }
}
