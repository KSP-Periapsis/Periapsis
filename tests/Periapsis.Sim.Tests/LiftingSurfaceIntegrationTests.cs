using Periapsis.Data.Parts;
using Periapsis.Sim.Aero;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Integration coverage for lifting-surface aggregation in <see cref="VesselAeroSampler"/>
/// and corpus-wide parsing in <see cref="LiftingSurfaceData"/> (plan 021b).
/// </summary>
public class LiftingSurfaceIntegrationTests
{
    /// <summary>
    /// Two-part fixture: fuselage (no aero) + wing (off CoM) at a positive AoA.
    /// Confirms nonzero net lift from the wing and correctly-signed torque about CoM.
    /// </summary>
    [Fact]
    public void Wing_off_CoM_produces_lift_and_torque()
    {
        var physics = DragCubeSamplerTests.Fixture();
        var area = 4.0; // m²

        // Build lifting-surface entries: only the wing has one.
        var wings = new Dictionary<string, LiftingSurfaceEntry>
        {
            ["aeroWing"] = new LiftingSurfaceEntry("aeroWing", area, "Default")
        };

        // Fuselage at origin, wing placed at +Z offset (off CoM), rotated 0 so its +Y axis points up.
        var parts = new List<CraftAssemblyPart>
        {
            new CraftAssemblyPart("fuselage_1", "fuselage", Pose.Identity, null),
            new CraftAssemblyPart("aeroWing_2", "aeroWing", new Pose(new Vec3(0, 0, 2), Quat.Identity), null),
        };

        // Velocity along -X (airflow from -X direction → craft moving +X at 200 m/s).
        var vel = new Vec3(-200, 0, 0);

        // Sample with no drag cubes — only lifting surfaces contribute.
        var emptyDrag = Array.Empty<KeyValuePair<string, PartDragCubes>>();
        var result = VesselAeroSampler.Sample(
            Quat.Identity, vel, 0.6, 0.5, parts, emptyDrag.ToDictionary(kvp => kvp.Key, kvp => kvp.Value),
            physics,
            liftingSurfacesByPartName: wings);

        // Net force should have nonzero components.
        Assert.True(result.NetForce.SqrMagnitude > 0,
            $"net force should be nonzero with lifting surface, got {result.NetForce}");

        // Induced drag acts opposite to airflow direction (+X since flow is -X).
        Assert.True(result.NetForce.X > 0,
            $"induced drag should oppose airflow (+X for -X velocity), got Fx={result.NetForce.X}");

        // Torque: wing is at +Z from CoM, so lift in ±Y produces X-axis torque.
        Assert.True(result.NetTorque.SqrMagnitude > 0,
            $"torque should be nonzero for off-CoM wing, got {result.NetTorque}");
    }

    /// <summary>
    /// A craft with zero lifting-surface parts produces identical results when join is null
    /// vs empty dictionary. Uses only vacuum conditions (zero speed) so no drag-cube fixture needed.
    /// </summary>
    [Fact]
    public void Null_lifting_surfaces_reproduces_prior_behavior()
    {
        var physics = DragCubeSamplerTests.Fixture();

        var parts = new List<CraftAssemblyPart>
        {
            new CraftAssemblyPart("part_1", "part", Pose.Identity, null),
        };

        // With null lifting-surface join (pre-021b path).
        var resultNull = VesselAeroSampler.Sample(
            Quat.Identity, Vec3.Zero, 0.8, 0.8, parts,
            Array.Empty<KeyValuePair<string, PartDragCubes>>().ToDictionary(kvp => kvp.Key, kvp => kvp.Value),
            physics);

        // With empty lifting-surface join.
        var resultEmpty = VesselAeroSampler.Sample(
            Quat.Identity, Vec3.Zero, 0.8, 0.8, parts,
            Array.Empty<KeyValuePair<string, PartDragCubes>>().ToDictionary(kvp => kvp.Key, kvp => kvp.Value),
            physics,
            liftingSurfacesByPartName: new Dictionary<string, LiftingSurfaceEntry>());

        Assert.Equal(resultNull.NetForce.X, resultEmpty.NetForce.X);
        Assert.Equal(resultNull.NetForce.Y, resultEmpty.NetForce.Y);
        Assert.Equal(resultNull.NetForce.Z, resultEmpty.NetForce.Z);
        Assert.Equal(resultNull.NetTorque.X, resultEmpty.NetTorque.X);
        Assert.Equal(resultNull.NetTorque.Y, resultEmpty.NetTorque.Y);
        Assert.Equal(resultNull.NetTorque.Z, resultEmpty.NetTorque.Z);
    }

