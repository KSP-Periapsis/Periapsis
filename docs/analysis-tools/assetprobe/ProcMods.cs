// procmods census | dump <scriptIdHex> [body] -- plan 347: the procedural terrain modifiers under each body's
// PQS GameObject (doc 14 SS7.14 header + body). census: per scriptId, instance count, own-data sizes, node
// names, bodies, +20 order values. dump: every instance of one scriptId, one row per instance: body, node,
// order, then the custom data after the 24-byte header as aligned words (int32 / float32) and, where an
// 8-byte window at a 4-aligned offset reads as a plausible double, that too.
using System.Text;

static class ProcMods
{
    sealed class Inst
    {
        public string Body = "", Node = "", Script = "";
        public byte[] B = Array.Empty<byte>();
        public int Cs, Len;
        public long PathId;
        public int Depth;
    }

    static List<Inst> Collect(string[] files)
    {
        var res = new List<Inst>();
        var pqs = Convert.FromHexString("27D4F45C3AD0190BC3F3190912BC1215");
        foreach (var file in files)
        {
            var b = File.ReadAllBytes(file);
            var pf = SerializedFileParser.Parse(b);
            if (pf.Error != null) continue;
            var byPathId = pf.Objects.ToDictionary(o => o.PathId);
            var go = new Dictionary<long, GameObjectInfo>();
            var tr = new Dictionary<long, TransformInfo>();
            foreach (var o in pf.Objects)
            {
                if (o.TypeId < 0 || o.TypeId >= pf.Types.Count) continue;
                int cid = pf.Types[o.TypeId].ClassId;
                long s = pf.H.DataOffset + o.ByteOffset;
                if (cid == 1) { var g = GameObjectParser.Parse(b, s, s + o.ByteSize); if (g.Error == null) go[o.PathId] = g; }
                else if (cid == 4) { var t = TransformParser.Parse(b, s, s + o.ByteSize); if (t.Error == null) tr[o.PathId] = t; }
            }
            var transformOfGo = new Dictionary<long, long>();
            foreach (var (tp, t) in tr) if (t.GameObject.FileId == 0) transformOfGo[t.GameObject.PathId] = tp;
            foreach (var (goPathId, g) in go)
            {
                bool isPqs = false;
                foreach (var c in g.Components)
                {
                    if (c.FileId != 0 || !byPathId.TryGetValue(c.PathId, out var co) || co.TypeId < 0 || co.TypeId >= pf.Types.Count) continue;
                    var cte = pf.Types[co.TypeId];
                    if (cte.ClassId == 114 && cte.ScriptId != null && cte.ScriptId.AsSpan().SequenceEqual(pqs)) isPqs = true;
                }
                if (!isPqs) continue;
                var stack = new Stack<(long tp, int d)>();
                if (transformOfGo.TryGetValue(goPathId, out var rt)) stack.Push((rt, 0));
                var seen = new HashSet<long>();
                while (stack.Count > 0)
                {
                    var (tp, d) = stack.Pop();
                    if (!seen.Add(tp) || !tr.TryGetValue(tp, out var t)) continue;
                    foreach (var ch in t.Children) if (ch.FileId == 0) stack.Push((ch.PathId, d + 1));
                    if (t.GameObject.FileId != 0 || !go.TryGetValue(t.GameObject.PathId, out var dg)) continue;
                    foreach (var c in dg.Components)
                    {
                        if (c.FileId != 0 || !byPathId.TryGetValue(c.PathId, out var co) || co.TypeId < 0 || co.TypeId >= pf.Types.Count) continue;
                        var cte = pf.Types[co.TypeId];
                        if (cte.ClassId != 114 || cte.ScriptId == null) continue;
                        long os = pf.H.DataOffset + co.ByteOffset, oe = os + co.ByteSize;
                        var mb = MonoBehaviourBaseParser.Parse(b, os, oe);
                        if (mb.Error != null) continue;
                        res.Add(new Inst
                        {
                            Body = g.Name, Node = dg.Name, Script = Convert.ToHexString(cte.ScriptId), B = b,
                            Cs = (int)mb.ParseEnd, Len = (int)(oe - mb.ParseEnd), PathId = c.PathId, Depth = d,
                        });
                    }
                }
            }
        }
        return res;
    }

