// Auto-check for Q-16-pressure-model: does THIS build's own pressure function reproduce the stored pressure curve
// of doc 16 SS5.5?  Self-contained; no project dependencies.  Paste into any Unity project that contains the game's
// scripts (the reference install via PressureProbe's route, or the B-side reconstruction) and run a flight scene.
//
// It runs once, ~3 s after the flight scene starts (and again on Alt+F10), for every atmosphere body that exists:
//   - samples body.GetPressure(h) at every stored keyframe altitude and at 199 evenly spaced altitudes in between;
//   - compares with the stored curve (kPa against metres, cubic Hermite between keyframes, doc 01 SS6);
//   - prints PASS/FAIL per body with the worst relative error, and writes the same text to
//     <root>/PluginData/PressureCurveCheck/result.txt  (if that path cannot be written, only the log).
// PASS threshold: worst relative error <= 0.5 % over all sampled altitudes below the atmosphere top.
//
// The numbers embedded below are DATA read from the install's files (docs/16 SS5.5; curvescan-output.txt), not code.
// PROVENANCE OF A RESULT: a run in the original install is an observation (confidence ceiling [C]); a run in the
// B-side reconstruction is reconstruction-sourced and caps anything citing it at [P], like
// observations/OBS-2026-10-03-launch-site-terrain-heights.md SS0.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

namespace PressureCurveCheck
{
    [KSPAddon(KSPAddon.Startup.Flight, false)]
    public class PressureCurveCheck : MonoBehaviour
    {
        const double PassRelativeError = 0.005;
        const int Between = 200;

        // body name -> keyframes { altitude m, pressure kPa, inTangent, outTangent } (stored curve 8)
        static readonly Dictionary<string, double[][]> Stored = new Dictionary<string, double[][]>
        {
            { "Kerbin", new double[][] {
                new double[]{ 0, 101.324997, 0, -0.0150163 },
                new double[]{ 1241.02502, 84.0291595, -0.0128985, -0.0128983 },
                new double[]{ 2439.59302, 69.6813812, -0.0110788, -0.0110786 },
                new double[]{ 3597.11011, 57.7800102, -0.00951548, -0.00951534 },
                new double[]{ 4714.94189, 47.9086189, -0.00817254, -0.00817242 },
                new double[]{ 5794.40918, 39.7214813, -0.00701892, -0.00701881 },
                new double[]{ 6836.79102, 32.9316902, -0.00602797, -0.00602788 },
                new double[]{ 7843.32812, 27.3010902, -0.00517678, -0.0051767 },
                new double[]{ 8815.21973, 22.6320591, -0.00444566, -0.00444558 },
                new double[]{ 10786.4199, 15.3683996, -0.00301653, -0.00301646 },
                new double[]{ 12101.4004, 11.8731298, -0.00232927, -0.00232922 },
                new double[]{ 13417.0498, 9.17279816, -0.00179859, -0.00179855 },
                new double[]{ 16678.4707, 4.84226084, -0.000944854, -0.000944832 },
                new double[]{ 21143.0996, 2.05009699, -0.00038941, -0.0003894 },
                new double[]{ 26977.9199, 0.690592885, -0.000125256, -0.000125253 },
                new double[]{ 33593.8203, 0.220173404, -3.62688e-05, -3.62679e-05 },
                new double[]{ 42081.8711, 0.0576846898, -9.06316e-06, -9.06297e-06 },
                new double[]{ 49312.1289, 0.0175379403, -3.0294e-06, -3.02933e-06 },
                new double[]{ 56669.9492, 0.00459182402, -8.82717e-07, -8.827e-07 },
                new double[]{ 62300.8398, 0.00149707205, -3.07709e-07, -3.07703e-07 },
                new double[]{ 70000, 0, 0, 0 }
            } },
            { "Laythe", new double[][] {
                new double[]{ 0, 60.7949982, 0, -0.00521638 },
                new double[]{ 5250, 33.4089813, -0.00425271, -0.00425271 },
                new double[]{ 10000, 17.7860508, -0.00240777, -0.00240777 },
                new double[]{ 17000, 7.10057688, -0.00109206, -0.00109206 },
                new double[]{ 22000, 3.81242108, -0.000467701, -0.000467701 },
                new double[]{ 31000, 1.312482, -0.000196177, -0.000196177 },
                new double[]{ 38000, 0.510405481, -7.85581e-05, -7.85581e-05 },
                new double[]{ 50000, 0, 0, 0 }
            } },
            { "Eve", new double[][] {
                new double[]{ 0, 506.625, 0, -0.0442385 },
                new double[]{ 15000, 95.6891022, -0.0130493, -0.0130493 },
                new double[]{ 25000, 18.0733395, -0.00301222, -0.00301222 },
                new double[]{ 40000, 3.5, -0.000568935, -0.000568935 },
                new double[]{ 50000, 0.121777199, -2.02962e-05, -2.02962e-05 },
                new double[]{ 60000, 0.0230007395, -3.8335e-06, -3.8335e-06 },
                new double[]{ 70000, 0.00434427802, -7.24e-07, -7.24e-07 },
                new double[]{ 80000, 0.000820528308, -1.368e-07, -1.368e-07 },
                new double[]{ 90000, 0, -2.58e-08, 0 }
            } },
            { "Duna", new double[][] {
                new double[]{ 0, 6.75500011, 0, -0.0007 },
                new double[]{ 12000, 1.27600002, -0.000223, -0.000223 },
                new double[]{ 20000, 0.240999997, -4.22e-05, -4.22e-05 },
                new double[]{ 35000, 0.0149999997, -2.78707e-06, -2.78707e-06 },
                new double[]{ 50000, 0, 0, 0 }
            } },
            { "Jool", new double[][] {
                new double[]{ 0, 5066.25, 0, -0.672397 },
                new double[]{ 10000, 1519.875, -0.134659, -0.134659 },
                new double[]{ 29000, 628.043579, -0.0144925, -0.0144925 },
                new double[]{ 123450, 22.2600002, -0.00156216, -0.00156216 },
                new double[]{ 150000, 2, -0.000136146, -0.000136146 },
                new double[]{ 170000, 0.100000001, -1.00128e-05, -1.00128e-05 },
                new double[]{ 200000, 0, 0, 0 }
            } }
        };

