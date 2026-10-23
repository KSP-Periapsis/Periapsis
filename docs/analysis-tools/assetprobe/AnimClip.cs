// AnimationClip (classId 74) reader for doc 30. Instrument, not a loader.
//
// Starting hypothesis: the public Unity 2019.4 engine type tree for AnimationClip (same provenance category as
// GameObject.cs / Transform.cs / Mesh.cs -- Unity's own layout, not the game's code). Every field below is
// validated by exact byte consumption over every AnimationClip in the corpus (mode `animclip`), and the curve
// paths are validated independently by resolving them against the figure's own Transform hierarchy
// (mode `animbind`).
using System.Text;

class ClipCurve { public string Kind = ""; public string Path = ""; public string Attr = ""; public int Keys; public float T0, T1;
    public List<(float t, float[] v)> KeyVals = new(); }   // (time, value) per key; filled for the dense curve kinds (ambientcrew clipkeys)

class ClipInfo
{
    public string Name = "";
    public byte Legacy, Compressed, HQ;
    public List<ClipCurve> Curves = new();
    public float SampleRate; public int WrapMode;
    public float[] Bounds = new float[6];
    public uint MuscleClipSize;
    public float StartTime, StopTime;
    public byte LoopTime, LoopBlend;
    public int StreamedWords, DenseFrames, DenseCurves, ConstCount;
    public int Bindings, PPtrMap, Events;
    public List<(uint path, uint attr, int typeId, byte custom, byte isPPtr)> Binds = new();
    public List<string> EventNames = new();
    public byte HasGenericRoot, HasMotionFloat;
    // value blocks of a non-legacy clip, kept for the decode work (doc 30 open question 1)
    public uint[] Streamed = Array.Empty<uint>(); public uint StreamedCurves;
    public float[] DenseSamples = Array.Empty<float>(); public float DenseRate, DenseBegin;
    public float[] Const = Array.Empty<float>();
    public (float start, float stop)[] Delta = Array.Empty<(float, float)>();
    public long End = -1; public string? Error;
    public Dictionary<string, int> ArrayLens = new();   // every variable-length array's element count, for the exercised-field census
    public float Length => Curves.Count == 0 ? 0 : Curves.Max(c => c.T1);
}

static class ClipParser
{
    class R
    {
        public byte[] B; public int P; public long Start, End;
        public R(byte[] b, long s, long e) { B = b; P = (int)s; Start = s; End = e; }
        public void Need(long n) { if (P + n > End) throw new Exception($"overrun at +{P - Start} need {n}"); }
        public int I32() { Need(4); var v = BitConverter.ToInt32(B, P); P += 4; return v; }
        public uint U32() { Need(4); var v = BitConverter.ToUInt32(B, P); P += 4; return v; }
        public float F() { Need(4); var v = BitConverter.ToSingle(B, P); P += 4; return v; }
        public byte U8() { Need(1); return B[P++]; }
        public uint[] U32s(int n) { var a = new uint[n]; for (int i = 0; i < n; i++) a[i] = U32(); return a; }
        public float[] Fs(int n) { var a = new float[n]; for (int i = 0; i < n; i++) a[i] = F(); return a; }
        public void Align() { long rel = P - Start; if (rel % 4 != 0) P += (int)(4 - rel % 4); }
        public void Skip(long n) { Need(n); P += (int)n; }
        public int Count(int max = 10_000_000) { int n = I32(); if (n < 0 || n > max) throw new Exception($"bad count {n} at +{P - 4 - Start}"); return n; }
        public string Str() { int n = Count(4096); Need(n); var s = Encoding.ASCII.GetString(B, P, n); P += n; Align(); return s; }
    }

    // AnimationCurve<T>: vector<Keyframe<T>>, preInf, postInf, rotationOrder.
    // Keyframe<T>: time, value T, inSlope T, outSlope T, weightedMode int, inWeight T, outWeight T.
    [ThreadStatic] static List<(float t, float[] v)>? lastKeys;

