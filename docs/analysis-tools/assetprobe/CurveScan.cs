// Instrument for doc 16 SS5.5-SS5.6: find EVERY AnimationCurve inside each atmosphere-bearing CelestialBody's
// own data, independently of the field-by-field parse AtmoCurve.cs walks, and test the last one as a stored
// pressure-against-altitude curve.
//
// The oracle (it does not depend on knowing what any curve means). A serialized AnimationCurve in this corpus
// is  int32 N, N x 28-byte Keyframe, then the int32s (m_PreInfinity, m_PostInfinity, m_RotationOrder) = (2, 2, 4)
// (doc 16 SS3.1). A 4-byte-aligned offset o is accepted as a curve start only if ALL of:
//   1. 1 <= N <= 64;
//   2. the three int32s at o + 4 + 28N are exactly (2, 2, 4);
//   3. every keyframe has weightedMode == 0 and inWeight == outWeight == 1/3 (the corpus constants, doc 16 SS3.1).
// Random bytes satisfy (2) with probability ~2^-96, so an accepted offset is a curve. The scan runs over the whole
// of the body's custom data, so a curve the field walk never reached is still found.
//
// Prints, per body: every curve found (offset, N, domain, value range, the bytes between consecutive curves);
// then tests the LAST curve as pressure (monotone, domain end == atmosphereDepth, value[0] against the scalar
// sealevelPressure) and prints the gravity each pressure keyframe's own tangent implies under the hydrostatic
// relation dP/dh = -P*M*g/(R*T(h)) with T(h) from the first (temperature) curve and M from the scalar block.
//
// Only data bytes are read; the scalar block offsets are doc 16 SS2's (name-length group rule, as AtmoCurve.cs).
using System.Text;

static class CurveScan
{
    const double R = 8.314462618; // J/(mol K), CODATA 2019

    record Curve(int Offset, int N, int End, List<(float T, float V, float In, float Out)> Keys);

    static bool Is13(float f) => Math.Abs(f - 1f / 3f) < 1e-6f;

    static List<Curve> Find(byte[] b, long cs, int len)
    {
        var found = new List<Curve>();
        for (int o = 0; o + 4 <= len; o += 4)
        {
            uint n = BitConverter.ToUInt32(b, (int)(cs + o));
            if (n < 1 || n > 64) continue;
            long end = o + 4 + 28L * n;
            if (end + 12 > len) continue;
            if (BitConverter.ToInt32(b, (int)(cs + end)) != 2 || BitConverter.ToInt32(b, (int)(cs + end + 4)) != 2 ||
                BitConverter.ToInt32(b, (int)(cs + end + 8)) != 4) continue;
            var keys = new List<(float, float, float, float)>();
            bool ok = true;
            for (int k = 0; k < n && ok; k++)
            {
                int a = (int)(cs + o + 4 + 28 * k);
                ok = BitConverter.ToInt32(b, a + 16) == 0 && Is13(BitConverter.ToSingle(b, a + 20)) && Is13(BitConverter.ToSingle(b, a + 24));
                keys.Add((BitConverter.ToSingle(b, a), BitConverter.ToSingle(b, a + 4), BitConverter.ToSingle(b, a + 8), BitConverter.ToSingle(b, a + 12)));
            }
            if (ok) found.Add(new Curve(o, (int)n, (int)end + 12, keys));
        }
        return found;
    }

    // Cubic Hermite with explicit tangents, clamped outside the key range (doc 01 SS6).
    static double Eval(List<(float T, float V, float In, float Out)> k, double t)
    {
        if (t <= k[0].T) return k[0].V;
        if (t >= k[^1].T) return k[^1].V;
        for (int i = 0; i + 1 < k.Count; i++)
        {
            if (t > k[i + 1].T) continue;
            double dt = k[i + 1].T - k[i].T, u = (t - k[i].T) / dt;
            double u2 = u * u, u3 = u2 * u;
            return (2 * u3 - 3 * u2 + 1) * k[i].V + (u3 - 2 * u2 + u) * dt * k[i].Out
                 + (-2 * u3 + 3 * u2) * k[i + 1].V + (u3 - u2) * dt * k[i + 1].In;
        }
        return k[^1].V;
    }

