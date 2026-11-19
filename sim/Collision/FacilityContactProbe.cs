// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Craft;
using Periapsis.Sim.Frames;
using Periapsis.Sim.Math;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Presentation;

namespace Periapsis.Sim.Collision;

/// <summary>What one probe measurement found, before it is reported to the session.</summary>
public sealed class FacilityProbeResult
{
    /// <summary>Why the measurement stopped before finding anything, or null when it ran through. A skip reports nothing.</summary>
    public string? SkipReason { get; init; }

    /// <summary>The site surface under each contact element (null entry: measured, nothing there); null when there are no elements.</summary>
    public IReadOnlyList<ContactSurfaceHit?>? SiteHits { get; init; }

    /// <summary>The highest roof a wheel or leg stands on, or null.</summary>
    public ContactSurfaceHit? RoofPlane { get; init; }

    /// <summary>The surface under each hull point; null when there are no hull points.</summary>
    public IReadOnlyList<ContactSurfaceHit?>? HullHits { get; init; }

    /// <summary>The swept-sphere contacts against structures.</summary>
    public IReadOnlyList<ObstacleContact> Contacts { get; init; } = Array.Empty<ObstacleContact>();

    /// <summary>The body-fixed radius of the surface under the lowest sphere (a structure that is not ground or a roof), or null.</summary>
    public double? SupportRadius { get; init; }

    /// <summary>What the support cast found, as text (diagnostic).</summary>
    public string Support { get; init; } = "";

    /// <summary>The collider the sweep struck, or null when it swept clear (diagnostic).</summary>
    public string? SweepHit { get; init; }

    /// <summary>The facility names touched this measurement, in build order.</summary>
    public IReadOnlyList<string> TouchedFacilities { get; init; } = Array.Empty<string>();

    /// <summary>Plan 542: a person on foot or on a ladder was measured: only the touched facility is reported (a person has no wheels, hull or support to hold).</summary>
    public bool PersonOnly { get; init; }

    /// <summary>Wall time of the wheel and hull ray queries, milliseconds.</summary>
    public double RaycastMilliseconds { get; init; }
}

/// <summary>
/// The facility contact probe on the engine-free collision world (plan 263): the Unity head's per-frame swept check (plans 044, 069,
/// 099, 115, 149, 213) moved here, with the same tunables, the same order and the same guards, with only the cast primitive
/// replaced. One measurement does, in order: the wheel and leg surface rays (with a lead ray), the hull points' down rays, the
/// swept collision spheres from the last clear pose, the support cast under the lowest sphere, and the touched-facility list.
/// </summary>
/// <remarks>
/// <para>The world is body-fixed, so the display-frame conversions the Unity probe does (floating origin, view mode, collider
/// anchor) do not exist here. The guards that exist only because a head poses its colliders (world scale, "site not posed for this
/// clock yet") do not either: the world is never posed.</para>
/// <para>Call <see cref="Measure"/> after the session's step, then <see cref="Report"/> (or <see cref="MeasureAndReport"/>). A shadow
/// run can measure without reporting: the probe's own state (last clear pose) advances either way.</para>
/// </remarks>
public sealed class FacilityContactProbe
{
    /// <summary>Extra radius added to each sphere for skin-width tolerance (metres).</summary>
    public double SkinWidthMetres { get; set; } = 0.05;

    /// <summary>Plan 737: refine a bounding-sphere sweep hit by sweeping the part's own box surface (on); off gives the bounding spheres alone, for tests that compare the two.</summary>
    public bool NarrowPhase { get; set; } = true;

    /// <summary>How far below the lowest sphere centre the support cast extends (metres).</summary>
    public double SupportCastExtraMetres { get; set; } = 5.0;

    /// <summary>Radius of the support-query cast sphere (metres). Small to avoid catching walls.</summary>
    public double SupportCastRadiusMetres { get; set; } = 0.5;

    /// <summary>Minimum dot(hitNormal, localUp) for a support or ray hit to count: rejects vertical faces.</summary>
    public double SupportMinNormalDotUp { get; set; } = 0.5;

    /// <summary>If the vessel moves more than this between clear frames, the last-clear pose is re-seeded (metres).</summary>
    public double TeleportThresholdMetres { get; set; } = 50.0;

    /// <summary>A hull point or the lowest sphere counts as touching a facility surface within this distance of it (metres).</summary>
    public double TouchToleranceMetres { get; set; } = 0.25;