    static (int keys, float t0, float t1) Curve(R r, int tFloats)
    {
        int n = r.Count();
        int stride = 4 + 3 * 4 * tFloats + 4 + 2 * 4 * tFloats;
        float t0 = 0, t1 = 0;
        lastKeys = new();
        for (int i = 0; i < n; i++)
        {
            float t = BitConverter.ToSingle(r.B, r.P);
            if (i == 0) t0 = t; t1 = t;
            var v = new float[tFloats];
            for (int j = 0; j < tFloats; j++) v[j] = BitConverter.ToSingle(r.B, r.P + 4 + 4 * j);
            lastKeys.Add((t, v));
            r.Skip(stride);
        }
        r.I32(); r.I32(); r.I32();
        return (n, t0, t1);
    }

    static void PackedBits(R r, bool withRange, bool withBitSize)
    {
        r.U32();                       // m_NumItems
        if (withRange) { r.F(); r.F(); } // m_Range, m_Start
        int n = r.Count(); r.Skip(n); r.Align();
        if (withBitSize) { r.U8(); r.Align(); }
    }

    static void Xform(R r) => r.Skip(12 + 16 + 12);   // float3 t, quaternion q, float3 s

    static int HandPose(R r) { Xform(r); int n = r.Count(); r.Skip(4L * n); r.Skip(16); return n; }

