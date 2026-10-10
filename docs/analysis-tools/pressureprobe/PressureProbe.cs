// Observation instrument for Q-16-pressure-model (format-docs/observations/QUEUE.md): records what the running
// reference install reports for atmospheric pressure, so the stored pressure curve (doc 16 SS5.5) can be
// confirmed or refuted against behaviour.
//
// Provenance: written from the game's PUBLIC modding surface only (member names used as code literals so the
// plugin binds); no decompiled source was read. It measures external behaviour; it does not interpret it.
//
// Two recordings, both to a CSV under <install>/PluginData/PressureProbe/ :
//   1. FLIGHT LOG  (automatic)  Every time the active vessel's altitude moves 250 m from the last row while inside
//      an atmosphere, one row of what the flight readouts report: static pressure (kPa), air density, external
//      temperature, altitude. This is the observation proper - it is the value a player can read in flight.
//   2. SWEEP       (Alt+F10)    A black-box call of the current body's own pressure/temperature functions at a
//      fixed altitude grid, 0 .. atmosphere depth. Gives the whole curve in one go with no flying; label it as
//      "function output" in the record, not as a UI reading.
// Press Alt+F11 to write a one-line marker row (e.g. after changing something) - optional.
using System;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

namespace PressureProbe
{
    [KSPAddon(KSPAddon.Startup.Flight, false)]
    public class PressureProbeFlight : MonoBehaviour
    {
        const double StepMetres = 250.0;
        const double SweepStepMetres = 100.0;

        string _dir;
        string _flightPath;
        double _lastLogged = double.NaN;
        string _lastBody;
        int _rows;

        static string Stamp() => DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
        static string F(double v) => v.ToString("R", CultureInfo.InvariantCulture);

        void Start()
        {
            _dir = Path.Combine(KSPUtil.ApplicationRootPath, "PluginData", "PressureProbe");
            Directory.CreateDirectory(_dir);
            _flightPath = Path.Combine(_dir, "flight-" + Stamp() + ".csv");
            File.WriteAllText(_flightPath, "ut,body,altitude_m,static_pressure_kPa,density_kg_m3,external_temp_K,note\n", Encoding.UTF8);
            Say("PressureProbe: logging to " + _flightPath + " ; Alt+F10 = sweep, Alt+F11 = marker");
        }

        void FixedUpdate()
        {
            var v = FlightGlobals.ActiveVessel;
            if (v == null || v.mainBody == null || !v.mainBody.atmosphere) return;
            var alt = v.altitude;
            if (alt > v.mainBody.atmosphereDepth) return;

            var body = v.mainBody.bodyName;
            if (body != _lastBody) { _lastBody = body; _lastLogged = double.NaN; }
            if (!double.IsNaN(_lastLogged) && Math.Abs(alt - _lastLogged) < StepMetres) return;
            _lastLogged = alt;
            Row(v, "");
        }

        void Update()
        {
            bool alt = Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt);
            if (alt && Input.GetKeyDown(KeyCode.F10)) Sweep();
            if (alt && Input.GetKeyDown(KeyCode.F11))
            {
                var v = FlightGlobals.ActiveVessel;
                if (v != null) { Row(v, "marker"); Say("PressureProbe: marker row written"); }
            }
        }

        void Row(Vessel v, string note)
        {
            var line = F(Planetarium.GetUniversalTime()) + "," + v.mainBody.bodyName + "," + F(v.altitude) + "," +
                       F(v.staticPressurekPa) + "," + F(v.atmDensity) + "," + F(v.externalTemperature) + "," + note + "\n";
            File.AppendAllText(_flightPath, line, Encoding.UTF8);
            _rows++;
        }

        void Sweep()
        {
            var v = FlightGlobals.ActiveVessel;
            var body = v != null ? v.mainBody : FlightGlobals.currentMainBody;
            if (body == null || !body.atmosphere) { Say("PressureProbe: current body has no atmosphere"); return; }

            var path = Path.Combine(_dir, "sweep-" + body.bodyName + "-" + Stamp() + ".csv");
            var sb = new StringBuilder("body,altitude_m,pressure_kPa,temperature_K,density_kg_m3\n");
            var depth = body.atmosphereDepth;
            for (double h = 0.0; h <= depth + 1e-6; h += SweepStepMetres)
                AppendSweepRow(sb, body, h);
            AppendSweepRow(sb, body, depth); // the top itself
            File.WriteAllText(path, sb.ToString(), Encoding.UTF8);
            Say("PressureProbe: sweep written to " + path);
        }

        static void AppendSweepRow(StringBuilder sb, CelestialBody body, double h)
        {
            var p = body.GetPressure(h);
            var t = body.GetTemperature(h);
            var d = body.GetDensity(p, t);
            sb.Append(body.bodyName).Append(',').Append(F(h)).Append(',').Append(F(p)).Append(',')
              .Append(F(t)).Append(',').Append(F(d)).Append('\n');
        }

        static void Say(string msg)
        {
            Debug.Log(msg);
            ScreenMessages.PostScreenMessage(msg, 6f, ScreenMessageStyle.UPPER_CENTER);
        }
    }
}