        float _runAt = -1f;

        void Start() { _runAt = Time.time + 3f; }

        void Update()
        {
            if (_runAt > 0f && Time.time >= _runAt) { _runAt = -1f; Run(); }
            bool alt = Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt);
            if (alt && Input.GetKeyDown(KeyCode.F10)) Run();
        }

        static double Hermite(double[][] k, double h)
        {
            if (h <= k[0][0]) return k[0][1];
            int n = k.Length;
            if (h >= k[n - 1][0]) return k[n - 1][1];
            for (int i = 0; i + 1 < n; i++)
            {
                if (h > k[i + 1][0]) continue;
                double dt = k[i + 1][0] - k[i][0], u = (h - k[i][0]) / dt, u2 = u * u, u3 = u2 * u;
                return (2 * u3 - 3 * u2 + 1) * k[i][1] + (u3 - 2 * u2 + u) * dt * k[i][3]
                     + (-2 * u3 + 3 * u2) * k[i + 1][1] + (u3 - u2) * dt * k[i + 1][2];
            }
            return k[n - 1][1];
        }

        void Run()
        {
            var sb = new StringBuilder("PressureCurveCheck (stored curve of doc 16 SS5.5 vs this build's GetPressure)\n");
            int pass = 0, fail = 0, seen = 0;
            foreach (var body in FindObjectsOfType<CelestialBody>())
            {
                double[][] keys;
                if (!body.atmosphere || !Stored.TryGetValue(body.bodyName, out keys)) continue;
                seen++;
                try
                {
                    double top = keys[keys.Length - 1][0];
                    var hs = new List<double>();
                    foreach (var k in keys) if (k[0] < top) hs.Add(k[0]);
                    for (int i = 1; i < Between; i++) hs.Add(top * i / Between);
                    double worst = 0, worstH = 0, worstRead = 0, worstWant = 0;
                    foreach (var h in hs)
                    {
                        double want = Hermite(keys, h), read = body.GetPressure(h);
                        double e = Math.Abs(read - want) / want;
                        if (e > worst) { worst = e; worstH = h; worstRead = read; worstWant = want; }
                    }
                    bool ok = worst <= PassRelativeError;
                    if (ok) pass++; else fail++;
                    sb.AppendFormat(CultureInfo.InvariantCulture,
                        "{0}: {1}  worst rel. error {2:P4} at {3:F0} m (read {4:G6} kPa, stored {5:G6} kPa), {6} altitudes\n",
                        body.bodyName, ok ? "PASS" : "FAIL", worst, worstH, worstRead, worstWant, hs.Count);
                }
                catch (Exception ex)
                {
                    fail++;
                    sb.Append(body.bodyName).Append(": ERROR ").Append(ex.GetType().Name).Append(": ").Append(ex.Message).Append('\n');
                }
            }
            sb.AppendFormat("{0} atmosphere bodies checked: {1} PASS, {2} FAIL\n", seen, pass, fail);
            if (seen == 0) sb.Append("No atmosphere body from the stored set was found in this scene.\n");
            var text = sb.ToString();
            Debug.Log(text);
            try
            {
                var dir = Path.Combine(KSPUtil.ApplicationRootPath, "PluginData", "PressureCurveCheck");
                Directory.CreateDirectory(dir);
                File.WriteAllText(Path.Combine(dir, "result.txt"), text, Encoding.UTF8);
            }
            catch (Exception) { /* log only */ }
        }
    }
}
