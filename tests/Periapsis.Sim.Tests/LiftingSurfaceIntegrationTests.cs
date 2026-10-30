// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;
using Periapsis.Sim.Aero;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Integration coverage for lifting-surface aggregation in <see cref="VesselAeroSampler"/>
/// and corpus-wide parsing in <see cref="LiftingSurfaceData"/> (plan 021b).
/// </summary>
[Trait("Tier", "Install")]
public class LiftingSurfaceIntegrationTests
{
    // -----------------------------------------------------------------------
    // Plan 049: frame-correct lifting-surface tests.
    //
    // The surface normal is the part's own +Z axis, composed through the body
    // basis (CraftAssembly.AssemblyToBodyBasis) the same way 048 does for drag
    // cubes. sin(α) = v̂ · n̂; the chord axis is not needed. Lift opposes the
    // flow's component along the normal (pushes the surface back toward edge-on).
    //
    // These tests build a part pose in assembly frame, convert to body frame
    // with AssemblyToBodyPose (the same path flight uses), and verify the lift
    // direction and magnitude in body frame.
    // -----------------------------------------------------------------------

    private const double Deg = System.Math.PI / 180.0;

    /// <summary>
    /// Build a single-fin part list with a body-frame pose derived from a known assembly-frame
    /// rotation via AssemblyToBodyPose. Returns the part list and the expected normal in body frame.
    /// </summary>
    private static (List<CraftAssemblyPart> Parts, Vec3 ExpectedNormalBody) BuildFinInBodyFrame(
        Quat assemblyRotation)
    {
        var assemblyPose = new Pose(Vec3.Zero, assemblyRotation);
        var bodyPose = CraftAssembly.AssemblyToBodyPose(assemblyPose);
        var part = new CraftAssemblyPart("fin_1", "basicFin", bodyPose, null);

        // The correct normal in body frame: part +Z in assembly space, then to body space.
        var normalAssembly = assemblyRotation.Rotate(Vec3.UnitZ);
        var normalBody = CraftAssembly.AssemblyToBodyPosition(normalAssembly);

        return (new List<CraftAssemblyPart> { part }, normalBody);
    }

    private static VesselAeroResult SampleWithFlow(
        List<CraftAssemblyPart> parts,
        Vec3 velocityBody)
    {
        var physics = DragCubeSamplerTests.Fixture();
        var wings = new Dictionary<string, LiftingSurfaceEntry>
        {
            ["basicFin"] = new LiftingSurfaceEntry("basicFin", 0.5, "Default")
        };
        var emptyDrag = new Dictionary<string, PartDragCubes>();
        return VesselAeroSampler.Sample(
            Quat.Identity, velocityBody, 0.3, 1.0, parts, emptyDrag, physics,
            liftingSurfacesByPartName: wings);
    }

    /// <summary>
    /// Extract the component of a force perpendicular to the flow direction.
    /// LiftForce from VesselAeroSampler includes induced drag (along flow), so we must
    /// remove the flow-parallel part to isolate the lift.
    /// </summary>
    private static Vec3 PerpendicularToFlow(Vec3 force, Vec3 velocity)
    {
        var vHat = velocity.Normalized;
        return force - vHat * Vec3.Dot(force, vHat);
    }

    /// <summary>
    /// Flow along the stack axis (body +Z) is in the fin's plane (perpendicular to the normal)
    /// when the fin's assembly rotation maps +Z to a direction in the XZ plane of assembly space.
    /// With identity assembly rotation, the correct normal is B.Rotate(UnitZ) = -UnitY, and
    /// body +Z is perpendicular to -UnitY → zero lift (only induced drag remains).
    /// </summary>
    [InstallFact]
    public void Flow_in_surface_plane_produces_zero_lift()
    {
        var (parts, normalBody) = BuildFinInBodyFrame(Quat.Identity);
        Assert.Equal(0, normalBody.X, 9);
        Assert.Equal(-1, normalBody.Y, 9);
        Assert.Equal(0, normalBody.Z, 9);

        // Flow along body +Z (the stack axis): perpendicular to the normal → zero AoA.
        var velocity = new Vec3(0, 0, 200);
        var result = SampleWithFlow(parts, velocity);

        // The perpendicular-to-flow component should be zero (only induced drag, which is along flow).
        var perpForce = PerpendicularToFlow(result.LiftForce, velocity);
        Assert.Equal(0, perpForce.Magnitude, 6);
    }

