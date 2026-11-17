// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Frames;
using Periapsis.Sim.Math;
using Periapsis.Sim.Physics;
using Periapsis.Sim.World;

namespace Periapsis.Sim.Presentation;

/// <summary>
/// Plan 607: a wheeled craft its crew left on EVA keeps the wheel physics of a controlled one (suspension, friction, slopes, brakes) while the person is near it,
/// instead of plan 586's flat slide. Beyond <see cref="LeftCraftFullPhysicsMetres"/> it falls back to that slide (it needs no contact solve out of sight), and
/// the two hand over to each other with no jump: the slide keeps the craft's height over the ground, the contact step starts from the craft's own state.
/// Defaults follow the original game, which simulates every loaded vessel's wheels.
/// </summary>
public sealed partial class DemoFreePlaySession
{
    /// <summary>A craft left by its crew is stepped with its wheels while the person (the primary vessel) is closer than this, m (the bubble's unpack range, owner 2026-10-24).</summary>
    public const double LeftCraftFullPhysicsMetres = VesselActivationRanges.OrbitUnpackMetres;

    /// <summary>The wheel physics ends only past this distance, m, so a craft at the edge does not change mode every step.</summary>
    public const double LeftCraftFullPhysicsExitMetres = LeftCraftFullPhysicsMetres + 20.0;

    /// <summary>A bubble step longer than this (s, time warp) is taken by the slide: the contact solver runs 2 ms substeps.</summary>
    private const double LeftCraftMaxStepSeconds = 0.25;

    private const double LeftCraftSubStepSeconds = 0.05;

    /// <summary>Plan 632: the levelled plane stands in for the paving of a craft left behind only where it lay within this of the surface its wheels were reported standing on (m).</summary>
    private const double LeftCraftPavingMatchMetres = 0.05;

    /// <summary>Plan 607: the contact state of a left-behind wheeled craft (by vessel index, remapped with the others).</summary>
    private sealed class LeftCraftBody
    {
        public bool Full = true;
        public IReadOnlyList<CraftAssemblyPart>? BuiltFrom;
        public ContactElement[] Elements = Array.Empty<ContactElement>();
        public ContactElementState[] States = Array.Empty<ContactElementState>();
        public Vec3[]? Hull;
        public ContactElementState[]? HullStates;
        /// <summary>Plan 1742: per hull point, the element that owns it (see <c>DemoFreePlaySession.WheelOwners</c>), so a wheel's tyre body is gated by its wheel.</summary>
        public int[]? HullOwners;
        public double Inertia = 1.0;
        public Vec3 AngularVelocity;
        public readonly Dictionary<string, Vec3> Axes = new(StringComparer.Ordinal);

        /// <summary>Plan 632: the wheel parts the elements were built from, and each wheel's drawn state (compression, spin, steering), in element order.</summary>
        public IReadOnlyList<CraftAssemblyPart> WheelParts = Array.Empty<CraftAssemblyPart>();
        public WheelState[] Wheels = Array.Empty<WheelState>();

        /// <summary>Plan 632 (diagnostics): how many times the contact elements were built (the first build and each replacement of the part list), and the mass of the last one.</summary>
        public ContactSurfaceHit?[]? SiteHits;
        public bool? AssumePaving;
        public string? Diagnostic;
        public ContactSurfaceHit? Roof;
        public int Rebuilds;
        public double LastBuildMass;
    }

    /// <summary>Plan 632 (tests, harness): the left craft's angular velocity (rad/s, vessel frame) and how many of its hull points touch the ground.</summary>
    public (Vec3 Angular, int HullInContact) LeftCraftMotion(int index)
    {
        if (!_leftBodies.TryGetValue(index, out var b))
            return (Vec3.Zero, 0);
        var hull = 0;
        if (b.HullStates is { } hs)
            foreach (var h in hs)
                if (h.InContact)
                    hull++;
        return (b.AngularVelocity, hull);
    }

    /// <summary>Plan 632 (harness): what the ground under left craft <paramref name="index"/> was taken from when control left it.</summary>
    public string? LeftCraftGroundNote(int index) => _leftBodies.TryGetValue(index, out var b) ? b.Diagnostic : null;