    public static ClipInfo Parse(byte[] b, long s, long e)
    {
        var c = new ClipInfo();
        var r = new R(b, s, e);
        try
        {
            c.Name = r.Str();
            c.Legacy = r.U8(); c.Compressed = r.U8(); c.HQ = r.U8(); r.Align();
            int n = r.Count();
            for (int i = 0; i < n; i++) { var (k, t0, t1) = Curve(r, 4); c.Curves.Add(new ClipCurve { Kind = "rot", Path = r.Str(), Keys = k, T0 = t0, T1 = t1, KeyVals = lastKeys! }); }
            n = r.Count();   // compressed rotation curves
            for (int i = 0; i < n; i++)
            {
                string p = r.Str();
                PackedBits(r, false, true);   // times (PackedIntVector)
                PackedBits(r, false, false);  // values (PackedQuatVector)
                PackedBits(r, true, true);    // slopes (PackedFloatVector)
                r.I32(); r.I32();
                c.Curves.Add(new ClipCurve { Kind = "crot", Path = p });
            }
            foreach (var kind in new[] { "euler", "pos", "scale" })
            {
                n = r.Count();
                for (int i = 0; i < n; i++) { var (k, t0, t1) = Curve(r, 3); c.Curves.Add(new ClipCurve { Kind = kind, Path = r.Str(), Keys = k, T0 = t0, T1 = t1, KeyVals = lastKeys! }); }
            }
            n = r.Count();   // float curves
            for (int i = 0; i < n; i++)
            {
                var (k, t0, t1) = Curve(r, 1);
                string attr = r.Str(), path = r.Str(); r.Skip(12); r.I32();
                c.Curves.Add(new ClipCurve { Kind = "float", Path = path, Attr = attr, Keys = k, T0 = t0, T1 = t1, KeyVals = lastKeys! });
            }
            n = r.Count();   // PPtr curves
            for (int i = 0; i < n; i++)
            {
                int k = r.Count(); float t0 = 0, t1 = 0;
                for (int j = 0; j < k; j++) { float t = r.F(); if (j == 0) t0 = t; t1 = t; r.Skip(12); }
                string attr = r.Str(), path = r.Str(); r.I32(); r.Skip(12);
                c.Curves.Add(new ClipCurve { Kind = "pptr", Path = path, Attr = attr, Keys = k, T0 = t0, T1 = t1 });
            }
            c.SampleRate = r.F(); c.WrapMode = r.I32();
            for (int i = 0; i < 6; i++) c.Bounds[i] = r.F();
            c.MuscleClipSize = r.U32();
            // ClipMuscleConstant
            Xform(r); r.Skip(12 + 16);                          // HumanPose: rootX, lookAtPosition, lookAtWeight
            n = r.Count(); c.ArrayLens["goals"] = n; r.Skip(64L * n);                      // goals
            c.ArrayLens["handDoF"] = HandPose(r) + HandPose(r);
            n = r.Count(); c.ArrayLens["dof"] = n; r.Skip(4L * n);                       // DoF array
            n = r.Count(); c.ArrayLens["tdof"] = n; r.Skip(12L * n);                      // TDoF array
            Xform(r); Xform(r); Xform(r); Xform(r);              // start, stop, left/right foot start
            r.Skip(12);                                         // average speed
            n = r.Count(); c.Streamed = r.U32s(n); c.StreamedWords = n; c.StreamedCurves = r.U32();  // streamed clip
            c.DenseFrames = r.I32(); c.DenseCurves = (int)r.U32(); c.DenseRate = r.F(); c.DenseBegin = r.F(); n = r.Count(); c.ArrayLens["denseSamples"] = n; c.DenseSamples = r.Fs(n); // dense
            n = r.Count(); c.Const = r.Fs(n); c.ConstCount = n;     // constant clip
            c.StartTime = r.F(); c.StopTime = r.F(); r.Skip(4 * 4); // orientOffsetY, level, cycleOffset, avgAngularSpeed
            n = r.Count(); c.ArrayLens["index"] = n; r.Skip(4L * n);                       // index array
            n = r.Count(); c.ArrayLens["valueDelta"] = n; c.Delta = new (float, float)[n]; for (int i = 0; i < n; i++) c.Delta[i] = (r.F(), r.F());                       // value-array delta
            n = r.Count(); c.ArrayLens["refPose"] = n; r.Skip(4L * n);                       // value-array reference pose
            r.U8(); c.LoopTime = r.U8(); c.LoopBlend = r.U8(); r.Skip(8); r.Align(); // mirror, loopTime, loopBlend, 8 more flags
            // AnimationClipBindingConstant
            n = r.Count(); c.Bindings = n;                       // GenericBinding: path, attribute, PPtr script, typeID, customType, isPPtr, align
            for (int i = 0; i < n; i++) { uint bp = r.U32(), ba = r.U32(); r.Skip(12); int bt = r.I32(); byte bc = r.U8(), bpp = r.U8(); r.Skip(2); c.Binds.Add((bp, ba, bt, bc, bpp)); }
            n = r.Count(); c.PPtrMap = n; c.ArrayLens["pptrMap"] = n; r.Skip(12L * n);
            c.HasGenericRoot = r.U8(); c.HasMotionFloat = r.U8(); r.Align();
            n = r.Count(); c.Events = n;
            for (int i = 0; i < n; i++) { r.F(); c.EventNames.Add(r.Str()); r.Str(); r.Skip(12); r.F(); r.I32(); r.I32(); }
            c.End = r.P;
            if (r.P != e) c.Error = $"slop {e - r.P}";
        }
        catch (Exception ex) { c.Error = ex.Message; c.End = r.P; }
        return c;
    }
}