    /// <summary>How far above each element's anchor its surface ray starts (metres), so an anchor already below a slab top still sees it.</summary>
    public double ContactRayLiftMetres { get; set; } = 1.0;

    /// <summary>Extra length past travel + radius for each element's surface ray (metres).</summary>
    public double ContactRayMarginMetres { get; set; } = 0.5;

    /// <summary>How far below each hull point its downward surface ray reaches past the lift (metres).</summary>
    public double HullRayReachMetres { get; set; } = 3.0;

    /// <summary>
    /// Plan 734: a hull point's surface ray starts <see cref="ContactRayLiftMetres"/> above it, so a hit higher than this above the point is in the lift, not under the point
    /// (a hit within it is a point resting on the surface).
    /// </summary>
    public double OverheadMinAboveMetres { get; set; } = 0.02;

    /// <summary>Plan 734: the upward check for an overhang looks this far past the surface found above the point (metres), so a thin sheet's own underside counts.</summary>
    public double OverheadToleranceMetres { get; set; } = 0.05;

    private readonly FacilityCollisionWorld _world;
    private readonly HashSet<int> _roofShapes = new();
    private readonly List<(int Roster, string Name)> _touched = new();
    private Vec3? _lastClearBodyFixed;
    private Quat? _lastClearAttitude;

    public FacilityContactProbe(FacilityCollisionWorld world) => _world = world;

    /// <summary>The world the probe measures against.</summary>
    public FacilityCollisionWorld World => _world;

    /// <summary>Why the last measurement stopped before reporting, or null when it ran through.</summary>
    public string? LastSkipReason { get; private set; }

    /// <summary>The last support cast, as text.</summary>
    public string LastSupport { get; private set; } = "";

    /// <summary>The collider the last sweep struck, or null.</summary>
    public string? LastSweepHit { get; private set; }

    /// <summary>Forgets the last clear pose (after a respawn or scene change).</summary>
    public void Reset()
    {
        _lastClearBodyFixed = null;
        _lastClearAttitude = null;
        _roofShapes.Clear();
    }

    /// <summary>Measures and reports to the session, in the order the Unity probe reports.</summary>
    /// <param name="frameDeltaSeconds">The frame time, which sets the lead ray's look-ahead (at least 0.02 s is used).</param>
    public FacilityProbeResult MeasureAndReport(DemoFreePlaySession session, double frameDeltaSeconds)
    {
        var result = Measure(session, frameDeltaSeconds);
        Report(session, result);
        return result;
    }

    /// <summary>Hands a measurement to the session: the same calls, in the same order, as the Unity probe. A skipped measurement reports nothing.</summary>
    public static void Report(DemoFreePlaySession session, FacilityProbeResult result)
    {
        if (result.SkipReason is not null)
            return;
        if (result.PersonOnly)
        {
            session.ReportFacilityTouch(result.TouchedFacilities);
            return;
        }
        if (result.SiteHits is not null)
        {
            session.ReportContactSurfaceHits(result.SiteHits);
            session.ReportRoofPlane(result.RoofPlane);
        }
        else
            session.ReportRoofPlane(null);
        if (result.HullHits is not null)
            session.ReportHullSurfaceHits(result.HullHits);
        session.ReportFacilityContacts(result.Contacts, collisionReady: true);
        session.ReportSupportingSurface(result.SupportRadius);
        session.ReportFacilityTouch(result.TouchedFacilities);
    }