    /// <summary>Plan 632 (tests, harness): how often left craft <paramref name="index"/>'s contact elements were built and the mass the last build used (0, 0 when it has no wheel body).</summary>
    public (int Builds, double LastMassKg) LeftCraftBuildInfo(int index) =>
        _leftBodies.TryGetValue(index, out var b) ? (b.Rebuilds, b.LastBuildMass) : (0, 0.0);

    private readonly Dictionary<int, LeftCraftBody> _leftBodies = new();

    /// <summary>
    /// Plan 632: the wheel state the head draws for a vessel that is not the controlled one, by part instance id: what the wheels showed when control left (so the wheels
    /// of a craft left parked or rolling stay as compressed as they were, not at the model's rest pose, which lifted them by the suspension's compression), kept up to date
    /// while a left craft is on its wheels. Dropped when the vessel is controlled again.
    /// </summary>
    private readonly Dictionary<int, IReadOnlyDictionary<string, WheelState>> _leftWheelSnapshots = new();

    /// <summary>Plan 632: the drawn wheel state of non-controlled vessel <paramref name="index"/>, or null (nothing known: the wheels are drawn at the model's rest pose).</summary>
    internal IReadOnlyDictionary<string, WheelState>? LeftWheelSnapshot(int index) =>
        _leftWheelSnapshots.Count > 0 && _leftWheelSnapshots.TryGetValue(index, out var snapshot) ? snapshot : null;

    /// <summary>Plan 632: the controlled craft's wheels as drawn, kept for the craft it is about to stop being.</summary>
    private void NoteOutgoingWheelStates(int outgoing)
    {
        _leftWheelSnapshots.Remove(outgoing);
        if (_wheelParts is not { Count: > 0 } parts || _wheelStates is not { } states || states.Length != parts.Count)
            return;
        var byId = new Dictionary<string, WheelState>(parts.Count, StringComparer.Ordinal);
        for (var i = 0; i < parts.Count; i++)
            byId[parts[i].PartInstanceId] = states[i];
        _leftWheelSnapshots[outgoing] = byId;
    }

    /// <summary>Plan 632: a wheel's state advanced one substep: the compression the contact solver has, the spin following the ground while in contact and coasting down in the air (the controlled vessel's rule).</summary>
    private void AdvanceLeftWheels(LeftCraftBody left, GroundContactState state, double dt)
    {
        if (left.Wheels.Length != left.Elements.Length)
            return;
        var velocityVessel = state.Attitude.Inverse.Rotate(state.Velocity);
        for (var i = 0; i < left.Elements.Length; i++)
        {
            var e = left.Elements[i];
            var spin = left.Wheels[i].SpinAngleRadians;
            var rate = left.Wheels[i].SpinRateRadiansPerSecond;
            if (e.Kind != Data.Parts.WheelKind.Leg && e.RadiusMetres > 0)
            {
                var wheelVelocity = velocityVessel + Vec3.Cross(state.AngularVelocity, e.AnchorVesselFrame);
                var groundRate = SpinSignOf(left.WheelParts, i, e) * Vec3.Dot(wheelVelocity, e.ForwardVesselFrame) / e.RadiusMetres;
                rate = Periapsis.Sim.Physics.WheelSpin.Advance(rate, groundRate, left.States[i].InContact, dt);
                spin += rate * dt;
            }
            left.Wheels[i] = new WheelState(left.States[i].CompressionMetres, spin, left.Wheels[i].SteeringAngleRadians, rate);
        }
    }

    private void NoteLeftWheelSnapshot(int index, LeftCraftBody left)
    {
        if (left.Wheels.Length == 0 || left.Wheels.Length != left.WheelParts.Count)
            return;
        var byId = new Dictionary<string, WheelState>(left.Wheels.Length, StringComparer.Ordinal);
        for (var i = 0; i < left.Wheels.Length; i++)
            byId[left.WheelParts[i].PartInstanceId] = left.Wheels[i];
        _leftWheelSnapshots[index] = byId;
    }

