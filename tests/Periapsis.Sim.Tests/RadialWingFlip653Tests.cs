// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;
using Periapsis.Sim.Aero;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Xunit.Abstractions;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 653: a Radial twin of a wing or control surface is a flipped part (its geometry negated along its lift normal, the pose the reflection's), and the aero reads it in that flipped frame. The pair
/// then lifts the same, a pair of elevators pitches the craft the same way, and a pair of ailerons rolls it opposite ways on the two sides (which is rolling it one way). Body frame as in
/// <see cref="ControlSurfaces112M2Tests"/>: +Z forward, +Y up, +X right; the lift normal (assembly Z) is body -Y, so the flip negates body Y and the reflection across the middle plane body X.
/// </summary>
public class RadialWingFlip653Tests
{
    private const double Deg = System.Math.PI / 180.0;
    private readonly ITestOutputHelper _out;

    public RadialWingFlip653Tests(ITestOutputHelper output) => _out = output;

    private static readonly LiftingSurfaceEntry Elevon = ControlSurfaces112M2Tests.Elevon(fraction: 0.5);

    // Body-frame twin pose of the part at (x, 0, -2) reflected across the middle plane: S_b * D_b = a half turn about the forward axis.
    private static List<CraftAssemblyPart> Pair(bool flipTwin) => new()
    {
        new CraftAssemblyPart("w_1", "surface", new Pose(new Vec3(2, 0, -2), Quat.Identity), null),
        new CraftAssemblyPart("w_2", "surface", new Pose(new Vec3(-2, 0, -2), Quat.FromAxisAngle(Vec3.UnitZ, System.Math.PI)), null, MirrorAxis: flipTwin ? 2 : -1),
    };

    [Fact]
    public void A_flipped_wing_pair_lifts_the_same_and_makes_mirrored_rolling_moments()
    {
        var physics = DragCubeSamplerTests.Fixture();
        var parts = Pair(true);
        var velocity = ControlSurfaces112M2Tests.PositiveAoaVelocity(150, 4);
        var empty = new Dictionary<string, PartDragCubes>();
        var lifting = new Dictionary<string, LiftingSurfaceEntry> { ["surface"] = Elevon };
        VesselAeroResult One(int i) => VesselAeroSampler.Sample(Quat.Identity, velocity, 0.3, 1.2, new List<CraftAssemblyPart> { parts[i] }, empty, physics, liftingSurfacesByPartName: lifting,
            dragOcclusion: new VesselDragOcclusion(new Dictionary<string, double[]>(), new Dictionary<string, string>()));
        var a = One(0);
        var b = One(1);
        _out.WriteLine($"force a {a.NetForce.X:F2},{a.NetForce.Y:F2},{a.NetForce.Z:F2} b {b.NetForce.X:F2},{b.NetForce.Y:F2},{b.NetForce.Z:F2}; torque a {a.NetTorque.X:F2},{a.NetTorque.Y:F2},{a.NetTorque.Z:F2} b {b.NetTorque.X:F2},{b.NetTorque.Y:F2},{b.NetTorque.Z:F2}");
        Assert.True(System.Math.Abs(a.NetForce.Y) > 1.0, "the wing lifts");
        Assert.Equal(a.NetForce.Y, b.NetForce.Y, 6);
        Assert.Equal(a.NetForce.Z, b.NetForce.Z, 6);
        Assert.Equal(a.NetForce.X, b.NetForce.X, 6);
        Assert.Equal(a.NetTorque.X, b.NetTorque.X, 6); // the same pitching moment
        Assert.Equal(a.NetTorque.Z, -b.NetTorque.Z, 6); // opposite rolling moments about the forward axis
    }

    [Fact]
    public void Flipped_ailerons_roll_opposite_ways_and_flipped_elevators_pitch_the_same_way()
    {
        var physics = DragCubeSamplerTests.Fixture();
        var parts = Pair(true);
        var lifting = new Dictionary<string, LiftingSurfaceEntry> { ["surface"] = Elevon };
        var surfaces = ControlSurfaces.Find(parts, lifting);
        Assert.Equal(2, surfaces.Count);
        var velocity = ControlSurfaces112M2Tests.PositiveAoaVelocity(150, 3);
        var measured = ControlSurfaces.Measure(surfaces, parts, Quat.Identity, velocity, 0.3, 1.2, physics);
        var s0 = measured.Signs[0];
        var s1 = measured.Signs[1];
        _out.WriteLine($"signs a ({s0.X},{s0.Y},{s0.Z}) b ({s1.X},{s1.Y},{s1.Z}); responses a {measured.Responses[0].X:F2},{measured.Responses[0].Z:F2} b {measured.Responses[1].X:F2},{measured.Responses[1].Z:F2}");
        // The deflection of a flipped surface is signed against its own (flipped) lift normal, so the SIGNS differ between the two sides on the axis where the physical deflections must; what the craft
        // feels is the sign times the response: a pitch command gives both surfaces the same pitching moment, a roll command two rolling moments of one sense (the pair rolls the craft, never cancels).
        Assert.NotEqual(0.0, s0.X);
        Assert.NotEqual(0.0, s0.Z);
        var pitch0 = s0.X * measured.Responses[0].X;
        var pitch1 = s1.X * measured.Responses[1].X;
        var roll0 = s0.Z * measured.Responses[0].Z;
        var roll1 = s1.Z * measured.Responses[1].Z;
        Assert.True(pitch0 > 0 && pitch1 > 0, $"pitch moments {pitch0} / {pitch1}");
        Assert.Equal(pitch0, pitch1, 6);
        Assert.True(roll0 > 0 && roll1 > 0, $"roll moments {roll0} / {roll1}");
        Assert.Equal(roll0, roll1, 6);
        Assert.Equal(2.0 * System.Math.Abs(measured.Responses[0].Z), measured.Authority.Z, 6);
        // For a surface symmetric about its flip plane (this one has no centre-of-lift offset) the flip changes nothing in the measurement; it matters for the offsets (centre of lift or pressure, body-lift centre, node directions) the sampler reads in the part's own axes.
        var unflipped = Pair(false);
        var m2 = ControlSurfaces.Measure(ControlSurfaces.Find(unflipped, lifting), unflipped, Quat.Identity, velocity, 0.3, 1.2, physics);
        var same = m2.Signs[0].X * m2.Responses[0].X == m2.Signs[1].X * m2.Responses[1].X;
        _out.WriteLine($"unflipped twin: pitch signs {m2.Signs[0].X},{m2.Signs[1].X}, responses {m2.Responses[0].X:F1},{m2.Responses[1].X:F1}, same moment {same}");
    }
}
