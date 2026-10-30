// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using System.IO;
using Periapsis.Data.Parts;
using Periapsis.Data.Physics;
using Periapsis.Sim.Aero;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Xunit;
using Xunit.Abstractions;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 239: body lift of a lone part against angle of attack, five shapes, against
/// <c>docs/observations/data/OBS-2026-10-14-body-lift-aoa.csv</c> (<c>[P]</c>: 500 m, 100 m/s, q = 5,300 Pa, Mach 0.284).
/// Skips silently when no reference install is present.
/// </summary>
[Trait("Tier", "Install")]
public sealed class BodyLiftByShape239Tests
{
    private const double Deg = System.Math.PI / 180.0;
    private readonly ITestOutputHelper _out;
    public BodyLiftByShape239Tests(ITestOutputHelper o) => _out = o;

    private static string CsvPath()
    {
        var dir = AppContext.BaseDirectory;
        while (dir != null && !File.Exists(Path.Combine(dir, "docs", "observations", "data", "OBS-2026-10-14-body-lift-aoa.csv")))
            dir = Path.GetDirectoryName(dir);
        return Path.Combine(dir!, "docs", "observations", "data", "OBS-2026-10-14-body-lift-aoa.csv");
    }

    [InstallFact]
    public void Body_lift_matches_the_reference_across_angle_of_attack_for_five_shapes()
    {
        var root = Periapsis.Data.Tests.KspCorpus.InstallRoot;
        if (root == null) { _out.WriteLine("no install"); return; }
        var physics = PhysicsConfig.ParseFile(Path.Combine(root, "Physics.cfg"));
        var cubes = VesselAeroSampler.ResolveByPartName(DragCubeSet.ParseFile(Path.Combine(root, "PartDatabase.cfg")));
        const double rho = 2 * 5300.0 / (100.0 * 100.0);

        var byPart = File.ReadAllLines(CsvPath()).Skip(1)
            .Select(l => l.Split(','))
            .GroupBy(f => f[0]);
        var count = 0;
        foreach (var g in byPart)
        {
            var rows = g.Select(f => (Aoa: double.Parse(f[1], CultureInfo.InvariantCulture), Lift: double.Parse(f[2], CultureInfo.InvariantCulture))).ToList();
            var parts = new List<CraftAssemblyPart> { new("p_1", VesselAeroSampler.UrlToPartName(g.Key), new Pose(Vec3.Zero, Quat.Identity), null) };
            double sumSq = 0;
            var line = g.Key + ":";
            foreach (var (aoa, reference) in rows)
            {
                var v = CraftAssembly.AssemblyToBodyPosition(new Vec3(System.Math.Sin(aoa * Deg), System.Math.Cos(aoa * Deg), 0)) * 100.0;
                var r = VesselAeroSampler.Sample(Quat.Identity, v, VesselAeroSampler.BodyLiftReferenceMach, rho, parts, cubes, physics, bodyLift: true);
                var ours = r.LiftForce.Magnitude;
                sumSq += (ours - reference) * (ours - reference);
                line += $" {aoa:F0}deg {ours:F0}/{reference:F0}";
                count++;
            }
            var rms = System.Math.Sqrt(sumSq / rows.Count);
            var top = rows.Max(x => x.Lift);
            _out.WriteLine($"{line}  RMS {rms:F0} N = {100 * rms / top:F1} % of 15-deg lift");
            Assert.True(rms <= 0.10 * top, $"{g.Key}: RMS {rms:F0} N exceeds 10 % of {top:F0} N");
        }
        Assert.Equal(25, count);
    }
}
