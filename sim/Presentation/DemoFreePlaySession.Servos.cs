// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using Periapsis.Data.Craft;
using Periapsis.Data.Parts;
using Periapsis.Data.Robotics;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Periapsis.Sim.Resources;
using Periapsis.Sim.Robotics;
using Periapsis.Sim.World;
using Txt = Periapsis.Data.Localization.OwnText;

namespace Periapsis.Sim.Presentation;

/// <summary>What a servo's window and the harness read (plan 432): the joint now, where it is going and what it is doing.</summary>
public readonly record struct ServoInfo(
    RoboticKind Kind,
    double Coordinate,
    double Target,
    double Speed,
    bool Moving,
    bool Locked,
    bool MotorOn,
    bool PowerCut,
    bool LoopLocked,
    double EcPerSecond,
    double Rate = 0.0,
    double LoadRatio = 0.0,
    bool Overloaded = false)
{
    /// <summary>The unit of the coordinate: degrees for a hinge or rotation servo, metres for a piston.</summary>
    public string Unit => Kind == RoboticKind.Piston ? "m" : "deg";
}

/// <summary>
/// Plan 432, robotics step 4: kinematic servos in flight. A hinge, piston or rotation servo moves its coordinate toward the target at the set speed while it is unlocked, its motor is on and its power is not cut, and the
/// parts on its moving side are posed with it: a new part list at the new poses replaces the old (the mass, centre of mass, inertia, colliders, drag cubes and the head's part nodes all read the list), and the vessel is
/// shifted so the fixed side stays where it was in the world. No reaction, no sag: the vessel stays one rigid body (robotics step 5 adds the joint dynamics). The coordinates and settings live on
/// <see cref="WorldVessel.ServoStates"/>, so they ride through a save, a split and a dock like every other per-part record.
/// </summary>
public sealed partial class DemoFreePlaySession
{
    /// <summary>Plan 432: engage the motor so the servo travels to its target. <c>[H]</c> names of all the servo actions are ours (roadmap section 5).</summary>
    public const string ActionServoMoveToTarget = "ServoMoveToTarget";

    /// <summary>Plan 432: lock or unlock the joint.</summary>
    public const string ActionServoToggleLock = "ServoToggleLock";

    /// <summary>Plan 432: switch the motor on or off.</summary>
    public const string ActionServoToggleMotor = "ServoToggleMotor";

    /// <summary>Plan 432: move the target one step up.</summary>
    public const string ActionServoIncrement = "ServoIncrement";

    /// <summary>Plan 432: move the target one step down.</summary>
    public const string ActionServoDecrement = "ServoDecrement";

    /// <summary>Plan 432: reverse the direction (the target is mirrored inside the travel).</summary>
    public const string ActionServoReverse = "ServoReverse";

    /// <summary>Plan 447: a joint turning or sliding faster than this (degrees or metres per second) is moving; slower is a joint settling under its load.</summary>
    private const double MovingRate = 1e-3;

    private IReadOnlyDictionary<string, RoboticJointGeometry>? _roboticGeometryByPartName;
    private ServoCatalogue? _servoCatalogue;
    private double _servoDrawRate;

    /// <summary>Plan 1495: a joint moved (or was driven at a speed) in the last servo step; one flag the physics-rate reading takes, no scan of the parts.</summary>
    private bool _servoMovedInStep;

    /// <summary>Plan 1495: a rotor spins (or is spinning up or down) as of the last rotor step.</summary>
    private bool _rotorSpinningInStep;

    /// <summary>Plan 1543: a deploy clip (antenna, panel, radiator, gear, bay) advanced in the last step.</summary>
    private bool _deployMovingInStep;
    private IReadOnlyList<CraftAssemblyPart>? _servoRigParts;
    private ServoRig _servoRig = ServoRig.Empty;
    private Dictionary<string, ServoPart>? _servoLookup;
    private IReadOnlyList<CraftAssemblyPart>? _servoLookupRoot;

    /// <summary>The joint geometry of the servo models, read from the install by the model data (<see cref="PartModelData"/>); null in a fixture without an install (no servo moves).</summary>
    public IReadOnlyDictionary<string, RoboticJointGeometry>? RoboticGeometryByPartName
    {
        get => _roboticGeometryByPartName;
        set
        {
            _roboticGeometryByPartName = value;
            _servoCatalogue = null;
        }
    }