static class AnimClipMode
{
    // Every AnimationClip in the corpus: exact-consumption tally, plus a per-clip listing for one file.
    public static void Run(string[] files, string? listFile)
    {
        int total = 0, exact = 0;
        var nonEmpty = new Dictionary<string, int>();
        var lenDist = new Dictionary<string, SortedDictionary<int, int>>();
        var errs = new Dictionary<string, int>();
        foreach (var f in files)
        {
            var b = File.ReadAllBytes(f);
            var pf = SerializedFileParser.Parse(b);
            if (pf.Error != null) continue;
            int ft = 0, fe = 0;
            bool list = listFile != null && Path.GetFileName(f).Equals(listFile, StringComparison.OrdinalIgnoreCase);
            foreach (var o in pf.Objects)
            {
                if (o.TypeId < 0 || pf.Types[o.TypeId].ClassId != 74) continue;
                long s = pf.H.DataOffset + o.ByteOffset;
                var c = ClipParser.Parse(b, s, s + o.ByteSize);
                ft++;
                if (c.Error == null) fe++;
                else { var k = c.Error.Split(' ')[0]; errs[k] = errs.TryGetValue(k, out var v) ? v + 1 : 1;
                       Console.WriteLine($"  {Path.GetFileName(f)} pathId={o.PathId} \"{c.Name}\" size={o.ByteSize} ERROR {c.Error}"); }
                foreach (var (k, v) in c.ArrayLens) { if (!lenDist.TryGetValue(k, out var dd)) lenDist[k] = dd = new(); dd[v] = dd.TryGetValue(v, out var dv) ? dv + 1 : 1; }
                foreach (var (k, v) in c.ArrayLens) if (v > 0) nonEmpty[k] = nonEmpty.TryGetValue(k, out var q) ? q + 1 : 1;
                foreach (var kind in c.Curves.Select(x => x.Kind).Distinct()) nonEmpty["curves:" + kind] = nonEmpty.TryGetValue("curves:" + kind, out var q2) ? q2 + 1 : 1;
                if (c.StreamedWords > 0) nonEmpty["streamed"] = nonEmpty.TryGetValue("streamed", out var q3) ? q3 + 1 : 1;
                if (c.ConstCount > 0) nonEmpty["constant"] = nonEmpty.TryGetValue("constant", out var q4) ? q4 + 1 : 1;
                if (c.Bindings > 0) nonEmpty["bindings"] = nonEmpty.TryGetValue("bindings", out var q5) ? q5 + 1 : 1;
                if (c.Events > 0) nonEmpty["events"] = nonEmpty.TryGetValue("events", out var q6) ? q6 + 1 : 1;
                if (c.Legacy != 0) nonEmpty["legacy=1"] = nonEmpty.TryGetValue("legacy=1", out var q7) ? q7 + 1 : 1;
                if (list)
                {
                    var kinds = c.Curves.GroupBy(x => x.Kind).Select(g => $"{g.Key}:{g.Count()}");
                    Console.WriteLine($"clip pathId={o.PathId} \"{c.Name}\" legacy={c.Legacy} compressed={c.Compressed} rate={c.SampleRate} wrap={c.WrapMode} " +
                        $"len={c.Length:0.####} curves=[{string.Join(" ", kinds)}] paths={c.Curves.Select(x => x.Path).Distinct().Count()} " +
                        $"muscle={c.MuscleClipSize} streamed={c.StreamedWords} dense={c.DenseFrames}x{c.DenseCurves} const={c.ConstCount} start={c.StartTime} stop={c.StopTime} loopTime={c.LoopTime} " +
                        $"bind={c.Bindings} events={c.Events}" + (c.Events > 0 ? "[" + string.Join(",", c.EventNames) + "]" : ""));
                }
            }
            total += ft; exact += fe;
            if (ft > 0) Console.WriteLine($"{Path.GetFileName(f),-26} AnimationClips: {ft}, consumed exactly: {fe}");
        }
        Console.WriteLine($"\nTOTAL AnimationClips: {total}, consumed exactly: {exact}");
        foreach (var (k, v) in errs) Console.WriteLine($"  error {k}: {v}");
        Console.WriteLine("clips in which each variable-length structure is non-empty (fields never non-empty are layout-[P]):");
        foreach (var k in new[] { "legacy=1", "curves:rot", "curves:crot", "curves:euler", "curves:pos", "curves:scale", "curves:float", "curves:pptr", "goals", "handDoF", "dof", "tdof", "streamed", "denseSamples", "constant", "index", "valueDelta", "refPose", "bindings", "pptrMap", "events" })
            Console.WriteLine($"  {k,-14} {(nonEmpty.TryGetValue(k, out var v) ? v : 0)} of {total}" +
                (lenDist.TryGetValue(k, out var dd) && dd.Count <= 6 ? "   element counts: " + string.Join(", ", dd.Select(x => $"{x.Key}x{x.Value}")) : ""));
    }
}