    /// <summary>The height (m) of a left craft's centre over the surface when its wheel physics ended, so the slide and the hold keep it where it stood.</summary>
    private readonly Dictionary<int, double> _leftHeight = new();

    /// <summary>Plan 607 (tests, heads): vessel <paramref name="index"/> is a left craft stepped with its wheel physics right now.</summary>
    public bool IsLeftCraftOnWheels(int index) => _leftBodies.TryGetValue(index, out var b) && b.Full && _rolling.Contains(index);

    /// <summary>Plan 607 (tests): the contact readout of left craft <paramref name="index"/>'s wheels (compression, load), empty when it is not on wheel physics.</summary>
    public IReadOnlyList<ContactReadout> LeftCraftContacts(int index)
    {
        if (!_leftBodies.TryGetValue(index, out var b) || b.Elements.Length != b.States.Length)
            return Array.Empty<ContactReadout>();
        var list = new ContactReadout[b.Elements.Length];
        for (var i = 0; i < list.Length; i++)
        {
            var e = b.Elements[i];
            var s = b.States[i];
            list[i] = new ContactReadout(e.PartId, e.Kind, s.InContact, s.CompressionMetres, e.TravelMetres, s.LoadNewtons, s.SlipSpeedMetresPerSecond,
                s.NormalGroundFrame, s.BottomedOut, e.AxisVesselFrame, e.AnchorVesselFrame, e.RadiusMetres, "terrain");
        }
        return list;
    }

    private void RemapLeftCrafts(Func<int, int> remap)
    {
        if (_leftBodies.Count > 0)
        {
            var moved = _leftBodies.ToDictionary(kv => remap(kv.Key), kv => kv.Value);
            _leftBodies.Clear();
            foreach (var kv in moved)
                _leftBodies[kv.Key] = kv.Value;
        }
        if (_leftWheelSnapshots.Count > 0)
        {
            var moved = _leftWheelSnapshots.ToDictionary(kv => remap(kv.Key), kv => kv.Value);
            _leftWheelSnapshots.Clear();
            foreach (var kv in moved)
                _leftWheelSnapshots[kv.Key] = kv.Value;
        }
        if (_leftHeight.Count > 0)
        {
            var moved = _leftHeight.ToDictionary(kv => remap(kv.Key), kv => kv.Value);
            _leftHeight.Clear();
            foreach (var kv in moved)
                _leftHeight[kv.Key] = kv.Value;
        }
    }

    /// <summary>Whether the craft has a wheel (not only legs) that gives ground contact: a rover, a plane on its gear. Legged landers stay held where they stand.</summary>
    private bool HasWheelsForContact(WorldVessel entry)
    {
        if (_wheelsByPartName is not { Count: > 0 } || entry.AssemblyParts is not { Count: > 0 } parts)
            return false;
        foreach (var wheel in SelectWheelParts(parts, _wheelsByPartName, entry.DeployStates, entry.BrokenParts))
            if (_wheelsByPartName[wheel.PartName].Kind != Data.Parts.WheelKind.Leg)
                return true;
        return false;
    }

