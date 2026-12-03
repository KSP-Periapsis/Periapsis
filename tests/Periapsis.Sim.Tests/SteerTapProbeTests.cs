// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using System.IO;
using System.Text;
using Periapsis.Data.Parts;
using Periapsis.Data.Physics;
using Periapsis.Data.Scene;
using Periapsis.Sim.Math;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Presentation;
using Xunit;
using Xunit.Abstractions;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 2093 (probe, not a check): a pad launch of the craft named by <c>PERIAPSIS_PROBE_CRAFT</c> with short steering taps during the ascent, one line per
/// tick into <c>PERIAPSIS_PROBE_OUT</c> (rates, control torque split, aerodynamic moment, the worst joint). Does nothing unless both are set.
/// <c>PERIAPSIS_PROBE_TAPS=start,length,gap,count,rate[,axis]</c> (seconds, rad/s; axis yaw or pitch), <c>PERIAPSIS_PROBE_SECONDS</c>,
/// <c>PERIAPSIS_PROBE_STAGES=t1,t2</c> (extra stage presses), <c>PERIAPSIS_PROBE_SAS=0</c>, <c>PERIAPSIS_PROBE_JOINTS=name,name</c> (extra columns).
/// </summary>
[Trait("Tier", "Install")]
public class SteerTapProbeTests
{
    private readonly ITestOutputHelper _out;
    public SteerTapProbeTests(ITestOutputHelper o) => _out = o;

    private const double Tick = 1.0 / 30.0;
    private static readonly CultureInfo Ci = CultureInfo.InvariantCulture;

    private static double[] Numbers(string? text) =>
        string.IsNullOrWhiteSpace(text) ? System.Array.Empty<double>() : text.Split(',').Where(x => double.TryParse(x, NumberStyles.Float, Ci, out _)).Select(x => double.Parse(x, Ci)).ToArray();