    /// <summary>The servo part types that can be posed (empty without joint geometry).</summary>
    public ServoCatalogue ServoParts =>
        _servoCatalogue ??= _partCatalogueByName is null ? ServoCatalogue.Empty : new ServoCatalogue(_partCatalogueByName, _roboticGeometryByPartName);

    /// <summary>EC per second the moving servos drew over the last step (the electrical step adds it to the constant draw).</summary>
    public double LastServoDrawRate => _servoDrawRate;

    // ── Reading ───────────────────────────────────────────────────────────────────────

    private ServoRig RigFor(WorldVessel entry, IReadOnlyList<CraftAssemblyPart> parts)
    {
        if (_servoRigParts is not null && ReferenceEquals(PartListLineage.RootOf(_servoRigParts), PartListLineage.RootOf(parts)))
            return _servoRig;
        var posed = new Dictionary<string, double>(StringComparer.Ordinal);
        if (entry.ServoStates is { } states)
        {
            foreach (var kv in states)
                posed[kv.Key] = kv.Value.PosedCoordinate;
        }
        _servoRig = ServoRig.Build(parts, ServoParts, posed);
        _servoRigParts = parts;
        return _servoRig;
    }

    private Dictionary<string, ServoPart> LookupFor(IReadOnlyList<CraftAssemblyPart> parts)
    {
        var root = PartListLineage.RootOf(parts);
        if (_servoLookup is not null && ReferenceEquals(_servoLookupRoot, root))
            return _servoLookup;
        var map = new Dictionary<string, ServoPart>(StringComparer.Ordinal);
        foreach (var p in parts)
        {
            if (ServoParts.TryGet(p.PartName, out var servo))
                map[p.PartInstanceId] = servo;
        }
        _servoLookup = map;
        _servoLookupRoot = root;
        return map;
    }

    /// <summary>The state of a servo part of the vessel: the one kept, else the part's own settings with the joint at its target. False for a part that is not a posable servo.</summary>
    public bool TryGetServoState(int vesselIndex, string partInstanceId, out ServoState state, out ServoPart part)
    {
        state = default;
        part = null!;
        if (vesselIndex < 0 || vesselIndex >= World.Vessels.Count || World.Vessels[vesselIndex].AssemblyParts is not { } parts)
            return false;
        var entry = World.Vessels[vesselIndex];
        // plan 458: a rotor or rotor engine is a servo part for the settings and the actions (its spin lives in the same state record).
        if (!TryFindPart(entry, partInstanceId, out var asmPart) || (!ServoParts.TryGet(asmPart.PartName, out part) && !ServoParts.TryGetRotor(asmPart.PartName, out part)))
            return false;
        state = entry.ServoStates is { } states && states.TryGetValue(partInstanceId, out var kept) ? kept : ServoMotion.Initial(part.Spec, null);
        return true;
    }

    /// <summary>What a servo's window shows: null for a part that is not a posable servo.</summary>
    public ServoInfo? GetServoInfo(int vesselIndex, string partInstanceId)
    {
        if (!TryGetServoState(vesselIndex, partInstanceId, out var state, out var part) || part.Spec.Kind == RoboticKind.Rotor)
            return null;
        var entry = World.Vessels[vesselIndex];
        var loopLocked = entry.AssemblyParts is { } parts && RigFor(entry, parts).TryGet(partInstanceId, out var link) && link.Locked;
        var target = ServoMotion.EffectiveTarget(part.Spec, state.Settings);
        var free = vesselIndex == PrimaryVesselIndex && !state.Settings.Locked && state.Settings.MotorOn && !state.PowerCut && !loopLocked && !state.Overloaded;
        // Under the joint dynamics (plan 447) the joint follows its drive command, so a servo that sags under load stands off its target without moving.
        var reference = state.Command ?? state.Coordinate;
        var moving = free && (System.Math.Abs(target - reference) > 1e-9 || System.Math.Abs(state.Rate) > MovingRate);
        var speed = moving ? (state.Command is null ? ServoMotion.Speed(part.Spec, state.Settings) : System.Math.Max(System.Math.Abs(state.Rate), System.Math.Abs(target - reference) > 1e-9 ? ServoMotion.Speed(part.Spec, state.Settings) : 0.0)) : 0.0;
        var loadRatio = vesselIndex == PrimaryVesselIndex && _jointLoads.TryGetValue(partInstanceId, out var load) ? load.Ratio : 0.0;
        return new ServoInfo(part.Spec.Kind, state.Coordinate, target, speed, moving, state.Settings.Locked, state.Settings.MotorOn, state.PowerCut, loopLocked,
            ServoMotion.ElectricChargeRate(part.Spec, speed), state.Rate, loadRatio, state.Overloaded);
    }