    /// <summary>
    /// Plan 607: the outgoing primary (still the controlled vessel's state) becomes a left craft on wheels: its contact state and spin are handed on as they are.
    /// Call after the indices were remapped, with <paramref name="outgoing"/> its new index.
    /// </summary>
    private void BeginLeftCraft(int outgoing)
    {
        var body = new LeftCraftBody
        {
            States = _contactStates?.ToArray() ?? Array.Empty<ContactElementState>(),
            HullStates = _hullStates?.ToArray(),
            AngularVelocity = _attitude?.AngularVelocity ?? Vec3.Zero,
        };
        // Plan 632: the surfaces the head found under its wheels (and any roof) a moment ago, while it was the controlled vessel.
        if (_siteSurfaceHits is { } siteHits && UniversalTime - _siteSurfaceHitsUt <= SiteSurfaceHitMaxAgeSeconds)
            body.SiteHits = (ContactSurfaceHit?[])siteHits.Clone();
        if (TryCurrentRoofPlane(out var roofPlane))
            body.Roof = roofPlane;
        // Beyond those planes the fallback ground is what the controlled vessel's was: the levelled plane (paving) only where it matched what the wheels were standing on
        // (or where nothing was reporting and the site's paving was assumed), else the terrain.
        if (TryPrimaryPhys(out var controlled, out var controlledBody) && ElevationSampler is not null)
        {
            var inSite = InsideLevelledSite(controlled, controlledBody);
            if (body.SiteHits?.FirstOrDefault(h => h is not null) is { } sample)
            {
                var (hitLat, hitLon, _) = BodyFixedFrame.ToElevationSpherical(sample.PointBodyFixed);
                var levelled = SurfaceQuery.GroundRadius(controlledBody, ElevationSampler, hitLat, hitLon);
                var terrainRadius = SurfaceQuery.ContactRadius(controlledBody, ElevationSampler, hitLat, hitLon);
                body.AssumePaving = inSite && System.Math.Abs(levelled - sample.PointBodyFixed.Magnitude) <= LeftCraftPavingMatchMetres;
                body.Diagnostic = $"in site {inSite}, hit {sample.Source} at {sample.PointBodyFixed.Magnitude - terrainRadius:F3} m above the terrain, levelled plane {levelled - terrainRadius:F3} m above it, assume paving {body.AssumePaving}";
            }
            else
            {
                body.AssumePaving = inSite && !SiteReportCurrent();
                body.Diagnostic = $"in site {inSite}, no wheel hits (report current {SiteReportCurrent()}), assume paving {body.AssumePaving}";
            }
        }
        _leftBodies[outgoing] = body;
        _leftHeight.Remove(outgoing);
    }

    /// <summary>Whether left craft <paramref name="index"/> is stepped with its wheels this step, and the mode it hands over from or to (height kept for the slide).</summary>
    private bool UseLeftCraftContact(int index, Periapsis.Sim.Physics.PhysicsState phys, BodyRecord body, double deltaTime, out LeftCraftBody left)
    {
        if (!_leftBodies.TryGetValue(index, out left!))
            return false;
        var near = false;
        if (TryPrimaryPhys(out var primary, out _) && deltaTime <= LeftCraftMaxStepSeconds)
        {
            var distance = (phys.Position - primary.Position).Magnitude;
            near = distance < (left.Full ? LeftCraftFullPhysicsExitMetres : LeftCraftFullPhysicsMetres);
        }
        if (left.Full && !near)
            NoteLeftHeight(index, phys, body); // hand over to the slide: it keeps the centre at the height it has now
        else if (!left.Full && near)
        {
            // Hand over to the wheels from a craft seated on the ground by the slide: the contact solver starts from its pose with fresh anchors.
            left.States = new ContactElementState[left.Elements.Length];
            left.HullStates = left.Hull is { } h ? new ContactElementState[h.Length] : null;
            left.AngularVelocity = Vec3.Zero;
        }
        left.Full = near;
        return near;
    }

    private void NoteLeftHeight(int index, Periapsis.Sim.Physics.PhysicsState phys, BodyRecord body)
    {
        if (SurfaceRadiusUnder(phys.Position, body, phys.UniversalTime) is double surface)
            _leftHeight[index] = phys.Position.Magnitude - surface;
    }

