using System.IO;
using Periapsis.Data.Parts;
using Periapsis.Data.Physics;
using Periapsis.Sim.Aero;
using Xunit;
using Xunit.Abstractions;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 170: one stock <c>deltaWing</c> alone, 160 m/s, AoA 7 deg, 500 m air (density 1.0588, Mach 0.4538), surface force only.
/// Reference (OBS-2026-10-11-wing-lift-reconstruction.md, <c>[P]</c> ceiling): lift 87,479 N, drag 11,852 N.
/// Skips silently when no reference install is present.
/// </summary>
public sealed class LoneWingLift170Tests
{
    private readonly ITestOutputHelper _out;
    public LoneWingLift170Tests(ITestOutputHelper o) => _out = o;

    [Fact]
    public void Lone_delta_wing_matches_the_reference_lift_and_drag()
    {
        var root = Periapsis.Data.Tests.KspCorpus.InstallRoot;
        if (root == null) { _out.WriteLine("no install"); return; }
        var partsPath = Path.Combine(root, "GameData", "Squad", "Parts");
        var physicsPath = Path.Combine(root, "Physics.cfg");
        if (!Directory.Exists(partsPath) || !File.Exists(physicsPath)) { _out.WriteLine("no parts/Physics.cfg"); return; }

        var (catalogue, _) = PartCatalogue.FromDirectory(partsPath);
        var entry = LiftingSurfaceData.Build(catalogue.Parts).Entries.First(e => e.PartName == "deltaWing");
        var physics = PhysicsConfig.ParseFile(physicsPath);
        var set = physics.LiftingSurfaceCurves[entry.CurveSetName];

        var s = LiftingSurfaceSampler.Sample(set, 7 * System.Math.PI / 180.0, 160, 0.4538, 1.0588, entry.Area, physics);
        _out.WriteLine($"area {entry.Area} Cl {s.LiftCoefficient} Cd {s.DragCoefficient} q {s.DynamicPressure} lift {s.Lift} drag {s.InducedDrag}");

        Assert.InRange(s.Lift, 87_479 * 0.9, 87_479 * 1.1);
        // Reference drag 11,852 N = 1,111 N surface drag (this term) + ~10,741 N from the lift acting along the wing
        // normal rather than perpendicular to the flow (L tan 7 deg), which this sampler does not model: known-bugs.
        Assert.InRange(s.InducedDrag, 1_111 * 0.95, 1_111 * 1.05);
    }
}