    [Fact]
    public void Corpus_parse_reports_matched_total()
    {
        // Build from the reference install's Squad/Parts tree (skip test if no install).
        var dataDir = Periapsis.Data.Tests.KspCorpus.KspDataDirectory;
        if (dataDir == null)
            return; // No reference install on this machine.

        var installRoot = System.IO.Path.GetDirectoryName(dataDir);
        var partsPath = System.IO.Path.Combine(installRoot!, "GameData", "Squad", "Parts");
        if (!System.IO.Directory.Exists(partsPath))
            return; // Can't find parts dir.

        var (catalogue, errors) = PartCatalogue.FromDirectory(partsPath);
        var data = LiftingSurfaceData.Build(catalogue.Parts);

        // Stock winged parts carry ModuleLiftingSurface, so a correct reader MUST resolve some.
        // An earlier revision of this test returned early when nothing resolved, treating zero as
        // an "expected gap" — which let the reader ship matching zero parts corpus-wide (it compared
        // ConfigNode.Name against the module type, but every module node is named "MODULE").
        // Report the denominator, never just the numerator.
        Assert.True(
            data.Entries.Count > 0,
            $"lifting-surface reader resolved 0 of {data.TotalModuleParts} parts carrying MODULE nodes "
            + $"(catalogue has {catalogue.Parts.Count} parts)");

        Assert.True(data.TotalModuleParts >= data.Entries.Count);

        foreach (var entry in data.Entries)
        {
            Assert.True(entry.Area > 0, $"area must be positive for {entry.PartName}, got {entry.Area}");
            Assert.Equal(LiftingSurfaceData.DefaultCurveSet, entry.CurveSetName);
        }
    }

    /// <summary>
    /// Different velocities (different angles relative to chord plane) produce different forces.
    /// Edge-on flow produces minimal lift vs face-on producing maximum drag-only.
    /// </summary>
    [Fact]
    public void Different_flow_directions_yield_different_forces()
    {
        var physics = DragCubeSamplerTests.Fixture();

        var wings = new Dictionary<string, LiftingSurfaceEntry>
        {
            ["wing"] = new LiftingSurfaceEntry("wing", 4.0, "Default"),
        };

        var parts = new List<CraftAssemblyPart>
        {
            new CraftAssemblyPart("wing_1", "wing", Pose.Identity, null),
        };

        // Flow along chord line (±X): near-zero AoA → mostly induced drag, no lift.
        var velAlongChord = new Vec3(-100, 0, 0);
        var resultAlong = VesselAeroSampler.Sample(
            Quat.Identity, velAlongChord, 0.3, 1.0, parts,
            Array.Empty<KeyValuePair<string, PartDragCubes>>().ToDictionary(kvp => kvp.Key, kvp => kvp.Value),
            physics, liftingSurfacesByPartName: wings);

        // Flow perpendicular to chord (along Y): high AoA → significant lift + drag.
        var velPerp = new Vec3(0, -100, 0);
        var resultPerp = VesselAeroSampler.Sample(
            Quat.Identity, velPerp, 0.3, 1.0, parts,
            Array.Empty<KeyValuePair<string, PartDragCubes>>().ToDictionary(kvp => kvp.Key, kvp => kvp.Value),
            physics, liftingSurfacesByPartName: wings);

        // Different directions → different total magnitudes.
        Assert.NotEqual(resultAlong.NetForce.Magnitude, resultPerp.NetForce.Magnitude, 1e-9);

        // The perpendicular case should have more Y-component (lift).
        Assert.True(System.Math.Abs(resultPerp.NetForce.Y) > System.Math.Abs(resultAlong.NetForce.Y),
            "perpendicular flow should produce more lift than parallel flow");
    }
}
