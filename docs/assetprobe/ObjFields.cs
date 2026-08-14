// Instruments for doc 14 SS7.15. A single game-authored MonoBehaviour of a few thousand bytes holding an
// array of variable-length records cannot be read with a fixed-offset table (customtable) -- the records
// shift. The two properties that DO survive variable-length records are:
//   objstrings -- every aligned string in the object, in offset order. Consecutive string offsets give the
//                 record stride directly, without assuming anything about the fields between them.
//   objrgb     -- every run of 3 or 4 consecutive float32 all inside [0,1]. A colour is the one field type
//                 whose value range is externally constrained, so it can be found without knowing the layout.
// Both report offsets relative to customDataStart so they line up with customtable output.
using System.Text;

static class ObjFields
{
    static (byte[] b, int cs, int len, string name)? Locate(string[] files, string fileFilter, long pathId)
    {
        foreach (var f in files)
        {
            if (!Path.GetFileName(f).Equals(fileFilter, StringComparison.OrdinalIgnoreCase)) continue;
            var b = File.ReadAllBytes(f);
            var pf = SerializedFileParser.Parse(b);
            if (pf.Error != null) return null;
            var o = pf.Objects.FirstOrDefault(x => x.PathId == pathId);
            if (o == null) return null;
            long objStart = pf.H.DataOffset + o.ByteOffset;
            long objEnd = objStart + o.ByteSize;
            var mb = MonoBehaviourBaseParser.Parse(b, objStart, objEnd);
            if (mb.Error != null) return null;
            return (b, (int)mb.ParseEnd, (int)(objEnd - mb.ParseEnd), mb.Name);
        }
        return null;
    }

    public static void Strings(string[] files, string fileFilter, long pathId, int minLen)
    {
        var loc = Locate(files, fileFilter, pathId);
        if (loc == null) { Console.WriteLine("not found"); return; }
        var (b, cs, len, name) = loc.Value;
        Console.WriteLine($"pathId={pathId} m_Name=\"{name}\" customLen={len}");
        int prev = -1;
        for (int off = 0; off + 4 <= len; off += 4)
        {
            int sl = BitConverter.ToInt32(b, cs + off);
            if (sl < minLen || sl > 64 || off + 4 + sl > len) continue;
            bool printable = true;
            for (int i = 0; i < sl; i++)
            {
                byte c = b[cs + off + 4 + i];
                if (c < 0x20 || c > 0x7E) { printable = false; break; }
            }
            if (!printable) continue;
            string s = Encoding.ASCII.GetString(b, cs + off + 4, sl);
            int end = off + 4 + sl;
            if (end % 4 != 0) end += 4 - end % 4;
            Console.WriteLine($"  +{off,-6} len={sl,-3} \"{s}\"   (ends +{end}{(prev >= 0 ? $", delta from previous string start = {off - prev}" : "")})");
            prev = off;
        }
    }

    // Sequential field dump over an offset range of ONE instance -- used to walk forward field by field from
    // a known anchor (doc 15 SS4/SS5's located radius/gravity offsets) instead of running another broad
    // all-distinct scan, which doc 15 SS8 item 6 records as the approach that produced more candidates than
    // there can be real fields. Prints i32/f32/f64 side by side so a float32 read that is actually the low
    // half of a double is visible as such rather than being mistaken for a field.
    public static void Floats(string[] files, string fileFilter, long pathId, int lo, int hi)
    {
        var loc = Locate(files, fileFilter, pathId);
        if (loc == null) { Console.WriteLine("not found"); return; }
        var (b, cs, len, name) = loc.Value;
        Console.WriteLine($"pathId={pathId} m_Name=\"{name}\" customLen={len}  range +{lo}..+{hi}");
        Console.WriteLine($"{"off",-8}{"hex",-10}{"i32",-14}{"f32",-16}{"f64 (at off)",-16}");
        for (int off = lo; off + 4 <= Math.Min(hi, len); off += 4)
        {
            string hex = BitConverter.ToString(b, cs + off, 4).Replace("-", "");
            int iv = BitConverter.ToInt32(b, cs + off);
            float fv = BitConverter.ToSingle(b, cs + off);
            string f64 = off + 8 <= len ? Fmt(BitConverter.ToDouble(b, cs + off)) : "";
            Console.WriteLine($"+{off,-7}{hex,-10}{iv,-14}{Fmt(fv),-16}{f64,-16}");
        }
    }

    static string Fmt(double v)
    {
        if (double.IsNaN(v)) return "NaN";
        if (double.IsInfinity(v)) return "Inf";
        if (v == 0) return "0";
        double a = Math.Abs(v);
        if (a < 1e-7 || a > 1e15) return v.ToString("G3");
        return v.ToString("G9");
    }

    public static void Rgb(string[] files, string fileFilter, long pathId, int comps)
    {
        var loc = Locate(files, fileFilter, pathId);
        if (loc == null) { Console.WriteLine("not found"); return; }
        var (b, cs, len, name) = loc.Value;
        Console.WriteLine($"pathId={pathId} m_Name=\"{name}\" customLen={len}  scanning for runs of {comps} float32 in [0,1]");
        int prev = -1, count = 0;
        for (int off = 0; off + 4 * comps <= len; off += 4)
        {
            bool ok = true; bool anyNonZero = false;
            var vals = new float[comps];
            for (int c = 0; c < comps; c++)
            {
                float v = BitConverter.ToSingle(b, cs + off + 4 * c);
                vals[c] = v;
                if (!float.IsFinite(v) || v < 0f || v > 1f) { ok = false; break; }
                if (v != 0f) anyNonZero = true;
            }
            if (!ok || !anyNonZero) continue;
            count++;
            Console.WriteLine($"  +{off,-6} [{string.Join(", ", vals.Select(v => v.ToString("F5")))}]" +
                              (prev >= 0 ? $"   delta={off - prev}" : ""));
            prev = off;
        }
        Console.WriteLine($"  {count} candidate run(s)");
    }
}