    /// <summary>Measures the primary vessel against the world. Does not report; it only advances the probe's own last-clear pose.</summary>
    public FacilityProbeResult Measure(DemoFreePlaySession session, double frameDeltaSeconds)
    {
        if (session.PrimaryKind == Periapsis.Sim.World.VesselKind.Eva)
            return MeasurePerson(session);
        var lapM = Periapsis.Sim.Diagnostics.FrameProfiler.Mark();
        var spheres = session.GetFacilityCollisionSpheres(); // plan 068: wheels and legs use the contact probe
        Periapsis.Sim.Diagnostics.FrameProfiler.Lap("fp.get-spheres", ref lapM);
        if (spheres is null || spheres.Count == 0)
            return Skip("no spheres");
        if (!session.TryPrimaryPhys(out var phys, out var body))
            return Skip("no primary physics");

        var theta = body.RotationAngleAt(session.UniversalTime);
        // Plan 099: sphere offsets are rotated in the body-fixed frame, so the inertial attitude does not swing them about the spin axis.
        var attitude = (Quat.FromAxisAngle(Vec3.UnitZ, -theta) * session.EffectiveAttitude).Normalized;
        var current = BodyFixedFrame.FromInertial(phys.Position, theta);

        // Seed the last-clear pose on the first frame, and re-seed after a teleport.
        if (_lastClearBodyFixed is null)
        {
            _lastClearBodyFixed = current;
            _lastClearAttitude = attitude;
        }
        if ((current - _lastClearBodyFixed.Value).Magnitude > TeleportThresholdMetres)
        {
            _lastClearBodyFixed = current;
            _lastClearAttitude = attitude;
        }
        var lastClearPos = _lastClearBodyFixed.Value;
        var lastClearAtt = _lastClearAttitude!.Value;

        _touched.Clear();

        // Plan 115: the wheel rays go first, so the roofs they stand on are known before the sweep and the support cast treat them as ground.
        var stopwatch = System.Diagnostics.Stopwatch.StartNew();
        var lapF = Periapsis.Sim.Diagnostics.FrameProfiler.Mark();
        var (siteHits, roofPlane) = QueryContactSurfaces(session, phys, body, frameDeltaSeconds);
        Periapsis.Sim.Diagnostics.FrameProfiler.Lap("fp.contact-rays", ref lapF);
        // Plan 149: then the hull points' own rays, which add the roofs they stand on to the same set.
        var hullHits = QueryHullSurfaces(session, phys, body);
        var rayMs = stopwatch.Elapsed.TotalMilliseconds;
        Periapsis.Sim.Diagnostics.FrameProfiler.Lap("fp.hull-rays", ref lapF);

        string? sweepHit = null;
        var contacts = new List<ObstacleContact>();
        var allClear = true;
        double? floor = null; // plan 737: asked of the session only when a narrow phase needs it (the ground height read is not free)
        var floorKnown = false;
        foreach (var sphere in spheres)
        {
            // CentreBodyMetres is ASSEMBLY frame despite its name: convert before the attitude, as every sim reader does (plan 089).
            var assembly = CraftAssembly.AssemblyToBodyPosition(sphere.CentreBodyMetres);
            var currentCentre = current + attitude.Rotate(assembly);
            var clearCentre = lastClearPos + lastClearAtt.Rotate(assembly);
            var radius = sphere.RadiusMetres + SkinWidthMetres;

            var delta = currentCentre - clearCentre;
            var sweepDistance = delta.Magnitude;
            if (sweepDistance < 1e-6)
                continue;
            var sweepDir = delta / sweepDistance;

            var castHit = _world.TrySphereCast(clearCentre, radius, sweepDir, sweepDistance, out var hit);
            var shape = castHit ? _world.Shapes[hit.ShapeIndex] : default!;
            var broad = castHit && !(shape.IsGround || _roofShapes.Contains(hit.ShapeIndex));
            var narrowable = NarrowPhase && sphere.Narrowable && sphere.PartInstanceId is not null;
            // Plan 737: the cast ignores a shape its sphere already overlaps at its start, which a bounding sphere does long before the part itself reaches a wall.
            // That shape is still a candidate for the narrow phase (not for the broad one: a craft already inside a bounding sphere's reach is not stopped by it).
            var overlapping = false;
            if (!broad && narrowable)
            {
                foreach (var index in _world.LastCastOverlapped)
                {
                    if (!(_world.Shapes[index].IsGround || _roofShapes.Contains(index)))
                    {
                        overlapping = true;
                        break;
                    }
                }
            }
            if (!broad && !overlapping)
                continue;

            var centreAtImpact = clearCentre + sweepDir * (castHit ? hit.Distance : 0);
            // Plan 737: the bounding sphere is only the broad phase. A part's own box surface, swept as small spheres, decides whether the part touches.
            if (narrowable && session.TryGetFacilitySweepSamples(sphere.PartInstanceId!, out var samples, out var sampleRadius))
            {
                if (!floorKnown)
                {
                    floor = session.FacilitySweepFloor();
                    floorKnown = true;
                }
                if (!NarrowSweep(samples, sampleRadius + SkinWidthMetres, lastClearPos, lastClearAtt, current, attitude, floor, out hit, out shape, out centreAtImpact, out currentCentre))
                    continue;
            }
            else if (!broad)
                continue;

            allClear = false;
            NoteTouch(shape);
            sweepHit = $"{shape.Name} (part {sphere.PartInstanceId})";

            // Depth the current pose sits past the impact pose, along the outward normal: positive when the craft has moved into the surface.
            var pushBack = Vec3.Dot(centreAtImpact - currentCentre, hit.Normal);
            if (pushBack < 0)
                pushBack = 0;
            contacts.Add(new ObstacleContact(
                PointBodyFixed: hit.Point,
                NormalBodyFixed: hit.Normal.Normalized,
                OverlapDepth: pushBack,
                PartInstanceId: sphere.PartInstanceId));
        }

        Periapsis.Sim.Diagnostics.FrameProfiler.Lap("fp.sweep", ref lapF);
        if (allClear)
        {
            _lastClearBodyFixed = current;
            _lastClearAttitude = attitude;
        }

        LastSweepHit = sweepHit;
        LastSkipReason = null;
        var support = QuerySupportSurface(session, spheres, attitude, out var supportText);
        LastSupport = supportText;
        Periapsis.Sim.Diagnostics.FrameProfiler.Lap("fp.support", ref lapF);

        return new FacilityProbeResult
        {
            SiteHits = siteHits,
            RoofPlane = roofPlane,
            HullHits = hullHits,
            Contacts = contacts,
            SupportRadius = support,
            Support = supportText,
            SweepHit = sweepHit,
            TouchedFacilities = _touched.OrderBy(t => t.Roster).Select(t => t.Name).ToList(),
            RaycastMilliseconds = rayMs,
        };
    }