    /// <summary>The servo line of a part window: "Servo: 37.2 deg, moving to 90.0 deg at 30 deg/s, 0.45 EC/s".</summary>
    public static string ServoLineText(ServoInfo info)
    {
        var ci = CultureInfo.InvariantCulture;
        var unit = info.Unit;
        var state = info.Overloaded ? Txt.Get("#PERI_servo_overloaded", (info.LoadRatio * 100.0).ToString("0", ci))
            : info.LoopLocked ? Txt.Get("#PERI_servo_loop_locked")
            : info.Locked ? Txt.Get("#PERI_act_locked")
            : !info.MotorOn ? Txt.Get("#PERI_servo_motor_off")
            : info.PowerCut ? Txt.Get("#PERI_servo_no_power")
            : info.Moving ? Txt.Get("#PERI_servo_moving", info.Target.ToString("0.0", ci) + " " + unit, info.Speed.ToString("0.#", ci) + " " + unit, info.EcPerSecond.ToString("0.00", ci))
            : Txt.Get("#PERI_servo_holding", info.Target.ToString("0.0", ci) + " " + unit);
        var line = Txt.Get("#PERI_servo_line", info.Coordinate.ToString("0.0", ci) + " " + unit, state);
        return info.LoadRatio >= JointConstants.LoadWarningRatio && !info.Overloaded ? Txt.Get("#PERI_servo_load", line, (info.LoadRatio * 100.0).ToString("0", ci)) : line;
    }

    // ── Changing ──────────────────────────────────────────────────────────────────────

    /// <summary>
    /// Change the settings of one servo of a vessel (a symmetry set is a harness or editor choice, not this method's). The state is created at the part's own settings when none is kept. Returns null on success, else why not.
    /// </summary>
    public string? ChangeServoSettings(int vesselIndex, string partInstanceId, Func<RoboticSettings, RoboticSettings> change)
    {
        Guard.ThrowIfNull(change);
        if (!TryGetServoState(vesselIndex, partInstanceId, out var state, out _))
            return "not a servo";
        var next = state with { Settings = change(state.Settings) };
        var map = World.Vessels[vesselIndex].ServoStates is { } existing
            ? new Dictionary<string, ServoState>(existing, StringComparer.Ordinal)
            : new Dictionary<string, ServoState>(StringComparer.Ordinal);
        map[partInstanceId] = next;
        World.SetServoStates(vesselIndex, map);
        return null;
    }

    private string? ExecuteServoAction(int vesselIndex, string partInstanceId, string actionId)
    {
        if (!TryGetServoState(vesselIndex, partInstanceId, out var state, out var part))
            return "not a servo";
        if (part.Spec.Kind == RoboticKind.Rotor)
            return ExecuteRotorAction(vesselIndex, partInstanceId, actionId, part);
        var spec = part.Spec;
        switch (actionId)
        {
            case ActionServoMoveToTarget:
                if (state.Settings.Locked)
                    return Periapsis.Data.Localization.OwnText.Get("#PERI_servo_is_locked");
                return ChangeServoSettings(vesselIndex, partInstanceId, s => s with { MotorOn = true });
            case ActionServoToggleLock:
                return ChangeServoSettings(vesselIndex, partInstanceId, s => s with { Locked = !s.Locked });
            case ActionServoToggleMotor:
                return ChangeServoSettings(vesselIndex, partInstanceId, s => s with { MotorOn = !s.MotorOn });
            case ActionServoIncrement:
                return ChangeServoSettings(vesselIndex, partInstanceId, s => ServoMotion.Nudge(spec, s, +1));
            case ActionServoDecrement:
                return ChangeServoSettings(vesselIndex, partInstanceId, s => ServoMotion.Nudge(spec, s, -1));
            case ActionServoReverse:
                return ChangeServoSettings(vesselIndex, partInstanceId, s => s with { Inverted = !s.Inverted });
        }
        return "unknown servo action " + actionId;
    }

