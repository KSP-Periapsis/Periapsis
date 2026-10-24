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

    /// <summary>Plan 607: the contact state of a left-behind wheeled craft (by vessel index, remapped with the others).</summary>
    private sealed class LeftCraftBody
    {
        public bool Full = true;
        public IReadOnlyList<CraftAssemblyPart>? BuiltFrom;
        public ContactElement[] Elements = Array.Empty<ContactElement>();
        public ContactElementState[] States = Array.Empty<ContactElementState>();
        public Vec3[]? Hull;
        public ContactElementState[]? HullStates;
        public double Inertia = 1.0;
        public Vec3 AngularVelocity;
        public readonly Dictionary<string, Vec3> Axes = new(StringComparer.Ordinal);
    }

    private readonly Dictionary<int, LeftCraftBody> _leftBodies = new();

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

    private void EnsureLeftCraftContact(LeftCraftBody left, WorldVessel entry, double mass)
    {
        var parts = entry.AssemblyParts ?? Array.Empty<CraftAssemblyPart>();
        if (ReferenceEquals(left.BuiltFrom, parts))
            return;
        left.BuiltFrom = parts;
        var com = CraftAssembly.ComputeCom(parts);
        var inertia = MomentOfInertia.Compute(parts, com, _partExtentsByPartName);
        left.Inertia = inertia > 0 ? inertia : 1.0;
        var wheelParts = SelectWheelParts(parts, _wheelsByPartName, entry.DeployStates, entry.BrokenParts);
        left.Elements = wheelParts.Count > 0
            ? BuildContactElements(wheelParts, com, mass, left.Axes, out _)
            : Array.Empty<ContactElement>();
        if (left.States.Length != left.Elements.Length)
            left.States = new ContactElementState[left.Elements.Length];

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
        left.Hull = points;
        if (points is null)
            left.HullStates = null;
        else if (left.HullStates is null || left.HullStates.Length != points.Length)
            left.HullStates = new ContactElementState[points.Length];
    }

    /// <summary>One bubble step of a left craft on its wheels: the controlled vessel's contact solve (suspension, friction, brakes if its latch was set), no driver input.</summary>
    private Periapsis.Sim.Physics.PhysicsState StepLeftCraftContact(int index, LeftCraftBody left, Periapsis.Sim.Physics.PhysicsState phys, BodyRecord body, double deltaTime)
    {
        var entry = World.Vessels[index];
        EnsureLeftCraftContact(left, entry, phys.Mass > 0 ? phys.Mass : 1.0);
        var attitude = entry.Attitude ?? Quat.Identity;
        var command = new DriveCommand(0, 0, _craftSwitches.TryGetValue(index, out var sw) && sw.Brake);
        var probe = ContactProbe(body);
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
                default, null, left.Hull, left.HullStates, probe, null, gravityAccel);
            var position = BodyFixedFrame.ToInertial(next.Position, theta1);
            attitude = (Quat.FromAxisAngle(Vec3.UnitZ, theta1) * next.Attitude).Normalized;
            left.AngularVelocity = next.AngularVelocity;
            phys = phys with
            {
                Position = position,
                Velocity = BodyFixedFrame.ToInertial(next.Velocity, theta1) + BodyFixedFrame.SurfaceVelocity(position, body.RotationPeriod),
                UniversalTime = ut1,
            };
        }
        World.SetAttitude(index, attitude);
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