    private void EnsureLeftCraftContact(int index, LeftCraftBody left, WorldVessel entry, double mass)
    {
        var parts = entry.AssemblyParts ?? Array.Empty<CraftAssemblyPart>();
        if (ReferenceEquals(left.BuiltFrom, parts))
            return;
        left.BuiltFrom = parts;
        left.Rebuilds++;
        left.LastBuildMass = mass;
        var com = CraftAssembly.ComputeCom(parts);
        var inertia = MomentOfInertia.Compute(parts, com, _partExtentsByPartName);
        left.Inertia = inertia > 0 ? inertia : 1.0;
        var wheelParts = SelectWheelParts(parts, _wheelsByPartName, entry.DeployStates, entry.BrokenParts);
        left.Elements = wheelParts.Count > 0
            ? BuildContactElements(wheelParts, com, mass, left.Axes, null, out _)
            : Array.Empty<ContactElement>();
        if (left.States.Length != left.Elements.Length)
            left.States = new ContactElementState[left.Elements.Length];
        // Plan 632: each wheel carries on from what was drawn when control left (compression, spin), found by part id.
        left.WheelParts = wheelParts;
        left.Wheels = new WheelState[left.Elements.Length];
        var drawn = LeftWheelSnapshot(index);
        for (var i = 0; i < left.Wheels.Length; i++)
        {
            left.Wheels[i] = drawn is not null && drawn.TryGetValue(wheelParts[i].PartInstanceId, out var known) ? known : default;
            left.Wheels[i] = left.Wheels[i] with { CompressionMetres = left.States[i].CompressionMetres };
        }

        Vec3[]? points = null;
        if (_partExtentsByPartName is { Count: > 0 })
        {
            var excluded = new HashSet<string>(StringComparer.Ordinal);
            if (_launchClampPartNames is not null)
                excluded.UnionWith(_launchClampPartNames);
            foreach (var part in parts)
                if (part.PartName is not null && _wheelsByPartName is not null && _wheelsByPartName.ContainsKey(part.PartName))
                    excluded.Add(part.PartName);
            var list = new SupportPointCache(parts, _partExtentsByPartName, excluded, _partHullPoints).Points(com);
            if (list.Count > 0)
                points = list.ToArray();
        }
        // Plan 1742: a left craft's wheels get their tyre bodies too (the rim points of a broken wheel, or of one whose suspension is out), as the controlled craft's.
        var tyreIds = TyreBodyPoints(entry, parts, com, ref points, out var tyreBroken);
        left.Hull = points;
        left.HullOwners = tyreIds is null || points is null ? null : WheelOwners(tyreIds, tyreBroken, left.Elements);
        if (points is null)
            left.HullStates = null;
        else if (left.HullStates is null || left.HullStates.Length != points.Length)
            left.HullStates = new ContactElementState[points.Length];
    }

    /// <summary>Plan 632: the per-wheel site planes the craft carried when control left it (the controlled vessel's own composition, <see cref="SiteSurfaceProbes"/>), or null.</summary>
    private IGroundProbe?[]? LeftSiteProbes(LeftCraftBody left, IGroundProbe baseProbe)
    {
        var count = left.Elements.Length;
        if (left.SiteHits is { } hits && hits.Length == count)
        {
            var probes = new IGroundProbe?[count];
            var any = false;
            for (var i = 0; i < count; i++)
            {
                if (hits[i] is not { } h)
                    continue;
                probes[i] = new PreferredGroundProbe(new BoundedPlaneGroundProbe(h.PointBodyFixed, h.NormalBodyFixed, SiteSurfacePatchRadiusMetres), baseProbe, SiteSurfaceBelowTerrainToleranceMetres);
                any = true;
            }
            return any ? probes : null;
        }
        if (left.Roof is { } roof)
        {
            var probes = new IGroundProbe?[count];
            for (var i = 0; i < count; i++)
                probes[i] = new PreferredGroundProbe(new BoundedPlaneGroundProbe(roof.PointBodyFixed, roof.NormalBodyFixed, SiteSurfacePatchRadiusMetres), baseProbe, SiteSurfaceBelowTerrainToleranceMetres);
            return probes;
        }
        return null;
    }