    private static bool IsServoActionId(string actionId) =>
        actionId is ActionServoMoveToTarget or ActionServoToggleLock or ActionServoToggleMotor or ActionServoIncrement or ActionServoDecrement or ActionServoReverse
            or ActionRotorPitchUp or ActionRotorPitchDown;

    private void AddServoActions(List<PartAction> actions, int vesselIndex, string partInstanceId, string partName, bool isControlled)
    {
        if (ServoParts.IsRotor(partName))
        {
            AddRotorActions(actions, vesselIndex, partInstanceId, isControlled);
            return;
        }
        if (!ServoParts.TryGet(partName, out _) || !TryGetServoState(vesselIndex, partInstanceId, out var state, out _))
            return;
        var s = state.Settings;
        string? reason = isControlled ? null : ActionText.NotControlled;
        actions.Add(new PartAction(ActionServoMoveToTarget, Txt.Get("#PERI_act_servo_move"), isControlled && !s.Locked, reason ?? (s.Locked ? Txt.Get("#PERI_act_locked") : null)));
        actions.Add(new PartAction(ActionServoToggleLock, s.Locked ? Txt.Get("#PERI_act_servo_unlock") : Txt.Get("#PERI_act_servo_lock"), isControlled, reason));
        actions.Add(new PartAction(ActionServoToggleMotor, s.MotorOn ? Txt.Get("#PERI_act_motor_off") : Txt.Get("#PERI_act_motor_on"), isControlled, reason));
        actions.Add(new PartAction(ActionServoIncrement, Txt.Get("#PERI_act_target_up"), isControlled, reason));
        actions.Add(new PartAction(ActionServoDecrement, Txt.Get("#PERI_act_target_down"), isControlled, reason));
        actions.Add(new PartAction(ActionServoReverse, s.Inverted ? Txt.Get("#PERI_act_dir_reversed") : Txt.Get("#PERI_act_dir_normal"), isControlled, reason));
    }

    // ── Spawn ─────────────────────────────────────────────────────────────────────────

    /// <summary>Plan 432: a spawn from a craft file: the servos and rotors the craft has settings for take them, the joints at their targets (where the craft's part poses stand).</summary>
    private static void ApplyCraftServoStates(Periapsis.Sim.World.World world, int vesselIndex, CraftDocument craft, IReadOnlyDictionary<string, PartDefinition> catalogue)
    {
        var settings = RoboticModuleCodec.Read(craft, catalogue);
        var states = new Dictionary<string, ServoState>(StringComparer.Ordinal);
        Dictionary<string, string>? byPersistentId = null;
        foreach (var part in craft.Parts)
        {
            if (!catalogue.TryGetValue(part.GetPartName(), out var def))
                continue;
            // plan 459: a KAL's program and play state. A track names its part by persistentId (the original's saved form) or by part value; the vessel's part id is the part value.
            if (def.Robotics?.Controller is not null)
            {
                if (byPersistentId is null)
                {
                    byPersistentId = new Dictionary<string, string>(StringComparer.Ordinal);
                    foreach (var p in craft.Parts)
                    {
                        byPersistentId[p.PartValue] = p.PartValue;
                        if (p.GetFirst("persistentId") is { } persistent && persistent.Trim().Length > 0)
                            byPersistentId[persistent.Trim()] = p.PartValue;
                    }
                }
                var lookup = byPersistentId;
                if (KalCodec.ReadPart(part, id => lookup.TryGetValue(id, out var value) ? value : null, out _) is { } read && !read.Program.IsDefault)
                    states[part.PartValue] = new ServoState(new RoboticSettings(), 0.0, Kal: read.State);
                continue;
            }
            // plan 467: a rotor blade whose deploy angle is bound to a control axis keeps the binding in a record of its own.
            if (def.Robotics?.Servo is null && BladeAxisHolder(part, def) is { } holder)
            {
                states[part.PartValue] = holder;
                continue;
            }
            if (!settings.TryGetValue(part.PartValue, out var s) || def.Robotics?.Servo is not { } spec)
                continue;
            states[part.PartValue] = ServoMotion.Initial(spec, s);
        }
        if (states.Count > 0)
            world.SetServoStates(vesselIndex, states);
    }

