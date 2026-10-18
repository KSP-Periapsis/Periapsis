// Non-legacy AnimationClip value blocks (docs/30 open question 1). Tests, with corpus denominators:
//   H1 curve count:   streamed.curveCount + dense.curveCount + constant.Length == valueDelta.Length == sum of binding widths
//   H2 streamed form: words = frames { float time; uint32 n; n x { uint32 curve; float k[4] } }, consumed exactly,
//                     curve < streamed.curveCount, times non-decreasing
//   H3 value oracle:  the curve's value at the clip start / stop equals m_ValueArrayDelta[curve].start / .stop, with
//                     streamed curves first, then dense, then constant in the global curve index.
// Usage: assetprobe <KSP_x64_Data> mecvalues [v]
using System.Text;

static class MecValuesMode
{
    static int Width(uint attr, int typeId) => typeId == 4 ? (attr == 2 ? 4 : 3) : 1;

    class Key { public float T; public float[] K = new float[4]; }

    // returns per-curve key lists, or an error string
    static (List<Key>[]? keys, string? err) Streamed(uint[] w, uint curves)
    {
        var keys = new List<Key>[curves];
        for (int i = 0; i < curves; i++) keys[i] = new();
        int p = 0; float last = float.NegativeInfinity;
        while (p < w.Length)
        {
            if (p + 2 > w.Length) return (null, $"frame header overrun at word {p}");
            float t = BitConverter.Int32BitsToSingle((int)w[p]); uint n = w[p + 1]; p += 2;
            if (t < last) return (null, $"time decreases at word {p - 2}: {t} < {last}");
            last = t;
            if (n > curves || p + 5L * n > w.Length) return (null, $"bad key count {n} at word {p - 1}");
            for (int i = 0; i < n; i++)
            {
                uint ci = w[p];
                if (ci >= curves) return (null, $"curve index {ci} >= {curves} at word {p}");
                var k = new Key { T = t };
                for (int j = 0; j < 4; j++) k.K[j] = BitConverter.Int32BitsToSingle((int)w[p + 1 + j]);
                keys[ci].Add(k); p += 5;
            }
        }
        return (keys, null);
    }