    /// <summary>
    /// Flow with a 5° component toward the fin's +Z face (along the normal in body frame)
    /// should produce nonzero lift, perpendicular to the flow, opposing the normal component.
    /// </summary>
    [InstallFact]
    public void Small_AoA_produces_lift_opposing_normal_component()
    {
        var (parts, normalBody) = BuildFinInBodyFrame(Quat.Identity);

        // Velocity in body frame: mostly forward (-Z, air coming from ahead) with a small
        // component along -Y (hitting the face whose normal is -UnitY).
        var speed = 200.0;
        var velocity = speed * new Vec3(0, -System.Math.Sin(5 * Deg), -System.Math.Cos(5 * Deg));

        var result = SampleWithFlow(parts, velocity);

        // Extract the lift component (perpendicular to flow).
        var liftOnly = PerpendicularToFlow(result.LiftForce, velocity);

        // Lift should be nonzero.
        Assert.True(liftOnly.Magnitude > 1.0,
            $"Expected nonzero lift, got {liftOnly.Magnitude}");

        // Lift should oppose the flow's component along the normal: the flow has a component
        // along -UnitY (the normal), so the lift should push in the +UnitY direction (opposing).
        var liftAlongNormal = Vec3.Dot(liftOnly, normalBody);
        Assert.True(liftAlongNormal < 0,
            $"Lift should oppose the normal component of flow. Dot(lift, normal) = {liftAlongNormal}");
    }

    /// <summary>
    /// Flipping the sign of the AoA (flow hits the other face) should produce equal and opposite lift.
    /// </summary>
    [InstallFact]
    public void Flipped_AoA_produces_opposite_lift()
    {
        var (parts, _) = BuildFinInBodyFrame(Quat.Identity);
        var speed = 200.0;

        var velPos = speed * new Vec3(0, -System.Math.Sin(5 * Deg), -System.Math.Cos(5 * Deg));
        var velNeg = speed * new Vec3(0, System.Math.Sin(5 * Deg), -System.Math.Cos(5 * Deg));

        var resultPos = SampleWithFlow(parts, velPos);
        var resultNeg = SampleWithFlow(parts, velNeg);

        // The lift components (perpendicular to their respective flows) should be equal and opposite.
        // Both flows share the same Z component, so we compare the Y components of the lift
        // (the direction that flips with the AoA sign).
        var liftYPos = PerpendicularToFlow(resultPos.LiftForce, velPos).Y;
        var liftYNeg = PerpendicularToFlow(resultNeg.LiftForce, velNeg).Y;
        Assert.True(liftYPos > 0 && liftYNeg < 0 || liftYPos < 0 && liftYNeg > 0,
            $"Flipped AoA should flip the lift. Y components: {liftYPos} vs {liftYNeg}");
        Assert.Equal(-liftYPos, liftYNeg, 6);
    }

    /// <summary>
    /// Spanwise flow (along the fin's span, part +X mapped to body frame) should produce zero lift.
    /// </summary>
    [InstallFact]
    public void Spanwise_flow_produces_zero_lift()
    {
        var (parts, _) = BuildFinInBodyFrame(Quat.Identity);

        // Span direction in body frame: part +X through identity assembly rotation, then B.
        var spanBody = CraftAssembly.AssemblyToBodyPosition(Vec3.UnitX);

        var velocity = spanBody * 200.0;
        var result = SampleWithFlow(parts, velocity);

        // The perpendicular-to-flow component should be zero (only induced drag along flow).
        var perpForce = PerpendicularToFlow(result.LiftForce, velocity);
        Assert.Equal(0, perpForce.Magnitude, 6);
    }

