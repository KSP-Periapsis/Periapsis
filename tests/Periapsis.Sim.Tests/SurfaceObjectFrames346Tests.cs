// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Scene;
using Periapsis.Data.Tests;
using Periapsis.Sim.Frames;
using Xunit.Abstractions;
using GVec = Periapsis.Data.Geometry.Vec3d;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 346: the placement rule for surface objects (docs/17 §13). Two checks use facts the rule was not fitted to: the space centre's
/// stored heading must turn the reference orientation to true north, and the island airfield's strip must come out east-south-east, the heading its marker and its deck mesh agree on.
/// </summary>
[Trait("Tier", "Install")]
public class SurfaceObjectFrames346Tests
{
    private readonly ITestOutputHelper _out;

    public SurfaceObjectFrames346Tests(ITestOutputHelper output) => _out = output;

    private static IReadOnlyList<SurfaceObjectRecord>? Records()
    {
        var data = KspCorpus.KspDataDirectory;
        if (data is null)
            return null;
        using var sf = SerializedFile.Open(Path.Combine(data, "sharedassets9.assets"));
        return SurfaceObjectCatalogue.ReadAll(sf);
    }

    /// <summary>Compass heading of a body-fixed direction at the frame's place, from the geographic east and north there.</summary>
    private static double HeadingOf(SpaceCentreSiteFrame frame, GVec direction) =>
        SpaceCentreSiteFrame.Create(frame.AnchorBodyFixed, (0, 0, 0)).HeadingDegrees(direction);

    private static double Diff(double a, double b)
    {
        var d = (a - b) % 360.0;
        if (d > 180) d -= 360;
        if (d < -180) d += 360;
        return d;
    }

    [InstallFact]
    public void SpaceCentre_StoredHeading_TurnsTheReferenceToNorth()
    {
        if (Records() is not { } records)
            return;
        var ksc = records.First(r => r.Name == "KSC" && r.BodyName == "Kerbin");
        var frame = SurfaceObjectFrames.Create(ksc, 600000, null)!;
        // The local +Z image against the site frame's north at the same point.
        var north = HeadingOf(frame, frame.North);
        _out.WriteLine($"KSC local +Z heading {north:F3} deg (stored angle {ksc.FinalAngleDegrees})");
        // The reference orientation alone leaves it about 15.4 degrees east of north; the stored -15 takes it to within half a degree.
        Assert.True(System.Math.Abs(Diff(north, 0)) < 0.5, $"heading {north}");
    }

    [InstallFact]
    public void IslandAirfield_Strip_RunsEastWest()
    {
        if (Records() is not { } records)
            return;
        var island = records.First(r => r.Name == "IslandAirfield");
        var frame = SurfaceObjectFrames.Create(island, 600000, null)!;
        // The strip runs along the spawn point's own x axis, (0.98, 0, -0.20) in the airfield's axes (placedscan markers); the deck mesh's flat top has its
        // principal axis 15.8 degrees from the airfield's +x toward -z (placedscan extent). Neither was fitted to the heading rule, which came from the space
        // centre alone: that it puts the strip within half a degree of east-west (marker) and within 5 degrees (mesh) is the check.
        foreach (var (name, d, tolerance) in new[] { ("marker", new GVec(0.98, 0, -0.20), 1.0), ("deck mesh", new GVec(0.962, 0, -0.272), 5.0) })
        {
            var bodyFixed = frame.LocalDirectionToBodyFixed((d.X, d.Y, d.Z));
            var heading = HeadingOf(frame, new GVec(bodyFixed.X, bodyFixed.Y, bodyFixed.Z));
            _out.WriteLine($"island strip heading by the {name}: {heading:F2} deg");
            Assert.True(System.Math.Min(System.Math.Abs(Diff(heading, 90)), System.Math.Abs(Diff(heading, 270))) < tolerance, $"{name}: {heading}");
        }
    }

    [InstallFact]
    public void TransformPlaced_ObjectsStandOnTheLocalVertical()
    {
        if (Records() is not { } records)
            return;
        foreach (var r in records.Where(r => r.Placement == SurfaceObjectPlacement.Transform))
        {
            var frame = SurfaceObjectFrames.Create(r, 200000, null)!;
            var up = frame.Up;
            var radial = frame.AnchorBodyFixed;
            var cos = (up.X * radial.X + up.Y * radial.Y + up.Z * radial.Z) / radial.Length;
            _out.WriteLine($"{r.Name}: local +Y against the radial: cos {cos:F4}");
            Assert.True(cos > 0.95, $"{r.Name} {cos}");
        }
    }
}