    public static void Census(string[] files)
    {
        var all = Collect(files);
        Console.WriteLine($"components under PQS roots: {all.Count}");
        foreach (var grp in all.GroupBy(i => i.Script).OrderByDescending(g => g.Count()))
        {
            var sizes = string.Join(",", grp.Select(i => i.Len).Distinct().OrderBy(x => x));
            var nodes = string.Join(",", grp.Select(i => i.Node).Distinct().Take(6));
            var bodies = string.Join(",", grp.Select(i => i.Body).Distinct().Take(20));
            var ord = string.Join(",", grp.Select(i => i.Len >= 24 ? BitConverter.ToInt32(i.B, i.Cs + 20) : -1).Distinct().OrderBy(x => x).Take(8));
            Console.WriteLine($"{grp.Key} x{grp.Count(),-3} len={sizes,-24} order={ord,-22} nodes={nodes} bodies={bodies}");
        }
    }

    static string Words(Inst i, int from, int to)
    {
        var sb = new StringBuilder();
        for (int o = from; o + 4 <= to && o + 4 <= i.Len; o += 4)
        {
            int iv = BitConverter.ToInt32(i.B, i.Cs + o);
            float fv = BitConverter.ToSingle(i.B, i.Cs + o);
            string fs = (Math.Abs(fv) > 1e-6 && Math.Abs(fv) < 1e7 && !float.IsNaN(fv)) ? fv.ToString("G6") : "";
            string ds = "";
            if (o + 8 <= i.Len)
            {
                double dv = BitConverter.ToDouble(i.B, i.Cs + o);
                if (!double.IsNaN(dv) && Math.Abs(dv) > 1e-9 && Math.Abs(dv) < 1e13 && Math.Abs(double.Parse(dv.ToString("G6")) - dv) <= Math.Abs(dv) * 1e-12)
                    ds = "d=" + dv.ToString("G6");
            }
            sb.Append($"  +{o,-4} {iv,12} 0x{iv:X8}  {fs,-10} {ds}\n");
        }
        return sb.ToString();
    }

    public static void Dump(string[] files, string scriptHex, string? body, string mode)
    {
        var all = Collect(files).Where(i => i.Script.Equals(scriptHex, StringComparison.OrdinalIgnoreCase) && (body == null || i.Body == body));
        foreach (var i in all)
        {
            Console.WriteLine($"--- {i.Body}/{i.Node} pathId={i.PathId} len={i.Len} depth={i.Depth}");
            if (mode == "rows")
            {
                var sb = new StringBuilder();
                for (int o = 0; o + 4 <= i.Len; o += 4)
                {
                    int iv = BitConverter.ToInt32(i.B, i.Cs + o);
                    float fv = BitConverter.ToSingle(i.B, i.Cs + o);
                    sb.Append(Math.Abs(fv) > 1e-6 && Math.Abs(fv) < 1e7 && !float.IsNaN(fv) && (iv > 1<<24 || iv < -(1<<24) || (iv & 0x7f800000) != 0) ? fv.ToString("G6") : iv.ToString());
                    sb.Append(' ');
                }
                Console.WriteLine(sb);
            }
            else Console.Write(Words(i, 0, i.Len));
        }
    }

    // table <scriptId> <layout> : one row per instance, fields read from +24 by a layout string of
    // i (int32), f (float32), d (double), p (PPtr, 12 bytes -> pathId), . (skip 4 bytes)
    public static void Table(string[] files, string scriptHex, string layout)
    {
        var all = Collect(files).Where(i => i.Script.Equals(scriptHex, StringComparison.OrdinalIgnoreCase));
        foreach (var i in all)
        {
            var sb = new StringBuilder($"{i.Body,-10} {i.Node,-14} ord={BitConverter.ToInt32(i.B, i.Cs + 20),-4} fl={BitConverter.ToInt32(i.B, i.Cs + 12),-3} |");
            int o = 24;
            foreach (char c in layout)
            {
                if (o + (c == 'd' ? 8 : c == 'p' ? 12 : 4) > i.Len) { sb.Append(" <end>"); break; }
                switch (c)
                {
                    case 'i': sb.Append(' ').Append(BitConverter.ToInt32(i.B, i.Cs + o)); o += 4; break;
                    case 'f': sb.Append(' ').Append(BitConverter.ToSingle(i.B, i.Cs + o).ToString("G7")); o += 4; break;
                    case 'd': sb.Append(' ').Append(BitConverter.ToDouble(i.B, i.Cs + o).ToString("G9")); o += 8; break;
                    case 'p': sb.Append(" ->").Append(BitConverter.ToInt64(i.B, i.Cs + o + 4)); o += 12; break;
                    default: o += 4; break;
                }
            }
            if (o < i.Len) sb.Append($" +rest{i.Len - o}");
            Console.WriteLine(sb);
        }
    }