    /// <summary>
    /// A fin rotated 90° around the stack axis should have its lift rotated 90° too.
    /// </summary>
    [InstallFact]
    public void Rotated_fin_produces_rotated_lift()
    {
        // Fin at identity assembly rotation.
        var (parts0, normal0) = BuildFinInBodyFrame(Quat.Identity);
        // Fin rotated 90° about assembly +Y (the stack axis).
        var rot90 = Quat.FromAxisAngle(Vec3.UnitY, 90 * Deg);
        var (parts90, normal90) = BuildFinInBodyFrame(rot90);

        // The normals should be 90° apart.
        var angleBetweenNormals = System.Math.Acos(
            System.Math.Clamp(Vec3.Dot(normal0.Normalized, normal90.Normalized), -1, 1));
        Assert.Equal(90 * Deg, angleBetweenNormals, 6);

        // Use a flow that has a nonzero component along both normals.
        // normal0 = -UnitY, normal90 = -UnitX. Flow must have both X and Y components.
        var speed = 200.0;
        var flowDir0 = new Vec3(-System.Math.Sin(5 * Deg), -System.Math.Sin(5 * Deg), -System.Math.Cos(10 * Deg)).Normalized;
        var velocity0 = flowDir0 * speed;
        // Rotate the flow direction 90° about body +Z (stack axis) to match the fin rotation.
        var rotBody90 = CraftAssembly.AssemblyToBodyOrientation(rot90);
        var velocity90 = rotBody90.Rotate(flowDir0) * speed;

        var result0 = SampleWithFlow(parts0, velocity0);
        var result90 = SampleWithFlow(parts90, velocity90);

        // Extract the lift components (perpendicular to flow).
        var lift0 = PerpendicularToFlow(result0.LiftForce, velocity0);
        var lift90 = PerpendicularToFlow(result90.LiftForce, velocity90);

        Assert.True(lift0.Magnitude > 0.1, $"Expected nonzero lift for fin0, got {lift0.Magnitude}");
        Assert.True(lift90.Magnitude > 0.1, $"Expected nonzero lift for fin90, got {lift90.Magnitude}");

        // Exactly the first fin's lift, turned by the same rotation (not merely "90° apart": the
        // lift has a component along the stack axis, which the rotation leaves alone).
        var expected90 = rotBody90.Rotate(lift0);
        Assert.Equal(expected90.X, lift90.X, 6);
        Assert.Equal(expected90.Y, lift90.Y, 6);
        Assert.Equal(expected90.Z, lift90.Z, 6);
    }

    /// <summary>
    /// Plan 049 acceptance at sampler level, on real data: four stock <c>basicFin</c> with the
    /// rotations the Periapsis editor wrote for <c>launch.craft</c> (identity, 180° and ±90° about
    /// the stack axis), 1.4 m aft of the centre of mass, real <c>Physics.cfg</c> lift curves. With
    /// the flow 5° off the nose, the fins' torque must turn the nose back toward the flow, and the
    /// two fins edge-on to the tilt must add no lift.
    /// </summary>
    [InstallFact]
    public void Real_basicFin_ring_gives_restoring_torque()
    {
        var dataDir = Periapsis.Data.Tests.KspCorpus.KspDataDirectory;
        if (dataDir == null)
            return; // No reference install on this machine.
        var installRoot = System.IO.Path.GetDirectoryName(dataDir)!;
        var (catalogue, _) = InstallCache.PartCatalogueFrom(System.IO.Path.Combine(installRoot, "GameData", "Squad", "Parts", "Aero"));
        var wings = LiftingSurfaceData.Build(catalogue.Parts).Entries.ToDictionary(e => e.PartName);
        Assert.True(wings.ContainsKey("basicFin"), "basicFin must resolve as a lifting surface");
        var physics = Periapsis.Data.Physics.PhysicsConfig.ParseFile(System.IO.Path.Combine(installRoot, "Physics.cfg"));

        // Assembly frame: stack along +Y, fins 0.6 m out, 1.4 m below the CoM (origin).
        var s = System.Math.Sqrt(0.5);
        var fins = new (Vec3 Pos, Quat Rot)[]
        {
            (new Vec3(0.6, -1.4, 0), new Quat(0, 1, 0, 0)),
            (new Vec3(0, -1.4, 0.6), new Quat(0, s, 0, s)),
            (new Vec3(-0.6, -1.4, 0), Quat.Identity),
            (new Vec3(0, -1.4, -0.6), new Quat(0, -s, 0, s)),
        };
        var parts = fins.Select((f, i) => new CraftAssemblyPart(
            $"fin_{i}", "basicFin", CraftAssembly.AssemblyToBodyPose(new Pose(f.Pos, f.Rot)), null)).ToList();

        // Nose is body +Z. Flow 5° off the nose toward body +X.
        var velocity = 200.0 * new Vec3(System.Math.Sin(5 * Deg), 0, System.Math.Cos(5 * Deg));
        var result = VesselAeroSampler.Sample(
            Quat.Identity, velocity, 0.6, 1.0, parts, new Dictionary<string, PartDragCubes>(), physics,
            liftingSurfacesByPartName: wings);

        // Turning the nose (+Z) toward the velocity is a rotation about +Z × v̂ = +Y.
        Assert.True(result.LiftTorque.Y > 0, $"fins must restore the nose; lift torque = {result.LiftTorque}");
        // Lift acts toward -X (against the sideways flow component) — a side force, no lift along the tilt axis.
        var liftOnly = PerpendicularToFlow(result.LiftForce, velocity);
        Assert.True(liftOnly.X < 0, $"lift must push against the cross-flow; lift = {liftOnly}");
        Assert.Equal(0, liftOnly.Y, 6);
    }

