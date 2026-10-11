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
/// Plan 172: one stock <c>MK1Fuselage</c> / <c>fuelTank</c> alone, nose-on, 160 m/s, 500 m air (density 1.0586, Mach 0.4537,
/// q 13,550.6 Pa). Reference (OBS-2026-10-11b, <c>[P]</c> ceiling): MK1Fuselage drag 12,367 N at AoA 0; 15,028 N drag and 2,450 N
/// lift at AoA 7 (fuelTank 12,366 / 15,026 / 2,449). Skips silently when no reference install is present.
/// </summary>
public sealed class LoneBody172Tests
{
    private const double Deg = System.Math.PI / 180.0;
    private readonly ITestOutputHelper _out;
    public LoneBody172Tests(ITestOutputHelper o) => _out = o;

    [Theory]
    [InlineData("MK1Fuselage", 12_367.0, 15_028.0, 2_450.0)]
    [InlineData("fuelTank", 12_366.0, 15_026.0, 2_449.0)]
    public void Lone_body_matches_the_reference_drag_and_lift(string name, double drag0, double drag7, double lift7)
    {
        var root = Periapsis.Data.Tests.KspCorpus.InstallRoot;
        if (root == null) { _out.WriteLine("no install"); return; }
        var physics = PhysicsConfig.ParseFile(Path.Combine(root, "Physics.cfg"));
        var cubes = VesselAeroSampler.ResolveByPartName(DragCubeSet.ParseFile(Path.Combine(root, "PartDatabase.cfg")));
        var cube = cubes[name].ByLabel["Default"];
        for (var i = 0; i < 6; i++)
            _out.WriteLine($"{name} face {i}: area {cube.Faces[i].Area} coeff {cube.Faces[i].Coefficient}");

        const double speed = 160, mach = 0.4537, rho = 1.0586;
        var cc = new { Tip = new Periapsis.Sim.Curves.HermiteCurve(physics.DragTip), Surface = new Periapsis.Sim.Curves.HermiteCurve(physics.DragSurface), Tail = new Periapsis.Sim.Curves.HermiteCurve(physics.DragTail), Multiplier = new Periapsis.Sim.Curves.HermiteCurve(physics.DragMultiplierCurve), CdPower = new Periapsis.Sim.Curves.HermiteCurve(physics.DragCdPower), PseudoReynolds = new Periapsis.Sim.Curves.HermiteCurve(physics.DragPseudoReynolds), Cd = new Periapsis.Sim.Curves.HermiteCurve(physics.DragCd) };
        _out.WriteLine($"tip {cc.Tip.Evaluate(mach)} surf {cc.Surface.Evaluate(mach)} tail {cc.Tail.Evaluate(mach)} mult {cc.Multiplier.Evaluate(mach)} cdpow {cc.CdPower.Evaluate(mach)} pr {cc.PseudoReynolds.Evaluate(rho * speed)}");
        for (var i = 0; i < 6; i++)
            _out.WriteLine($"  face {i} shapedCd {cc.Cd.Evaluate(cube.Faces[i].Coefficient, extrapolate: true)}");
        var bl = physics.LiftingSurfaceCurves["BodyLift"];
        foreach (var a in new[] { 7.0, 82.0 })
        {
            var ls = LiftingSurfaceSampler.Sample(bl, a * Deg, speed, mach, rho, 1.0, physics);
            _out.WriteLine($"BodyLift aoa {a}: Cl*liftMach {ls.LiftCoefficient} q {ls.DynamicPressure} lift/area {ls.Lift}");
        }
        _out.WriteLine($"bodyLiftMultiplier {physics.BodyLiftMultiplier} liftMultiplier {physics.LiftMultiplier}");
        var parts = new List<CraftAssemblyPart> { new("p_1", name, new Pose(Vec3.Zero, Quat.Identity), null) };

        // Nose-on is along part Y; try both senses (face polarity Q5a is open).
        double[] angles = { 0, 7 };
        foreach (var sign in new[] { 1.0, -1.0 })
            foreach (var a in angles)
            {
                var vPart = new Vec3(System.Math.Sin(a * Deg), sign * System.Math.Cos(a * Deg), 0);
                var v = CraftAssembly.AssemblyToBodyBasis.Rotate(vPart) * speed;
                var r = VesselAeroSampler.Sample(Quat.Identity, v, mach, rho, parts, cubes, physics, bodyLift: true);
                _out.WriteLine($"{name} sign {sign} AoA {a}: drag {r.DragForce.Magnitude:F0} lift {r.LiftForce.Magnitude:F0}");
            }

        var v0 = CraftAssembly.AssemblyToBodyBasis.Rotate(new Vec3(0, 1, 0)) * speed;
        var v7 = CraftAssembly.AssemblyToBodyBasis.Rotate(new Vec3(System.Math.Sin(7 * Deg), System.Math.Cos(7 * Deg), 0)) * speed;
        var r0 = VesselAeroSampler.Sample(Quat.Identity, v0, mach, rho, parts, cubes, physics, bodyLift: true);
        var r7 = VesselAeroSampler.Sample(Quat.Identity, v7, mach, rho, parts, cubes, physics, bodyLift: true);
        Assert.InRange(r0.DragForce.Magnitude, drag0 * 0.99, drag0 * 1.01);
        Assert.InRange(r7.DragForce.Magnitude, drag7 * 0.99, drag7 * 1.01);
        Assert.InRange(r7.LiftForce.Magnitude, lift7 * 0.98, lift7 * 1.02);
    }
}