    // bodylist <body>: every component under that body's PQS root, in hierarchy order, with header fields.
    public static void BodyList(string[] files, string body)
    {
        foreach (var i in Collect(files).Where(x => x.Body == body && x.Len >= 24).OrderBy(x => x.Depth).ThenBy(x => BitConverter.ToInt32(x.B, x.Cs + 20)))
            Console.WriteLine($"{i.Body,-8} d{i.Depth} {i.Node,-26} {i.Script} len={i.Len,-5} flags={BitConverter.ToInt32(i.B, i.Cs + 12),-4} en={BitConverter.ToInt32(i.B, i.Cs + 16)} order={BitConverter.ToInt32(i.B, i.Cs + 20)}");
    }

    // goscripts <file> <goName> <scriptIdHex|*> : dump the custom data of every MonoBehaviour (optionally one scriptId)
    // on every GameObject with exactly that name, one line per aligned word with int / float / nice-double reads.
    public static void GoScripts(string[] files, string goName, string scriptHex)
    {
        foreach (var file in files)
        {
            var b = File.ReadAllBytes(file);
            var pf = SerializedFileParser.Parse(b);
            if (pf.Error != null) continue;
            var byPathId = pf.Objects.ToDictionary(o => o.PathId);
            foreach (var o in pf.Objects)
            {
                if (o.TypeId < 0 || o.TypeId >= pf.Types.Count || pf.Types[o.TypeId].ClassId != 1) continue;
                long s0 = pf.H.DataOffset + o.ByteOffset;
                var g = GameObjectParser.Parse(b, s0, s0 + o.ByteSize);
                if (g.Error != null || g.Name != goName) continue;
                foreach (var c in g.Components)
                {
                    if (c.FileId != 0 || !byPathId.TryGetValue(c.PathId, out var co) || co.TypeId < 0 || co.TypeId >= pf.Types.Count) continue;
                    var te = pf.Types[co.TypeId];
                    if (te.ClassId != 114 || te.ScriptId == null) continue;
                    var sid = Convert.ToHexString(te.ScriptId);
                    if (scriptHex != "*" && !sid.Equals(scriptHex, StringComparison.OrdinalIgnoreCase)) continue;
                    long os = pf.H.DataOffset + co.ByteOffset, oe = os + co.ByteSize;
                    var mb = MonoBehaviourBaseParser.Parse(b, os, oe);
                    if (mb.Error != null) continue;
                    var inst = new Inst { Body = g.Name, Node = g.Name, Script = sid, B = b, Cs = (int)mb.ParseEnd, Len = (int)(oe - mb.ParseEnd), PathId = c.PathId };
                    Console.WriteLine($"--- go={goName} script={sid} pathId={c.PathId} len={inst.Len}");
                    Console.Write(Words(inst, 0, inst.Len));
                }
            }
        }
    }