    [InstallFact]
    public void Taps_during_an_ascent()
    {
        var craftPath = System.Environment.GetEnvironmentVariable("PERIAPSIS_PROBE_CRAFT");
        var outPath = System.Environment.GetEnvironmentVariable("PERIAPSIS_PROBE_OUT");
        var root = Periapsis.Data.Tests.KspCorpus.InstallRoot;
        if (root == null || string.IsNullOrEmpty(craftPath) || string.IsNullOrEmpty(outPath))
            return;
        var tapText = System.Environment.GetEnvironmentVariable("PERIAPSIS_PROBE_TAPS") ?? "";
        var taps = Numbers(tapText);
        var pitchAxis = tapText.EndsWith("pitch", System.StringComparison.OrdinalIgnoreCase);
        var seconds = Numbers(System.Environment.GetEnvironmentVariable("PERIAPSIS_PROBE_SECONDS")) is { Length: > 0 } sec ? sec[0] : 30.0;
        var stages = Numbers(System.Environment.GetEnvironmentVariable("PERIAPSIS_PROBE_STAGES")).ToList();
        var sas = System.Environment.GetEnvironmentVariable("PERIAPSIS_PROBE_SAS") != "0";
        var jointNames = (System.Environment.GetEnvironmentVariable("PERIAPSIS_PROBE_JOINTS") ?? "").Split(',', System.StringSplitOptions.RemoveEmptyEntries);

        var dataDir = Path.Combine(root, "KSP_x64_Data");
        var gameData = Path.Combine(root, "GameData");
        var (catalogue, _) = InstallCache.PartCatalogueFrom(gameData);
        var s = DemoFreePlaySession.Create(
            bodyId: StockBodyConfigGenerator.GetBodyId("Kerbin"),
            spawnOnPad: true,
            bodiesConfigText: InstallCache.StockBodiesText(dataDir),
            externalCraftPath: craftPath,
            externalPartCatalogue: catalogue,
            externalResourceDensities: Periapsis.Sim.Config.ResourceDefinitionConfig.DensitiesKgPerUnitFromDirectory(gameData),
            physicsConfig: PhysicsConfig.ParseFile(Path.Combine(root, "Physics.cfg")),
            dragCubes: DragCubeSet.ParseFile(Path.Combine(root, "PartDatabase.cfg")));
        s.StabilityAssistEnabled = sas;
        s.StressRatiosWanted = false;
        s.SetControls(s.CurrentControls with { Throttle = 1.0, StageRequested = true });
        s.Step(Tick);

        var sb = new StringBuilder();
        sb.Append("t,alt,speed,qkPa,parts,massKg,inertia,cmd,wx,wy,wz,tiltDeg,holdErrDeg,rwX,rwY,gimX,gimY,gimYawDeg,gimPitchDeg,aeroX,aeroY,worst,worstPart,breaks");
        foreach (var j in jointNames)
            sb.Append(',').Append(j);
        sb.AppendLine();
        var steps = (int)System.Math.Round(seconds / Tick);
        var radius = 600000.0;
        for (var i = 1; i <= steps; i++)
        {
            var t = i * Tick;
            var cmd = 0.0;
            if (taps.Length >= 5)
            {
                var period = taps[1] + taps[2];
                var since = t - taps[0];
                if (since >= 0 && since < period * taps[3] && since % period < taps[1])
                    cmd = taps[4];
            }
            var stage = stages.Count > 0 && t >= stages[0];
            if (stage)
                stages.RemoveAt(0);
            s.SetControls(s.CurrentControls with { Throttle = 1.0, PitchRate = pitchAxis ? cmd : 0.0, YawRate = pitchAxis ? 0.0 : cmd, StageRequested = stage });
            s.Step(Tick);
            if (!s.TryPrimaryPhys(out var p, out var body))
                break;
            radius = body.EquatorialRadius ?? radius;
            var nose = s.EffectiveAttitude.Rotate(Vec3.UnitZ);
            var tilt = System.Math.Acos(System.Math.Clamp(Vec3.Dot(nose, p.Position.Normalized), -1, 1)) * 180 / System.Math.PI;
            var w = s.AngularVelocity;
            var c = s.LastWheelTorqueBody;
            var g = s.LastGimbalTorqueBody;
            var ga = s.LastGimbalAnglesRadians;
            var aero = s.LastAeroTorqueBody;
            var parts = s.World.Vessels[DemoFreePlaySession.PrimaryVesselIndex].AssemblyParts!;
            sb.Append(string.Format(Ci, "{0:F3},{1:F0},{2:F1},{3:F2},{4},{5:F0},{6:F0},{7:F3},{8:F5},{9:F5},{10:F5},{11:F3},{12:F3},{13:F0},{14:F0},{15:F0},{16:F0},{17:F3},{18:F3},{19:F0},{20:F0},{21:F4},{22},{23}",
                t, p.Position.Magnitude - radius, p.Velocity.Magnitude, s.DynamicPressureKPa, parts.Count, p.Mass, s.MomentOfInertiaAboutCom, cmd, w.X, w.Y, w.Z, tilt,
                s.HoldAttitudeErrorDegrees, c.X, c.Y, g.X, g.Y,
                ga.Y * 180 / System.Math.PI, ga.X * 180 / System.Math.PI, aero.X, aero.Y,
                s.StressWorstRatio, s.StressWorstPartId is { } id ? parts.FirstOrDefault(x => x.PartInstanceId == id).PartName + ":" + id : "", s.StressBreakCount));
            var ratios = s.LastStressRatios;
            foreach (var j in jointNames)
            {
                var best = 0.0;
                for (var k = 0; k < parts.Count && k < ratios.Count; k++)
                    if (parts[k].PartName == j && ratios[k] > best)
                        best = ratios[k];
                sb.Append(',').Append(best.ToString("F4", Ci));
            }
            sb.AppendLine();
        }
        sb.AppendLine("# peak " + s.StressPeakRatio.ToString("F4", Ci) + " " + s.StressPeakPartName + " breaks " + s.StressBreakCount + " " + string.Join(" | ", s.StressBreakLog));
        File.WriteAllText(outPath, sb.ToString());
        _out.WriteLine($"peak {s.StressPeakRatio:F4} {s.StressPeakPartName} breaks {s.StressBreakCount}");
    }
}
