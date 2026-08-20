using Periapsis.Sim.Craft;
using Periapsis.Sim.Frames;
using Periapsis.Sim.Math;
using Periapsis.Sim.Vessel;
using SimWorld = Periapsis.Sim.World.World;

namespace Periapsis.Sim.Presentation;

/// <summary>
/// Pure sim→render projection (ADR-001/002). No engine types.
/// </summary>
public static class SimPresentationAdapter
{
    /// <summary>
    /// Build a camera-local frame. Default camera origin = primary vessel inertial position
    /// (flight near-vessel policy, docs/10 §1.1).
    /// When <paramref name="primaryAttitude"/> is set, the primary vessel's camera-local
    /// forward/up are that attitude's +Z / +Y axes; otherwise the prograde placeholder remains.
    /// </summary>
    public static RenderFrameSnapshot Capture(
        SimWorld world,
        Vec3? cameraOriginInertial = null,
        int primaryVesselIndex = 0,
        Quat? primaryAttitude = null)
    {
        Guard.ThrowIfNull(world);

        var origin = cameraOriginInertial ?? ResolvePrimaryVesselOrigin(world, primaryVesselIndex);
        var bodies = new List<RenderBodySnapshot>(world.Bodies.Count);
        foreach (var body in world.Bodies)
        {
            if (!world.BodyPositions.TryGetValue(body.Id, out var centre))
                centre = Vec3.Zero;

            var local = CameraProjection.ProjectToCameraLocal(centre, origin);
            var radius = body.EquatorialRadius is double r && r > 0 ? (float)r : 0f;
            var rotAngle = (float)body.RotationAngleAt(world.UniversalTime);
            bodies.Add(new RenderBodySnapshot(body.Id, body.Name, local, radius, rotAngle));
        }

        var vessels = new List<RenderVesselSnapshot>(world.Vessels.Count);
        for (var i = 0; i < world.Vessels.Count; i++)
        {
            var entry = world.Vessels[i];
            var inertial = VesselInertialPosition(world, entry.Vessel);
            var local = CameraProjection.ProjectToCameraLocal(inertial, origin);

            Float3 forward;
            Float3 up;
            if (primaryAttitude is Quat attitude && i == primaryVesselIndex)
            {
                forward = CameraLocalDirection(inertial, attitude.Rotate(Vec3.UnitZ), origin);
                up = CameraLocalDirection(inertial, attitude.Rotate(Vec3.UnitY), origin);
            }
            else
            {
                // Attitude not yet authoritative on rails point-mass vessels: placeholder axes.
                // Forward ≈ prograde in camera-local when velocity is available; else +Z.
                forward = PlaceholderForward(world, entry.Vessel, origin);
                up = new Float3(0f, 1f, 0f);
            }

            var renderParts = BuildRenderParts(entry.AssemblyParts);
            vessels.Add(new RenderVesselSnapshot(i, entry.Vessel.Name, local, forward, up, entry.PartNames, renderParts));
        }

        return new RenderFrameSnapshot(world.UniversalTime, origin, bodies, vessels);
    }

    public static Vec3 ResolvePrimaryVesselOrigin(SimWorld world, int primaryVesselIndex = 0)
    {
        Guard.ThrowIfNull(world);
        if (world.Vessels.Count == 0)
            return Vec3.Zero;
        var idx = primaryVesselIndex;
        if (idx < 0 || idx >= world.Vessels.Count)
            idx = 0;
        return VesselInertialPosition(world, world.Vessels[idx].Vessel);
    }

    public static Vec3 VesselInertialPosition(SimWorld world, RailsVessel vessel)
    {
        Guard.ThrowIfNull(world);
        Guard.ThrowIfNull(vessel);

        var body = FindBody(world, vessel.DominantBodyId);
        world.BodyPositions.TryGetValue(vessel.DominantBodyId, out var centre);
        var bodyVel = Vec3.Zero;
        if (world.BodyVelocities is not null)
            world.BodyVelocities.TryGetValue(vessel.DominantBodyId, out bodyVel);

        return vessel.InertialState(body.Mu, centre, bodyVel).Position;
    }

    /// <summary>
    /// Map assembly parts to vessel-body-frame render DTOs.
    /// Null assembly → null (probe fallback). Parts are already in assembly frame;
    /// the mapping applies the assembly→body change of basis (Block 1).
    /// </summary>
    private static IReadOnlyList<RenderPartSnapshot>? BuildRenderParts(
        IReadOnlyList<CraftAssemblyPart>? assemblyParts)
    {
        if (assemblyParts is null || assemblyParts.Count == 0)
            return null;

        var render = new List<RenderPartSnapshot>(assemblyParts.Count);
        for (var i = 0; i < assemblyParts.Count; i++)
        {
            var p = assemblyParts[i];
            var bodyPose = CraftAssembly.AssemblyToBodyPose(p.LocalPose);
            render.Add(new RenderPartSnapshot(p.PartName, bodyPose.Position, bodyPose.Rotation));
        }
        return render;
    }

    private static Float3 PlaceholderForward(SimWorld world, RailsVessel vessel, Vec3 origin)
    {
        var body = FindBody(world, vessel.DominantBodyId);
        world.BodyPositions.TryGetValue(vessel.DominantBodyId, out var centre);
        var bodyVel = Vec3.Zero;
        if (world.BodyVelocities is not null)
            world.BodyVelocities.TryGetValue(vessel.DominantBodyId, out bodyVel);

        var st = vessel.InertialState(body.Mu, centre, bodyVel);
        var v = st.Velocity;
        if (v.SqrMagnitude < 1e-12)
            return new Float3(0f, 0f, 1f);

        return CameraLocalDirection(st.Position, v, origin);
    }

    private static Float3 CameraLocalDirection(Vec3 worldPosition, Vec3 worldDirection, Vec3 origin)
    {
        if (worldDirection.SqrMagnitude < 1e-12)
            return new Float3(0f, 0f, 1f);

        // Project a unit tip relative to origin so the direction is in camera-local space.
        var tip = CameraProjection.ProjectToCameraLocal(worldPosition + worldDirection.Normalized, origin);
        var basePos = CameraProjection.ProjectToCameraLocal(worldPosition, origin);
        var d = tip - basePos;
        var mag = d.Magnitude;
        if (mag < 1e-8f)
            return new Float3(0f, 0f, 1f);
        return new Float3(d.X / mag, d.Y / mag, d.Z / mag);
    }

    private static Bodies.BodyRecord FindBody(SimWorld world, int id)
    {
        foreach (var b in world.Bodies)
        {
            if (b.Id == id)
                return b;
        }

        throw new InvalidOperationException($"Body id {id} not in world catalogue.");
    }
}