    /// <summary>
    /// plan 467, 470: the record that keeps what a craft saves on a rotor blade's control surface that is not the part config's own (the stock helicopter's blades steer: the saved ignore flags are False, the part's are true; one pitches the other way)
    /// and its axis binding (<see cref="BladeControl.SettingsFromModule"/>); null when no module of the part keeps any.
    /// </summary>
    private static ServoState? BladeAxisHolder(CraftPart part, PartDefinition def)
    {
        foreach (var node in part.ChildNodes)
        {
            if (string.Equals(node.Name, "MODULE", StringComparison.Ordinal) && BladeControl.SettingsFromModule(node, def) is { } settings)
                return new ServoState(settings, 0.0);
        }
        return null;
    }

    // ── The step ──────────────────────────────────────────────────────────────────────

    private double? ServoPoolFraction(WorldVessel entry)
    {
        // The ground supplies the power while the clamps hold the craft, and a craft with no storage is not judged (as the reaction wheels are, plan 076).
        if (IsClampHeld || entry.Inventory is not { } inv || inv.PoolElectricChargeCapacity <= ElectricalSystem.Epsilon)
            return null;
        return System.Math.Clamp(inv.PoolElectricCharge / inv.PoolElectricChargeCapacity, 0.0, 1.0);
    }

    /// <summary>
    /// Plan 432: moves every servo of the controlled vessel by <paramref name="seconds"/> of simulated time (the step times the warp rate: on rails a servo reaches its target if the time suffices), poses what its moving side
    /// carries when a joint moved by more than its pose tolerance or came to rest, and records the charge the moving servos draw.
    /// </summary>
    private void StepServos(double seconds, bool physicsStep)
    {
        // The charge a playing KAL draws (plan 459) is part of the same sum the electrical step reads.
        _servoDrawRate = _kalDrawRate;
        _servoMovedInStep = false;
        if (seconds <= 0 || World.Vessels.Count <= PrimaryVesselIndex || !ServoParts.HasServos)
            return;
        var entry = World.Vessels[PrimaryVesselIndex];
        if (entry.ServoStates is not { Count: > 0 } states || entry.AssemblyParts is not { Count: > 0 } parts)
            return;
        var lookup = LookupFor(parts);
        if (lookup.Count == 0)
            return;
        // Plan 447: in a physics step the joints run their dynamics; on rails (warp) they settle kinematically at the set speed.
        if (ArticulatedServos && physicsStep)
        {
            StepServosDynamic(entry, parts, states, seconds);
            return;
        }
        var rig = RigFor(entry, parts);
        var pool = ServoPoolFraction(entry);
        Dictionary<string, ServoState>? changed = null;
        Dictionary<string, double>? from = null, to = null;
        var draw = 0.0;
        foreach (var kv in states)
        {
            if (!lookup.TryGetValue(kv.Key, out var servo))
                continue;
            var spec = servo.Spec;
            var state = kv.Value;
            var locked = rig.TryGet(kv.Key, out var link) && link.Locked;
            var step = locked
                ? new ServoStepResult(state.Coordinate, false, 0.0, state.PowerCut)
                : ServoMotion.Step(spec, state, seconds, pool, servo.Definition.Robotics?.AutoShift);
            var posedBefore = state.PosedCoordinate;
            // A kinematic step (rails, or dynamics off) leaves no rate and no drive command: the joint is where the law puts it.
            var next = state with { Coordinate = step.Coordinate, PowerCut = step.PowerCut, Posed = posedBefore, Rate = 0.0, Command = null };
            if (step.Moving)
            {
                draw += ServoMotion.ElectricChargeRate(spec, step.Speed);
                _servoMovedInStep = true;
            }
            var gap = System.Math.Abs(next.Coordinate - posedBefore);
            if (!locked && (gap > ServoMotion.PoseTolerance(spec) || (!step.Moving && gap > 1e-12)))
            {
                (from ??= new Dictionary<string, double>(StringComparer.Ordinal))[kv.Key] = posedBefore;
                (to ??= new Dictionary<string, double>(StringComparer.Ordinal))[kv.Key] = next.Coordinate;
                next = next with { Posed = null };
            }
            else if (gap <= 1e-12)
            {
                next = next with { Posed = null };
            }
            if (next != state)
                (changed ??= new Dictionary<string, ServoState>(states, StringComparer.Ordinal))[kv.Key] = next;
        }
        _servoDrawRate = draw;
        if (changed is null)
            return;
        World.SetServoStates(PrimaryVesselIndex, changed);
        if (from is null || to is null)
            return;
        var fresh = rig.Repose(parts, ServoParts, from, to, ignoreTolerance: true);
        if (!ReferenceEquals(fresh, parts))
            CommitFreshPrimaryParts(parts, fresh, posesChanged: true);
    }