    /// <summary>
    /// Two-part fixture: fuselage (no aero) + wing (off CoM) at a positive AoA.
    /// Confirms nonzero net lift from the wing and correctly-signed torque about CoM.
    /// Updated for plan 049: the surface normal is part +Z through the body basis.
    /// For identity pose, normal = B.Rotate(UnitZ) = -UnitY. Velocity must have a Y component
    /// to produce lift (the old test used pure -X flow which was in the surface plane → zero AoA).
    /// </summary>
    [InstallFact]
    public void Wing_off_CoM_produces_lift_and_torque()
    {
        var physics = DragCubeSamplerTests.Fixture();
        var area = 4.0; // m²

        // Build lifting-surface entries: only the wing has one.
        var wings = new Dictionary<string, LiftingSurfaceEntry>
        {
            ["aeroWing"] = new LiftingSurfaceEntry("aeroWing", area, "Default")
        };

        // Fuselage at origin, wing placed at +Z offset (off CoM), identity pose.
        // Normal in body frame = B.Rotate(UnitZ) = -UnitY.
        var parts = new List<CraftAssemblyPart>
        {
            new CraftAssemblyPart("fuselage_1", "fuselage", Pose.Identity, null),
            new CraftAssemblyPart("aeroWing_2", "aeroWing", new Pose(new Vec3(0, 0, 2), Quat.Identity), null),
        };

        // Velocity with a component along the normal (-UnitY): flow hits the +Z face of the part.
        var vel = new Vec3(-200, -20, 0);

        // Sample with no drag cubes — only lifting surfaces contribute.
        var emptyDrag = Array.Empty<KeyValuePair<string, PartDragCubes>>();
        var result = VesselAeroSampler.Sample(
            Quat.Identity, vel, 0.6, 0.5, parts, emptyDrag.ToDictionary(kvp => kvp.Key, kvp => kvp.Value),
            physics,
            liftingSurfacesByPartName: wings);

        // Net force should have nonzero components.
        Assert.True(result.NetForce.SqrMagnitude > 0,
            $"net force should be nonzero with lifting surface, got {result.NetForce}");

        // Lift opposes the normal component of flow: flow has -Y component, normal is -UnitY,
        // so lift pushes in +Y direction.
        var vHat = vel.Normalized;
        var liftOnly = result.LiftForce - vHat * Vec3.Dot(result.LiftForce, vHat);
        Assert.True(liftOnly.Y > 0,
            $"lift should oppose normal component (+Y for flow with -Y component), got liftY={liftOnly.Y}");

        // Torque: wing is at +Z from CoM, lift in +Y produces X-axis torque.
        Assert.True(result.NetTorque.SqrMagnitude > 0,
            $"torque should be nonzero for off-CoM wing, got {result.NetTorque}");
    }

    /// <summary>
    /// A craft with zero lifting-surface parts produces identical results when join is null
    /// vs empty dictionary. Uses only vacuum conditions (zero speed) so no drag-cube fixture needed.
    /// </summary>
    [InstallFact]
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

    [InstallFact]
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

        var (catalogue, errors) = InstallCache.PartCatalogueFrom(partsPath);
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

        // Capsule bottoms declare their own axis, curve set and required-free node (plan 049).
        if (data.Entries.FirstOrDefault(e => e.PartName == "mk1pod_v2") is { PartName: not null } pod)
        {
            Assert.Equal("CapsuleBottom", pod.CurveSetName);
            Assert.Equal('Y', pod.NormalAxis);
            Assert.Equal(-1, pod.NormalSign);
            Assert.Equal("node_stack_bottom", pod.RequiredFreeNodeKey);
        }
        if (data.Entries.FirstOrDefault(e => e.PartName == "basicFin") is { PartName: not null } fin)
        {
            Assert.Equal('Z', fin.NormalAxis);
            Assert.Null(fin.RequiredFreeNodeKey);
            Assert.Equal(0.12 * LiftingSurfaceData.AreaPerLiftRating, fin.Area, 9);
        }