    // cbspin <file> : for every CelestialBody object, locate the stored rotation period (docs/15 §11.1 rule) and print
    // the int32 words from rot-96 to rot+64 (offsets relative to the rotation double), plus the name. Used to look for
    // a flag beside the period (plan 666).
    public static void CbSpin(string[] files, bool full = false)
    {
        var cb = Convert.FromHexString("336B6C216939DF4710FA42DF36EECF85");
        foreach (var file in files)
        {
            var b = File.ReadAllBytes(file);
            var pf = SerializedFileParser.Parse(b);
            if (pf.Error != null) continue;
            var byPathId = pf.Objects.ToDictionary(o => o.PathId);
            foreach (var o in pf.Objects)
            {
                if (o.TypeId < 0 || o.TypeId >= pf.Types.Count || pf.Types[o.TypeId].ClassId != 1) continue;
                long s0 = pf.H.DataOffset + o.ByteOffset;
                var g = GameObjectParser.Parse(b, s0, s0 + o.ByteSize);
                if (g.Error != null) continue;
                foreach (var c in g.Components)
                {
                    if (c.FileId != 0 || !byPathId.TryGetValue(c.PathId, out var co) || co.TypeId < 0 || co.TypeId >= pf.Types.Count) continue;
                    var te = pf.Types[co.TypeId];
                    if (te.ClassId != 114 || te.ScriptId == null || !te.ScriptId.AsSpan().SequenceEqual(cb)) continue;
                    long os = pf.H.DataOffset + co.ByteOffset, oe = os + co.ByteSize;
                    var mb = MonoBehaviourBaseParser.Parse(b, os, oe);
                    if (mb.Error != null) continue;
                    int cs = (int)mb.ParseEnd, len = (int)(oe - mb.ParseEnd);
                    int anchor = -1, rot = -1;
                    for (int off = 300; off + 8 <= len && off <= 420; off += 4)
                        if (Math.Abs(BitConverter.ToDouble(b, cs + off) - 100000.0) < 1e-9) { anchor = off; break; }
                    if (anchor < 0) { Console.WriteLine($"{g.Name} no anchor"); continue; }
                    for (int off = anchor + 300; off + 8 <= len; off += 4)
                    {
                        double dv = BitConverter.ToDouble(b, cs + off);
                        if (BitConverter.ToInt32(b, cs + off - 4) == 1 && dv >= 50 && dv <= 1e8) { rot = off; break; }
                    }
                    if (rot < 0) { Console.WriteLine($"{g.Name} no rot"); continue; }
                    var sb = new StringBuilder($"{g.Name,-8} len={len,-5} rot=+{rot,-5} P={BitConverter.ToDouble(b, cs + rot),-14:G9}");
                    if (full)
                    {
                        // every word of the object: "W <name> <offset from start> <offset from rot> <hex>"
                        Console.WriteLine(sb);
                        for (int off = 0; off + 4 <= len; off += 4)
                            Console.WriteLine($"W {g.Name} {off} {off - rot} {BitConverter.ToUInt32(b, cs + off):X8}");
                        continue;
                    }
                    for (int d = -96; d <= 64; d += 4)
                        sb.Append(cs + rot + d >= cs && rot + d + 4 <= len ? $" {d}:{BitConverter.ToUInt32(b, cs + rot + d):X8}" : $" {d}:--------");
                    Console.WriteLine(sb);
                }
            }
        }
    }

    // cbdoubles <file> : for every GameObject with a CelestialBody component (336B...), list the 4-aligned doubles in
    // [lo, hi] with their offset from the start and from the END of the custom data. Used to find the rotation period.
    public static void CbDoubles(string[] files, double lo, double hi, bool nice = true)
    {
        var cb = Convert.FromHexString("336B6C216939DF4710FA42DF36EECF85");
        foreach (var file in files)
        {
            var b = File.ReadAllBytes(file);
            var pf = SerializedFileParser.Parse(b);
            if (pf.Error != null) continue;
            var byPathId = pf.Objects.ToDictionary(o => o.PathId);
            foreach (var o in pf.Objects)
            {
                if (o.TypeId < 0 || o.TypeId >= pf.Types.Count || pf.Types[o.TypeId].ClassId != 1) continue;
                long s0 = pf.H.DataOffset + o.ByteOffset;
                var g = GameObjectParser.Parse(b, s0, s0 + o.ByteSize);
                if (g.Error != null) continue;
                foreach (var c in g.Components)
                {
                    if (c.FileId != 0 || !byPathId.TryGetValue(c.PathId, out var co) || co.TypeId < 0 || co.TypeId >= pf.Types.Count) continue;
                    var te = pf.Types[co.TypeId];
                    if (te.ClassId != 114 || te.ScriptId == null || !te.ScriptId.AsSpan().SequenceEqual(cb)) continue;
                    long os = pf.H.DataOffset + co.ByteOffset, oe = os + co.ByteSize;
                    var mb = MonoBehaviourBaseParser.Parse(b, os, oe);
                    if (mb.Error != null) continue;
                    int cs = (int)mb.ParseEnd, len = (int)(oe - mb.ParseEnd);
                    var sb = new StringBuilder($"{g.Name,-8} len={len,-6}");
                    for (int off = 0; off + 8 <= len; off += 4)
                    {
                        double dv = BitConverter.ToDouble(b, cs + off);
                        if (double.IsNaN(dv) || dv < lo || dv > hi) continue;
                        if (nice && Math.Abs(double.Parse(dv.ToString("G9")) - dv) > Math.Abs(dv) * 1e-12) continue;
                        sb.Append($" [+{off}/-{len - off}]={dv:G9}");
                    }
                    Console.WriteLine(sb);
                }
            }
        }
    }
}