    /// <summary>
    /// Plan 737: sweeps a part's box-surface sample spheres from the last clear pose to the current one and returns the earliest hit on a shape that is not
    /// ground or a roof the craft stands on. A sample whose sphere would reach lower than the ground margin of a landed craft is left out, as the broad
    /// phase trims its sphere. <paramref name="sampleCurrent"/> is the sample's centre in the current pose (what the hit's push-back is measured from).
    /// </summary>
    private bool NarrowSweep(Vec3[] samples, double radius, Vec3 lastClearPos, Quat lastClearAtt, Vec3 current, Quat attitude, double? floor,
        out CollisionHit best, out CollisionShape bestShape, out Vec3 centreAtImpact, out Vec3 sampleCurrent)
    {
        best = default;
        bestShape = default!;
        centreAtImpact = default;
        sampleCurrent = default;
        var found = false;
        var up = current.Normalized;
        foreach (var assembly in samples)
        {
            var body = CraftAssembly.AssemblyToBodyPosition(assembly);
            var cur = current + attitude.Rotate(body);
            if (floor is { } f && Vec3.Dot(attitude.Rotate(body), up) - radius < f)
                continue;
            var clear = lastClearPos + lastClearAtt.Rotate(body);
            var delta = cur - clear;
            var dist = delta.Magnitude;
            if (dist < 1e-6)
                continue;
            var dir = delta / dist;
            if (!_world.TrySphereCast(clear, radius, dir, found ? System.Math.Min(dist, best.Distance) : dist, out var hit))
                continue;
            var shape = _world.Shapes[hit.ShapeIndex];
            if (shape.IsGround || _roofShapes.Contains(hit.ShapeIndex))
                continue;
            found = true;
            best = hit;
            bestShape = shape;
            centreAtImpact = clear + dir * hit.Distance;
            sampleCurrent = cur;
        }
        return found;
    }

    /// <summary>How far above a person's centre the facility ray starts, and how far below it the ground may be and still count (metres): a person on a ladder is a few metres up.</summary>
    private const double PersonRayLiftMetres = 1.0, PersonRayReachMetres = 8.0;

    /// <summary>
    /// Plan 542: a person standing or holding a ladder is inside a facility when the ground or slab straight below them belongs to one (the
    /// space-centre mini-biomes apply to anything on the ground inside them, as the original's do). A person in the air or the water measures nothing.
    /// </summary>
    private FacilityProbeResult MeasurePerson(DemoFreePlaySession session)
    {
        if (!session.EvaOnGround && !session.EvaHeld)
            return Skip("person not on the ground");
        if (!session.TryPrimaryPhys(out var phys, out var body))
            return Skip("no primary physics");
        var pos = BodyFixedFrame.FromInertial(phys.Position, body.RotationAngleAt(session.UniversalTime));
        if (pos.Magnitude < 1e-9)
            return Skip("at the body centre");
        var up = pos.Normalized;
        _touched.Clear();
        LastSkipReason = null;
        if (_world.TryRaycast(pos + up * PersonRayLiftMetres, -up, PersonRayLiftMetres + PersonRayReachMetres, out var hit))
            NoteTouch(_world.Shapes[hit.ShapeIndex]);
        return new FacilityProbeResult
        {
            PersonOnly = true,
            TouchedFacilities = _touched.OrderBy(t => t.Roster).Select(t => t.Name).ToList(),
        };
    }