    /// <summary>One bubble step of a left craft on its wheels: the controlled vessel's contact solve (suspension, friction, brakes if its latch was set), no driver input.</summary>
    private Periapsis.Sim.Physics.PhysicsState StepLeftCraftContact(int index, LeftCraftBody left, Periapsis.Sim.Physics.PhysicsState phys, BodyRecord body, double deltaTime)
    {
        var entry = World.Vessels[index];
        EnsureLeftCraftContact(index, left, entry, phys.Mass > 0 ? phys.Mass : 1.0);
        var attitude = entry.Attitude ?? Quat.Identity;
        var command = new DriveCommand(0, 0, _craftSwitches.TryGetValue(index, out var sw) && sw.Brake);
        // Plan 632: the ground the craft stood on while controlled stays its ground. The head's probe reports (the paving under each wheel) were about the controlled vessel
        // and age out a quarter of a second after control leaves; the craft's own site decides the fallback (the levelled plane inside a site) from the first step, and the wheel hits
        // it was standing on carry on as planes under it, so the ground does not step by the difference between the drawn terrain and the paving when the report expires.
        var probe = ContactProbe(body, assumePavingOverride: left.AssumePaving ?? InsideLevelledSite(phys, body));
        var siteProbes = LeftSiteProbes(left, probe);
        var mass = phys.Mass > 0 ? phys.Mass : 1.0;
        var remaining = deltaTime;
        while (remaining > 1e-9)
        {
            var dt = System.Math.Min(remaining, LeftCraftSubStepSeconds);
            remaining -= dt;
            var ut0 = phys.UniversalTime;
            var ut1 = ut0 + dt;
            var theta0 = body.RotationAngleAt(ut0);
            var theta1 = body.RotationAngleAt(ut1);
            var posBf = BodyFixedFrame.FromInertial(phys.Position, theta0);
            var velBf = BodyFixedFrame.FromInertial(phys.Velocity - BodyFixedFrame.SurfaceVelocity(phys.Position, body.RotationPeriod), theta0);
            var attBf = (Quat.FromAxisAngle(Vec3.UnitZ, -theta0) * attitude).Normalized;
            var r2 = posBf.SqrMagnitude;
            var gravityAccel = body.Mu / r2;
            var gravity = -posBf.Normalized * gravityAccel;
            if (body.RotationPeriod is double period && period > 0)
            {
                var spin = 2.0 * System.Math.PI / period;
                gravity += new Vec3(posBf.X, posBf.Y, 0) * (spin * spin);
            }

            var (next, _) = GroundContactDynamics.Step(
                new GroundContactState(posBf, velBf, attBf, left.AngularVelocity), mass, left.Inertia, gravity, left.Elements, left.States, probe, command, dt,
                default, siteProbes, left.Hull, left.HullStates, probe, null, gravityAccel, null, left.HullOwners);
            var position = BodyFixedFrame.ToInertial(next.Position, theta1);
            attitude = (Quat.FromAxisAngle(Vec3.UnitZ, theta1) * next.Attitude).Normalized;
            left.AngularVelocity = next.AngularVelocity;
            AdvanceLeftWheels(left, next, dt);
            phys = phys with
            {
                Position = position,
                Velocity = BodyFixedFrame.ToInertial(next.Velocity, theta1) + BodyFixedFrame.SurfaceVelocity(position, body.RotationPeriod),
                UniversalTime = ut1,
            };
        }
        World.SetAttitude(index, attitude);
        NoteLeftWheelSnapshot(index, left);
        return phys;
    }

    /// <summary>
    /// Plan 607: a left craft that was held (the person went far, plan 586's hold) while the person comes back within range wakes with its wheels, from its
    /// held pose and at rest on the ground. Returns whether it did.
    /// </summary>
    private bool TryResumeLeftCraft(int index, BodyRecord body, Vec3 primaryPosition)
    {
        var entry = World.Vessels[index];
        if (entry.Kind != VesselKind.Craft || !_craftSwitches.ContainsKey(index) || _rolling.Contains(index) || !HasWheelsForContact(entry))
            return false;
        // Plan 803: a craft held where it floats has no ground for its wheels: waking it onto the contact solve dropped the sea-level plane under it and shoved it up out of the water.
        if (IsSplashedVessel(index))
            return false;
        var ut = UniversalTime;
        var (position, attitude) = HeldPieceAt(index, body, ut);
        if ((position - primaryPosition).Magnitude >= LeftCraftFullPhysicsMetres)
            return false;
        World.SetLandedBodyFixed(index, null);
        _heldAttitudeBodyFixed.Remove(index);
        World.SetAttitude(index, attitude);
        var mass = entry.Inventory?.TotalMassKg ?? 1.0;
        _unpacked[index] = new Periapsis.Sim.Physics.PhysicsState(body.Id, position, BodyFixedFrame.SurfaceVelocity(position, body.RotationPeriod), ut, mass > 0 ? mass : 1.0);
        _rolling.Add(index);
        _leftBodies[index] = new LeftCraftBody();
        return true;
    }
}