    public static void Run(string[] files, bool verbose)
    {
        int clips = 0, h1 = 0, h1w = 0, h2 = 0, streamedClips = 0;
        long curvesTested = 0; var match = new long[2, 4]; long denseOk = 0, denseN = 0, constOk = 0, constN = 0;
        long firstKeyAtStart = 0, curvesWithKeys = 0;
        var errs = new Dictionary<string, int>();
        var rotN = new long[2]; var rotUnit = new long[2];
        long segN = 0, segOk = 0, segRev = 0, segLin = 0, segInf = 0;
        var firstT = new Dictionary<string, int>(); var lastT = new Dictionary<string, int>();
        static bool Close(float a, float b) => Math.Abs(a - b) <= 1e-3f * Math.Max(1f, Math.Abs(b));
        static bool Eq(float a, float b) => a == b || Math.Abs(a - b) <= 1e-5f * Math.Max(1f, Math.Abs(a));
        foreach (var f in files)
        {
            var b = File.ReadAllBytes(f);
            var pf = SerializedFileParser.Parse(b);
            if (pf.Error != null) continue;
            foreach (var o in pf.Objects)
            {
                if (o.TypeId < 0 || pf.Types[o.TypeId].ClassId != 74) continue;
                long s = pf.H.DataOffset + o.ByteOffset;
                var c = ClipParser.Parse(b, s, s + o.ByteSize);
                if (c.Error != null || c.Legacy != 0) continue;
                clips++;
                int S = (int)c.StreamedCurves, D = c.DenseCurves, K = c.Const.Length, N = S + D + K;
                int bw = c.Binds.Sum(x => Width(x.attr, x.typeId));
                bool ok1 = N == c.Delta.Length; if (ok1) h1++;
                if (ok1 && bw == N) h1w++;
                if (verbose || !ok1 || bw != N) Console.WriteLine($"  {Path.GetFileName(f)}:{o.PathId} \"{c.Name}\" S={S} D={D}x{c.DenseFrames} K={K} N={N} delta={c.Delta.Length} bindWidth={bw} binds={c.Binds.Count} start={c.StartTime} stop={c.StopTime}");
                if (!ok1) continue;
                if (c.Streamed.Length > 0) streamedClips++;
                // H5: bindings take curve indices in order, by width; a rotation binding's 4 start values are a unit quaternion
                for (int shift = 0; shift < 2; shift++)
                {
                    int at = shift;
                    foreach (var bd in c.Binds)
                    {
                        int wdt = Width(bd.attr, bd.typeId);
                        if (bd.typeId == 4 && bd.attr == 2 && at + 4 <= N)
                        {
                            double q = 0; for (int j = 0; j < 4; j++) q += (double)c.Delta[at + j].start * c.Delta[at + j].start;
                            rotN[shift]++; if (Math.Abs(Math.Sqrt(q) - 1) < 1e-3) rotUnit[shift]++;
                        }
                        at += wdt;
                    }
                }
                var (keys, err) = Streamed(c.Streamed, c.StreamedCurves);
                if (err != null) { var k = err.Split(' ')[0]; errs[k] = errs.TryGetValue(k, out var v) ? v + 1 : 1; Console.WriteLine($"  {c.Name}: {err}"); continue; }
                h2++;
                // H3, streamed: which coefficient equals the value at start (first key) and stop (last key at/before stop)
                for (int ci = 0; ci < S; ci++)
                {
                    var ks = keys![ci]; if (ks.Count == 0) continue;
                    curvesWithKeys++; if (ks[0].T <= c.StartTime) firstKeyAtStart++;
                    curvesTested++;
                    var first = ks[0]; var lastK = ks.LastOrDefault(k => k.T <= c.StopTime) ?? ks[^1];
                    for (int j = 0; j < 4; j++)
                    {
                        if (Eq(first.K[j], c.Delta[ci].start)) match[0, j]++;
                        if (Eq(lastK.K[j], c.Delta[ci].stop)) match[1, j]++;
                    }
                }
                // H4: segment polynomial. v(t) = ((k0*dt + k1)*dt + k2)*dt + k3, dt = t - key.T; continuity at the next key.
                // Controls: the reversed order (k3 cubic ... k0 constant) and a linear-only reading.
                for (int ci = 0; ci < S; ci++)
                {
                    var ks = keys![ci];
                    for (int i = 0; i + 1 < ks.Count; i++)
                    {
                        float dt = ks[i + 1].T - ks[i].T; var k = ks[i].K; float nxt = ks[i + 1].K[3];
                        if (float.IsInfinity(dt) || float.IsNaN(dt)) { segInf++; continue; }
                        segN++;
                        { float ev = ((k[0] * dt + k[1]) * dt + k[2]) * dt + k[3]; if (Close(ev, nxt)) segOk++; else if (verbose) Console.WriteLine($"   miss {c.Name} curve {ci} t {ks[i].T:R}->{ks[i + 1].T:R} dt {dt:R} eval {ev:R} next {nxt:R} k [{string.Join(", ", k.Select(x => x.ToString("R")))}]"); }
                        if (Close(((k[3] * dt + k[2]) * dt + k[1]) * dt + k[0], nxt)) segRev++;
                        if (Close(k[2] * dt + k[3], nxt)) segLin++;
                    }
                }
                foreach (var w in new[] { BitConverter.Int32BitsToSingle((int)c.Streamed[0]) }) { if (verbose && float.IsPositiveInfinity(w)) Console.WriteLine($"   first frame +inf: {c.Name} words={c.Streamed.Length} S={S} D={D} K={K} start={c.StartTime} stop={c.StopTime}"); var key = w.ToString("R"); firstT[key] = firstT.TryGetValue(key, out var q) ? q + 1 : 1; }
                { int p2 = 0; float lt = 0; while (p2 < c.Streamed.Length) { lt = BitConverter.Int32BitsToSingle((int)c.Streamed[p2]); p2 += 2 + 5 * (int)c.Streamed[p2 + 1]; }
                  var key = lt == c.StopTime ? "== stop" : (float.IsInfinity(lt) ? lt.ToString() : (lt > c.StopTime ? "> stop" : "< stop")); lastT[key] = lastT.TryGetValue(key, out var q) ? q + 1 : 1; }
                for (int ci = 0; ci < D && c.DenseFrames > 0; ci++)
                {
                    denseN++;
                    if (Eq(c.DenseSamples[ci], c.Delta[S + ci].start) && Eq(c.DenseSamples[(c.DenseFrames - 1) * D + ci], c.Delta[S + ci].stop)) denseOk++;
                }
                for (int ci = 0; ci < K; ci++)
                {
                    constN++;
                    if (Eq(c.Const[ci], c.Delta[S + D + ci].start) && Eq(c.Const[ci], c.Delta[S + D + ci].stop)) constOk++;
                }
            }
        }
        Console.WriteLine($"non-legacy clips parsed: {clips}");
        Console.WriteLine($"H1 S+D+K == valueDelta count: {h1} of {clips};  and == sum of binding widths (pos 3, rot 4, scale 3, other 1): {h1w} of {clips}");
        Console.WriteLine($"H2 streamed block decodes exactly as frames(time, n, n x (curve, k0..k3)): {h2} of {h1} ({streamedClips} with a non-empty block)");
        foreach (var (k, v) in errs) Console.WriteLine($"   streamed error {k}: {v}");
        Console.WriteLine($"   streamed curves with >=1 key: {curvesWithKeys}; first key at or before clip start: {firstKeyAtStart}");
        Console.WriteLine($"H3 streamed curves tested: {curvesTested}");
        for (int j = 0; j < 4; j++) Console.WriteLine($"   coefficient k{j}: equals delta.start at first key {match[0, j]} of {curvesTested}; equals delta.stop at last key <= stop {match[1, j]} of {curvesTested}");
        Console.WriteLine($"H5 rotation bindings, in-order mapping: unit quaternion at start {rotUnit[0]} of {rotN[0]}; control, mapping shifted by one curve: {rotUnit[1]} of {rotN[1]}");
        Console.WriteLine($"H4 segments (finite span): {segN}; continuity, k0 cubic..k3 constant: {segOk}; reversed order: {segRev}; linear k2/k3 only: {segLin}; infinite-span segments skipped: {segInf}");
        Console.WriteLine("   first frame time per clip: " + string.Join(", ", firstT.OrderByDescending(x => x.Value).Take(8).Select(x => $"{x.Key} x{x.Value}")));
        Console.WriteLine("   last frame time vs m_StopTime: " + string.Join(", ", lastT.Select(x => $"{x.Key} x{x.Value}")));
        Console.WriteLine($"H3 dense curves: first/last frame == delta start/stop: {denseOk} of {denseN}");
        Console.WriteLine($"H3 constant curves: value == delta start and stop: {constOk} of {constN}");
    }
}