        foreach (var entry in data.Entries)
        {
            Assert.True(entry.Area > 0, $"area must be positive for {entry.PartName}, got {entry.Area}");
            // Plan 049: modules may name their curve set (liftingSurfaceCurve). Stock names only
            // these; the old assertion that every entry is Default held only because the reader
            // ignored the key.
            // Plan 125: the airbrake (ModuleAeroSurface) names SpeedBrake.
            Assert.Contains(entry.CurveSetName, new[] { LiftingSurfaceData.DefaultCurveSet, "CapsuleBottom", "Custom", "SpeedBrake" });
        }
    }

    /// <summary>
    /// Different velocities (different angles relative to surface plane) produce different forces.
    /// Flow in the surface plane produces only induced drag; flow along the normal produces max lift.
    /// Updated for plan 049: normal = part +Z through body basis = -UnitY for identity pose.
    /// </summary>
    [InstallFact]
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

        // Flow along X (in the surface plane, perpendicular to normal -UnitY): zero AoA → induced drag only.
        var velInPlane = new Vec3(-100, 0, 0);
        var resultInPlane = VesselAeroSampler.Sample(
            Quat.Identity, velInPlane, 0.3, 1.0, parts,
            Array.Empty<KeyValuePair<string, PartDragCubes>>().ToDictionary(kvp => kvp.Key, kvp => kvp.Value),
            physics, liftingSurfacesByPartName: wings);

        // Flow along -Y (along the normal): high AoA → significant lift + drag.
        var velAlongNormal = new Vec3(0, -100, 0);
        var resultAlongNormal = VesselAeroSampler.Sample(
            Quat.Identity, velAlongNormal, 0.3, 1.0, parts,
            Array.Empty<KeyValuePair<string, PartDragCubes>>().ToDictionary(kvp => kvp.Key, kvp => kvp.Value),
            physics, liftingSurfacesByPartName: wings);

        // Different directions → different total magnitudes.
        Assert.NotEqual(resultInPlane.NetForce.Magnitude, resultAlongNormal.NetForce.Magnitude, 1e-9);

        // The normal-aligned case should have more Y-component (lift opposes normal).
        Assert.True(System.Math.Abs(resultAlongNormal.NetForce.Y) > System.Math.Abs(resultInPlane.NetForce.Y),
            "normal-aligned flow should produce more lift than in-plane flow");
    }

    /// <summary>
    /// Plan 112 M1: a control-surface entry (same area, curve set and axis rules as a wing) sampled at 5 degrees
    /// of attack gives the same lift as a wing of that area, perpendicular to the flow and opposing the flow's
    /// component along the normal.
    /// </summary>
    [InstallFact]
    public void Control_surface_entry_lifts_like_a_wing_of_the_same_area()
    {
        var physics = DragCubeSamplerTests.Fixture();
        const double area = 1.5;
        var entries = new Dictionary<string, LiftingSurfaceEntry>
        {
            ["wing"] = new LiftingSurfaceEntry("wing", area, "Default"),
            ["elevon"] = new LiftingSurfaceEntry("elevon", area, "Default",
                ControlRangeDegrees: 15, ControlAreaFraction: 1, ActuatorSpeedDegreesPerSecond: 30, ControlTransformName: "elevon"),
        };
        var velocity = 150.0 * new Vec3(0, -System.Math.Sin(5 * Deg), -System.Math.Cos(5 * Deg));
        var emptyDrag = new Dictionary<string, PartDragCubes>();

        Vec3 Lift(string name)
        {
            var parts = new List<CraftAssemblyPart> { new CraftAssemblyPart(name + "_1", name, new Pose(new Vec3(0, 0, 2), Quat.Identity), null) };
            var r = VesselAeroSampler.Sample(Quat.Identity, velocity, 0.4, 1.0, parts, emptyDrag, physics, liftingSurfacesByPartName: entries);
            return PerpendicularToFlow(r.LiftForce, velocity);
        }

        var wing = Lift("wing");
        var elevon = Lift("elevon");
        Assert.True(wing.Magnitude > 1.0, $"expected lift, got {wing.Magnitude}");
        Assert.Equal(wing.X, elevon.X, 9);
        Assert.Equal(wing.Y, elevon.Y, 9);
        Assert.Equal(wing.Z, elevon.Z, 9);
        // Flow has a -Y component along the normal (-UnitY): lift pushes +Y, perpendicular to the flow.
        Assert.True(elevon.Y > 0);
        Assert.Equal(0, Vec3.Dot(elevon, velocity.Normalized), 6);
    }
}
