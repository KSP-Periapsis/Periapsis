// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Model;
using Periapsis.Data.Parts;
using Periapsis.Sim.Math;
using Periapsis.Sim.Physics;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 1480: a model that repeats a nozzle cluster under parents scaled by -1 (Near Future's pods) must give each copy its mirrored push direction.
/// Rotations alone gave every copy the direction of the unmirrored one: a translation then fired a diagonal set and the opposite command had no thruster.
/// </summary>
public class RcsMirroredNozzleTests
{
    private static ObjectNode Node(string name, float[] rot, float[] scale, params ObjectNode[] children) =>
        new(name, new float[] { 0, 0, 0 }, rot, scale, System.Array.Empty<MeshData>(), children);

    private static readonly float[] Identity = { 0, 0, 0, 1 };
    private static readonly float[] QuarterTurnZ = { 0, 0, 0.70710678f, 0.70710678f };

    /// <summary>Four clusters (scales +/-1 on X and Y), each with a nozzle pushing along the model's X and one along Y: eight nozzles, two per direction.</summary>
    private static ObjectNode MirroredModel()
    {
        ObjectNode Cluster(string n, float sx, float sy) => Node(n, Identity, new[] { sx, sy, 1f },
            Node("thrustVector", QuarterTurnZ, new[] { 1f, 1f, 1f }),
            Node("thrustVector", Identity, new[] { 1f, 1f, 1f }));
        return Node("root", Identity, new[] { 1f, 1f, 1f },
            Cluster("a", 1, 1), Cluster("b", -1, 1), Cluster("c", 1, -1), Cluster("d", -1, -1));
    }

    [Fact]
    public void Mirrored_clusters_give_mirrored_nozzle_directions()
    {
        var dirs = RcsData.DirectionsFromModel(MirroredModel(), "thrustVector");
        Assert.NotNull(dirs);
        Assert.Equal(8, dirs!.Count);
        var sx = 0.0; var sy = 0.0; var sz = 0.0;
        foreach (var d in dirs)
        {
            Assert.InRange(System.Math.Sqrt(d.X * d.X + d.Y * d.Y + d.Z * d.Z), 0.999999, 1.000001);
            sx += d.X; sy += d.Y; sz += d.Z;
        }
        // The eight nozzles come in opposite pairs, so their directions cancel; unmirrored they all pushed one of two ways (sum of length 8).
        Assert.True(System.Math.Abs(sx) + System.Math.Abs(sy) + System.Math.Abs(sz) < 1e-6, $"sum ({sx}, {sy}, {sz})");
        // Within a cluster the pair is perpendicular.
        Assert.True(System.Math.Abs(dirs[0].X * dirs[1].X + dirs[0].Y * dirs[1].Y + dirs[0].Z * dirs[1].Z) < 1e-6);
    }

    [Fact]
    public void Translation_along_each_nozzle_axis_pushes_along_it_and_the_two_are_perpendicular()
    {
        var dirs = RcsData.DirectionsFromModel(MirroredModel(), "thrustVector")!;
        var thrusters = new List<FlightControls.RcsThruster>();
        for (var i = 0; i < dirs.Count; i++)
            thrusters.Add(new FlightControls.RcsThruster(new Vec3(0.3 * i, 1, -0.2 * i), 10, 240, "MonoPropellant",
                Direction: new Vec3(dirs[i].X, dirs[i].Y, dirs[i].Z)));
        var a = new Vec3(dirs[0].X, dirs[0].Y, dirs[0].Z);
        var b = new Vec3(dirs[1].X, dirs[1].Y, dirs[1].Z);

        Vec3 Net(Vec3 command)
        {
            var duty = RcsAllocation.Duties(thrusters, command, Vec3.Zero);
            return RcsAllocation.Force(thrusters, duty).Normalized;
        }

        foreach (var (command, name) in new[] { (a, "a"), (a * -1.0, "-a"), (b, "b"), (b * -1.0, "-b") })
        {
            var net = Net(command);
            Assert.True(Vec3.Dot(net, command) > 0.9999, $"translate {name}: net {net.X:F3}, {net.Y:F3}, {net.Z:F3}");
        }
        Assert.True(System.Math.Abs(Vec3.Dot(Net(a), Net(b))) < 1e-6);
    }
}