    /// <summary>
    /// Plan 432: the drag-cube positions of the servos of a vessel, by servo part id: the travel fraction of the coordinate its poses stand at (the part flies the cube of its position, plan 396), or null with none.
    /// </summary>
    private static IReadOnlyDictionary<string, double>? ServoFractions(WorldVessel entry, ServoCatalogue catalogue)
    {
        if (entry.ServoStates is not { Count: > 0 } states || entry.AssemblyParts is not { } parts || !catalogue.HasServos)
            return null;
        Dictionary<string, double>? map = null;
        foreach (var p in parts)
        {
            if (!states.TryGetValue(p.PartInstanceId, out var state) || !catalogue.TryGet(p.PartName, out var servo))
                continue;
            (map ??= new Dictionary<string, double>(StringComparer.Ordinal))[p.PartInstanceId] = ServoMotion.TravelFraction(servo.Spec, state.PosedCoordinate);
        }
        return map;
    }

    /// <summary>Plan 432: the pose of every servo's own moving node (the model's <c>TopJoint</c>) relative to its part frame, by part instance id, for the heads' part nodes; cached while the states stand.</summary>
    internal IReadOnlyDictionary<string, Pose>? ServoJointPoses(WorldVessel entry)
    {
        if (entry.ServoStates is not { Count: > 0 } states || !(ServoParts.HasServos || ServoParts.HasRotors) || entry.AssemblyParts is not { } parts)
            return null;
        // One answer per states dictionary and part list: the dictionaries are replaced, never edited, when a servo changes.
        var perStates = _servoJointCache.GetValue(states, static _ => new JointPoseCache());
        if (ReferenceEquals(perStates.Parts, parts))
            return perStates.Poses;
        var map = new Dictionary<string, Pose>(StringComparer.Ordinal);
        foreach (var p in parts)
        {
            if (!states.TryGetValue(p.PartInstanceId, out var state))
                continue;
            if (ServoParts.TryGet(p.PartName, out var servo))
                map[p.PartInstanceId] = ServoPose.JointLocal(servo.Spec, servo.Geometry, state.PosedCoordinate);
            else if (System.Math.Abs(state.Angle) > 0.0 && ServoParts.TryGetRotor(p.PartName, out var rotor))
                map[p.PartInstanceId] = ServoPose.Carry(
                    Pose.Identity,
                    new Vec3(rotor.Geometry.Pivot.X, rotor.Geometry.Pivot.Y, rotor.Geometry.Pivot.Z),
                    new Vec3(rotor.Geometry.Axis.X, rotor.Geometry.Axis.Y, rotor.Geometry.Axis.Z).Normalized,
                    linear: false,
                    state.Angle);
        }
        perStates.Parts = parts;
        perStates.Poses = map.Count == 0 ? null : map;
        return perStates.Poses;
    }

    private sealed class JointPoseCache
    {
        public IReadOnlyList<CraftAssemblyPart>? Parts;
        public IReadOnlyDictionary<string, Pose>? Poses;
    }

    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<IReadOnlyDictionary<string, ServoState>, JointPoseCache> _servoJointCache = new();
}