    private FacilityProbeResult Skip(string reason)
    {
        LastSkipReason = reason;
        return new FacilityProbeResult { SkipReason = reason };
    }

    private void NoteTouch(CollisionShape shape)
    {
        // Plan 443: a building with sub-structures reports the structure touched, not the whole building.
        if (shape.FacilityName is not null)
            _touched.Add((shape.FacilityRosterIndex, shape.StructureName ?? shape.FacilityName));
    }

    /// <summary>
    /// Plan 069: for each wheel or leg, cast along its suspension axis from its anchor and from a point one frame of ground travel ahead
    /// (the lead ray, so a step up is seen before the wheel reaches its face), against upward-facing surfaces only, and keep the nearer hit.
    /// A hit on a shape that is not ground is a roof (plan 115); the highest one is the roof plane.
    /// </summary>
    private (IReadOnlyList<ContactSurfaceHit?>? Hits, ContactSurfaceHit? Roof) QueryContactSurfaces(
        DemoFreePlaySession session, PhysicsState phys, Bodies.BodyRecord body, double frameDeltaSeconds)
    {
        _roofShapes.Clear();
        var elements = session.ContactReadouts;
        if (elements.Count == 0)
            return (null, null);

        var theta = body.RotationAngleAt(session.UniversalTime);
        var com = BodyFixedFrame.FromInertial(phys.Position, theta);
        var up = com.Normalized;
        var attitude = (Quat.FromAxisAngle(Vec3.UnitZ, -theta) * session.EffectiveAttitude).Normalized;
        var groundVelocity = BodyFixedFrame.FromInertial(
            phys.Velocity - BodyFixedFrame.SurfaceVelocity(phys.Position, body.RotationPeriod), theta);
        var lead = (groundVelocity - up * Vec3.Dot(groundVelocity, up)) * System.Math.Max(frameDeltaSeconds, 0.02);

        var hits = new ContactSurfaceHit?[elements.Count];
        ContactSurfaceHit? roofPlane = null;
        var roofRadius = double.MinValue;
        for (var i = 0; i < elements.Count; i++)
        {
            var e = elements[i];
            var anchor = com + attitude.Rotate(e.AnchorVesselFrame);
            var axis = attitude.Rotate(e.AxisVesselFrame).Normalized;
            var length = ContactRayLiftMetres + (e.TravelMetres + e.RadiusMetres) + ContactRayMarginMetres;

            CollisionHit? best = null;
            foreach (var origin in new[] { anchor, anchor + lead })
            {
                var from = origin - axis * ContactRayLiftMetres;
                if (_world.TryRaycast(from, axis, length, out var hit, SupportMinNormalDotUp)
                    && (best is null || hit.Distance < best.Value.Distance))
                    best = hit;
            }

            if (best is not { } b)
                continue;
            var shape = _world.Shapes[b.ShapeIndex];
            hits[i] = new ContactSurfaceHit(b.Point, b.Normal.Normalized, shape.Name);
            if (e.InContact)
                NoteTouch(shape);
            // Plan 115: a hit on a shape that is not ground is a roof. The highest one is the plane the session treats as ground for the
            // hull points and the rigid-rest gate.
            if (!shape.IsGround)
            {
                _roofShapes.Add(b.ShapeIndex);
                if (b.Point.Magnitude > roofRadius)
                {
                    roofRadius = b.Point.Magnitude;
                    roofPlane = hits[i];
                }
            }
        }
        return (hits, roofPlane);
    }

