// Instrument for doc 14 SS7.13: characterising a large game-authored MonoBehaviour payload whose structure is
// unknown. Uses the same oracle discipline 05 prescribes -- rather than guessing at a field layout, look for
// an interpretation that consumes the object's bytes EXACTLY (an int32 length prefix L at offset K such that
// K + 4 + L*elementSize lands precisely on the object's end). An exact fit that random bytes cannot satisfy
// is evidence; a plausible-looking hex dump is not.
//
// Also prints a byte-value histogram, because a per-texel class/index map and a compressed image have
// completely different value distributions and only one of them is consistent with a small closed set of
// land classes.
using System.Text;

static class BlobProbe
{
    public static void Run(string[] files, string fileFilter, long pathId, int hexBytes)
    {
        foreach (var f in files)
        {
            if (!Path.GetFileName(f).Equals(fileFilter, StringComparison.OrdinalIgnoreCase)) continue;
            var b = File.ReadAllBytes(f);
            var pf = SerializedFileParser.Parse(b);
            if (pf.Error != null) { Console.WriteLine($"parse error: {pf.Error}"); return; }
            var obj = pf.Objects.FirstOrDefault(o => o.PathId == pathId);
            if (obj == null) { Console.WriteLine("pathId not found"); return; }
            long objStart = pf.H.DataOffset + obj.ByteOffset;
            long objEnd = objStart + obj.ByteSize;
            var te = pf.Types[obj.TypeId];
            Console.WriteLine($"file={Path.GetFileName(f)} pathId={pathId} classId={te.ClassId} byteSize={obj.ByteSize}");
            long customStart = objStart;
            int customLen = (int)obj.ByteSize;
            if (te.ClassId == 114)
            {
                var mb = MonoBehaviourBaseParser.Parse(b, objStart, objEnd);
                if (mb.Error != null) { Console.WriteLine($"base parse error: {mb.Error}"); return; }
                customStart = mb.ParseEnd;
                customLen = (int)(objEnd - customStart);
                Console.WriteLine($"  base: enabled={mb.Enabled} m_Name=\"{mb.Name}\" scriptId={(te.ScriptId != null ? BitConverter.ToString(te.ScriptId).Replace("-", "") : "?")}");
                Console.WriteLine($"  customDataStart=+{customStart - objStart}  customLen={customLen}");
            }

            // Exact-fit oracle: for every small offset K, treat int32 at K as an array length L and test
            // whether K + 4 + L*elemSize consumes the object exactly (or exactly up to 3 bytes of alignment).
            Console.WriteLine("\n  exact array-fit candidates (offset K, int32 length L, element size E; K+4+L*E == customLen +/- 0..3 pad):");
            int[] elemSizes = { 1, 2, 3, 4, 6, 8, 12, 16, 20, 24, 32, 36, 48, 64 };
            int found = 0;
            for (int k = 0; k + 4 <= Math.Min(customLen, 256); k += 4)
            {
                long L = BitConverter.ToInt32(b, (int)customStart + k);
                if (L <= 0) continue;
                foreach (int e in elemSizes)
                {
                    long consumed = (long)k + 4 + L * e;
                    long slack = customLen - consumed;
                    if (slack >= 0 && slack <= 3)
                    {
                        Console.WriteLine($"    K=+{k,-5} L={L,-12} E={e,-4} consumes {consumed} of {customLen} (slack {slack})");
                        found++;
                    }
                }
            }
            if (found == 0) Console.WriteLine("    (none -- the payload is not a single length-prefixed array ending at the object end)");

            int n = Math.Min(hexBytes, customLen);
            Console.WriteLine($"\n  first {n} bytes of custom data (hex):");
            DumpHex(b, (int)customStart, n, 0);
            Console.WriteLine($"\n  last {n} bytes of custom data (hex), offsets relative to customDataStart:");
            DumpHex(b, (int)customStart + customLen - n, n, customLen - n);

            Console.WriteLine("\n  leading int32s / float32s:");
            for (int k = 0; k + 4 <= Math.Min(customLen, 64); k += 4)
            {
                int iv = BitConverter.ToInt32(b, (int)customStart + k);
                float fv = BitConverter.ToSingle(b, (int)customStart + k);
                Console.WriteLine($"    +{k,-5} i32={iv,-14} f32={(double.IsFinite(fv) ? fv.ToString("G7") : "nonfinite")}");
            }

            // Byte-value histogram over the bulk of the payload.
            if (customLen > 4096)
            {
                var hist = new long[256];
                int from = (int)customStart, to = (int)customStart + customLen;
                for (int i = from; i < to; i++) hist[b[i]]++;
                int distinct = hist.Count(x => x > 0);
                Console.WriteLine($"\n  byte-value histogram over all {customLen} bytes: {distinct} distinct byte values present");
                foreach (var (v, c) in hist.Select((c, v) => (v, c)).Where(x => x.c > 0).OrderByDescending(x => x.c).Take(24))
                    Console.WriteLine($"    0x{v:X2} ({v,3}) x{c,-12} {100.0 * c / customLen:F3}%");
                if (distinct > 24) Console.WriteLine($"    ... {distinct - 24} more distinct values");
                Console.WriteLine($"    max byte value present: {Array.FindLastIndex(hist, x => x > 0)}");
            }
        }
    }

    static void DumpHex(byte[] b, int start, int n, int labelBase)
    {
        var sb = new StringBuilder();
        for (int i = 0; i < n; i++)
        {
            if (i % 16 == 0) { if (i != 0) sb.Append('\n'); sb.Append($"    +{labelBase + i,-7}: "); }
            sb.Append(b[start + i].ToString("X2")).Append(' ');
        }
        Console.WriteLine(sb.ToString());
    }
}