    public static void Run(string[] files, string scriptIdHex, string? nameFilter)
    {
        var all = AtmoCurve.LoadBodies(files, scriptIdHex);
        Console.WriteLine($"scriptId={scriptIdHex}: {all.Count} CelestialBody instance(s) corpus-wide");
        int withBlock = 0, eightCurves = 0, pressureOk = 0;

        foreach (var body in all.OrderBy(x => x.Name))
        {
            if (nameFilter != null && !body.Name.Equals(nameFilter, StringComparison.OrdinalIgnoreCase)) continue;
            if (body.CustomLen < 4) continue;
            int nameLen = BitConverter.ToInt32(body.B, (int)body.CustomStart);
            if (nameLen < 0 || nameLen > 64) continue;
            int p = nameLen <= 4 ? 396 : 400;
            if (body.CustomLen < p + 72 + 4) continue; // no atmosphere block (doc 16 SS2 negative control)

            long cs = body.CustomStart;
            double p0 = BitConverter.ToDouble(body.B, (int)(cs + p));
            double molar = BitConverter.ToDouble(body.B, (int)(cs + p + 8));
            var curves = Find(body.B, cs, body.CustomLen);
            if (curves.Count == 0) continue; // Sun-like: block present but nothing populated
            withBlock++;

            Console.WriteLine();
            Console.WriteLine($"== {body.Name} == file={body.File} pathId={body.PathId} P=+{p} sealevelPressure={p0:G9} kPa meanMolarMass={molar:G6} customLen={body.CustomLen}");
            Console.WriteLine($"  {curves.Count} AnimationCurve(s) found by the (2,2,4)+1/3-weights oracle over the whole custom data");
            for (int i = 0; i < curves.Count; i++)
            {
                var c = curves[i];
                var gap = i + 1 < curves.Count ? $" gapToNext={curves[i + 1].Offset - c.End}B" : $" tailAfter={body.CustomLen - c.End}B";
                Console.WriteLine($"    #{i + 1} @+{c.Offset,-5} N={c.N,-3} ends@+{c.End,-5} t[{c.Keys[0].T:G7}..{c.Keys[^1].T:G7}] v[{c.Keys[0].V:G7}..{c.Keys[^1].V:G7}]{gap}");
            }
            if (curves.Count != 8) { Console.WriteLine($"  NOTE: expected 8 curves, found {curves.Count}"); continue; }
            eightCurves++;

            var temp = curves[0].Keys;
            var pr = curves[7];
            double depth = temp[^1].T;
            bool timesInc = pr.Keys.Zip(pr.Keys.Skip(1), (a, c) => c.T > a.T).All(x => x);
            bool monoDec = pr.Keys.Zip(pr.Keys.Skip(1), (a, c) => c.V <= a.V).All(x => x);
            bool domainOk = pr.Keys[0].T == 0 && Math.Abs(pr.Keys[^1].T - depth) < 0.01;
            bool endsZero = pr.Keys[^1].V == 0;
            double ratio = pr.Keys[0].V / p0;
            Console.WriteLine($"  pressure curve (#8): N={pr.N} times strictly increasing={timesInc}; values non-increasing={monoDec}; domain 0..atmosphereDepth({depth:G7})={domainOk}; last value==0: {endsZero}; value[0]/sealevelPressure={ratio:G6}");
            if (timesInc && monoDec && domainOk && endsZero) pressureOk++;

            var ge = new List<double>();
            for (int i = 0; i + 1 < pr.Keys.Count; i++)
            {
                var k = pr.Keys[i];
                double tk = Eval(temp, k.T);
                ge.Add(-k.Out / k.V * R * tk / molar);
            }
            Console.WriteLine($"  implied g_eff = -outTangent/P * R*T(h)/M per keyframe: min={ge.Min():F4} max={ge.Max():F4} m/s2 (compare with the body's surface gravity, doc 15)");
            for (int i = 0; i < pr.Keys.Count; i++)
            {
                var k = pr.Keys[i];
                Console.WriteLine($"    P[{i + 1,2}] h={k.T,-12:G9} p={k.V,-14:G9} in={k.In,-12:G6} out={k.Out,-12:G6}" + (i < ge.Count ? $" gEff={ge[i]:F4}" : ""));
            }
            Console.WriteLine($"  temperature curve (#1), for the fit:");
            for (int i = 0; i < temp.Count; i++)
                Console.WriteLine($"    T[{i + 1,2}] h={temp[i].T,-12:G9} t={temp[i].V,-12:G9} in={temp[i].In,-12:G6} out={temp[i].Out,-12:G6}");
        }

        Console.WriteLine();
        Console.WriteLine($"totals: {all.Count} CelestialBody instance(s) scanned, {withBlock} with at least one curve, {eightCurves} of {withBlock} with exactly 8 curves, {pressureOk} of {eightCurves} whose 8th curve passes the pressure-curve checks");
    }
}