    /// <summary>
    /// Plan 149: for each hull point, cast straight down (body-fixed radial) from <see cref="ContactRayLiftMetres"/> above it and keep the
    /// nearest upward-facing hit, so a craft's belly resting on a building top is seen by the hull contact path. A hit on a shape that is not
    /// ground is a roof and joins the roof set. Plan 734: a surface found above the point that has an underside above the point too (a walkway's chord over a tall craft) is
    /// no ground for it. Null when there are no hull points or the vessel is at the body centre.
    /// </summary>
    private IReadOnlyList<ContactSurfaceHit?>? QueryHullSurfaces(DemoFreePlaySession session, PhysicsState phys, Bodies.BodyRecord body)
    {
        var points = session.HullPointsVesselFrame;
        if (points.Count == 0)
            return null;
        var theta = body.RotationAngleAt(session.UniversalTime);
        var com = BodyFixedFrame.FromInertial(phys.Position, theta);
        if (com.Magnitude < 1e-9)
            return null;
        var up = com.Normalized;
        var attitude = (Quat.FromAxisAngle(Vec3.UnitZ, -theta) * session.EffectiveAttitude).Normalized;
        var length = ContactRayLiftMetres + HullRayReachMetres;

        var hits = new ContactSurfaceHit?[points.Count];
        for (var i = 0; i < points.Count; i++)
        {
            // Plan 1809: an upright wheel's tyre body carries no load, so a surface under it is no surface for the craft (it would be a roof that the
            // whole craft then rests on, tipping the stock plane 8 degrees on its gear).
            if (!session.TyreBodyHullPointMayTouch(i, up, attitude))
            {
                hits[i] = null;
                continue;
            }
            var point = com + attitude.Rotate(points[i]);
            var from = point + up * ContactRayLiftMetres;
            if (!_world.TryRaycast(from, -up, length, out var hit, SupportMinNormalDotUp))
                continue;
            var shape = _world.Shapes[hit.ShapeIndex];
            // Plan 734: a surface the lift reached above the point is the top of something the point is under (a walkway's chord, a roof's rim) when the point has free space
            // below its underside; it is a roof the point has sunk into only when nothing faces down between the point and it. Under the overhang it is no ground.
            if (ContactRayLiftMetres - hit.Distance > OverheadMinAboveMetres
                && _world.TryRaycast(point, up, ContactRayLiftMetres - hit.Distance + OverheadToleranceMetres, out _, SupportMinNormalDotUp))
                continue;
            if (hit.Distance <= ContactRayLiftMetres + TouchToleranceMetres)
                NoteTouch(shape);
            var roof = !shape.IsGround;
            if (roof)
                _roofShapes.Add(hit.ShapeIndex);
            hits[i] = new ContactSurfaceHit(hit.Point, hit.Normal.Normalized, shape.Name, roof);
        }
        return hits;
    }

    /// <summary>
    /// Plan 044: a sphere cast straight down from the lowest collision sphere's centre. The structure it finds (not ground, not a roof a wheel
    /// stands on, facing up) is the supporting surface; its body-fixed radius is reported. Null: nothing, or a filtered hit.
    /// </summary>
    private double? QuerySupportSurface(
        DemoFreePlaySession session, IReadOnlyList<CollisionSphere> spheres, Quat attitude, out string text)
    {
        if (!session.TryPrimaryPhys(out var phys, out var body))
        {
            text = "null (path 1)";
            return null;
        }
        var theta = body.RotationAngleAt(session.UniversalTime);
        var pos = BodyFixedFrame.FromInertial(phys.Position, theta);
        if (pos.Magnitude < 1e-9)
        {
            text = "null (path 2)";
            return null;
        }
        var localUp = pos.Normalized;

        var lowestProjection = double.MaxValue;
        var lowestCentre = Vec3.Zero;
        var lowestRadius = 0.0;
        foreach (var sphere in spheres)
        {
            var centre = pos + attitude.Rotate(CraftAssembly.AssemblyToBodyPosition(sphere.CentreBodyMetres));
            var projection = Vec3.Dot(centre, localUp);
            if (projection < lowestProjection)
            {
                lowestProjection = projection;
                lowestCentre = centre;
                lowestRadius = sphere.RadiusMetres + SkinWidthMetres;
            }
        }

        var castDistance = lowestRadius + SupportCastExtraMetres;
        if (!_world.TrySphereCast(lowestCentre, SupportCastRadiusMetres, -localUp, castDistance, out var hit))
        {
            text = "none";
            return null;
        }

        var shape = _world.Shapes[hit.ShapeIndex];
        // Plan 213: the hit is touching when the cast sphere's surface is within the tolerance of the lowest sphere's.
        if (hit.Distance + SupportCastRadiusMetres <= lowestRadius + TouchToleranceMetres)
            NoteTouch(shape);
        if (shape.IsGround || _roofShapes.Contains(hit.ShapeIndex))
        {
            text = "null (path 3)";
            return null;
        }
        if (Vec3.Dot(hit.Normal, localUp) < SupportMinNormalDotUp)
        {
            text = "null (path 4)";
            return null;
        }
        var radius = hit.Point.Magnitude;
        text = $"{shape.Name} r={radius:F3}";
        return radius;
    }
}
