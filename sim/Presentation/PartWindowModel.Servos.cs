// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;
using Periapsis.Data.Robotics;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Robotics;

namespace Periapsis.Sim.Presentation;

/// <summary>
/// The servo and rotor rows of the editor's part window (plan 432, robotics step 3), built from the part's config (<see cref="RoboticServoSpec"/>), so there is no per-part UI: sliders for the target, the traverse
/// speed, the soft limits, the drive spring and damper and the increment step; toggles for lock, motor and direction; the range-of-motion preview (a view-only slider) and its sweep. A rotor gets its rpm target, the
/// torque limit, brake, motor and direction. Each row is a launch setting: it writes the part's <see cref="RoboticSettings"/> through <see cref="EditorServoRules.Change"/> (the whole symmetry set follows, and a
/// moved target poses the parts on the moving side in the draft). What each field does is <c>[H]</c> until the owner reads the shipped part windows (roadmap section 7).
/// </summary>
public sealed partial class PartWindowModel
{
    public const string EditorActionServoTarget = "editor.servo.target";
    public const string EditorActionServoSpeed = "editor.servo.speed";
    public const string EditorActionServoSoftMin = "editor.servo.softmin";
    public const string EditorActionServoSoftMax = "editor.servo.softmax";
    public const string EditorActionServoSpring = "editor.servo.spring";
    public const string EditorActionServoDamping = "editor.servo.damping";
    public const string EditorActionServoIncrement = "editor.servo.increment";
    public const string EditorActionServoTorque = "editor.servo.torque";
    public const string EditorActionServoPitch = "editor.servo.pitch";
    public const string EditorActionServoLock = "editor.servo.lock";
    public const string EditorActionServoMotor = "editor.servo.motor";
    public const string EditorActionServoInvert = "editor.servo.invert";

    /// <summary>The range-of-motion preview slider: handled by the editor's head (it poses the view, never the draft).</summary>
    public const string EditorActionServoPreview = "editor.servo.preview";

    /// <summary>The sweep button: the head plays the soft range once in the view.</summary>
    public const string EditorActionServoSweep = "editor.servo.sweep";

    /// <summary>plan 459: the KAL's "edit program" button: the head opens the KAL window for the part.</summary>
    public const string EditorActionKalOpen = "editor.kal.open";

    /// <summary>The one line the editor's part window shows for a KAL's program: "3 tracks, 12 key frames, 10.0 s, loop".</summary>
    public static string KalProgramText(KalProgram program)
    {
        var tracks = program.Tracks.Count;
        var keys = program.Tracks.Sum(t => t.Keys.Count);
        var mode = program.Mode switch { KalMode.Loop => "loop", KalMode.PingPong => "ping-pong", _ => "once" };
        return tracks == 0 ? "empty" : string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0} track{1}, {2} key frame{3}, {4:0.0} s, {5}", tracks, tracks == 1 ? "" : "s", keys, keys == 1 ? "" : "s", program.Duration, mode);
    }

    /// <summary>True for an action id of the servo rows.</summary>
    public static bool IsEditorServoAction(string actionId) => actionId.StartsWith("editor.servo.", StringComparison.Ordinal);

    private static void AddServoRows(PartWindowModel m, EditorAssemblyDraft draft, string entryId, PartDefinition part, RoboticServoSpec spec, RoboticSettings s, ServoCatalogue? servos)
    {
        var angular = !spec.IsLinear;
        var unit = spec.Kind == RoboticKind.Rotor ? "rpm" : angular ? "deg" : "m";
        var speedUnit = spec.Kind == RoboticKind.Rotor ? "rpm" : angular ? "deg/s" : "m/s";
        if (spec.Kind == RoboticKind.Rotor)
        {
            m.SlidersTitle = "Rotor";
            var limit = spec.RpmLimit ?? spec.TraverseMax;
            m.Sliders.Add(new PartWindowSliderRow(EditorActionServoTarget, "RPM target", System.Math.Clamp(s.Target ?? 0.0, 0.0, limit), 0.0, limit, unit));
            m.Sliders.Add(new PartWindowSliderRow(EditorActionServoTorque, "Torque limit", (s.TorqueLimit ?? 1.0) * 100.0, 0.0, 100.0, "%"));
            // plan 458: the pitch of the blades the rotor carries, as a share of their control range (negative pitches the other way).
            m.Sliders.Add(new PartWindowSliderRow(EditorActionServoPitch, "Blade pitch", RotorDynamics.CommandedPitch(s) * 100.0, -100.0, 100.0, "%"));
            m.Actions.Add(new PartWindowActionRow(EditorActionServoLock, s.Locked ? "Brake: on" : "Brake: off", true, null));
            m.Actions.Add(new PartWindowActionRow(EditorActionServoMotor, s.MotorOn ? "Motor: on" : "Motor: off", true, null));
            m.Actions.Add(new PartWindowActionRow(EditorActionServoInvert, s.Inverted ? "Direction: reversed" : "Direction: normal", true, null));
            return;
        }

        m.SlidersTitle = spec.Kind switch { RoboticKind.Hinge => "Hinge", RoboticKind.Piston => "Piston", _ => "Rotation servo" };
        var (softMin, softMax) = ServoMotion.SoftLimits(spec, s);
        var hardMin = spec.HardMin ?? softMin;
        var hardMax = spec.HardMax ?? softMax;
        m.Sliders.Add(new PartWindowSliderRow(EditorActionServoTarget, "Target", System.Math.Clamp(ServoMotion.RawTarget(spec, s), softMin, softMax), softMin, softMax, unit));
        m.Sliders.Add(new PartWindowSliderRow(EditorActionServoSpeed, "Speed", ServoMotion.Speed(spec, s), spec.TraverseMin, System.Math.Max(spec.TraverseMin, spec.TraverseMax), speedUnit));
        m.Sliders.Add(new PartWindowSliderRow(EditorActionServoSoftMin, "Soft limit min", softMin, hardMin, hardMax, unit));
        m.Sliders.Add(new PartWindowSliderRow(EditorActionServoSoftMax, "Soft limit max", softMax, hardMin, hardMax, unit));
        if (spec.SpringMultiplier is { } spring && spring > 0)
            m.Sliders.Add(new PartWindowSliderRow(EditorActionServoSpring, "Drive spring", s.Spring ?? spring, 0.0, spring * 2.0, "x"));
        if (spec.DampingMultiplier is { } damping && damping > 0)
            m.Sliders.Add(new PartWindowSliderRow(EditorActionServoDamping, "Drive damper", s.Damping ?? damping, 0.0, damping * 2.0, "x"));
        m.Sliders.Add(new PartWindowSliderRow(EditorActionServoIncrement, "Increment step", ServoMotion.IncrementStep(spec, s), 0.0, System.Math.Max(1e-6, softMax - softMin), unit));
        m.Sliders.Add(new PartWindowSliderRow(EditorActionServoPreview, "Preview", ServoMotion.EffectiveTarget(spec, s), softMin, softMax, unit, ViewOnly: true));
        m.Actions.Add(new PartWindowActionRow(EditorActionServoLock, s.Locked ? "Lock: on" : "Lock: off", true, null));
        m.Actions.Add(new PartWindowActionRow(EditorActionServoMotor, s.MotorOn ? "Motor: on" : "Motor: off", true, null));
        m.Actions.Add(new PartWindowActionRow(EditorActionServoInvert, s.Inverted ? "Direction: reversed" : "Direction: normal", true, null));
        m.Actions.Add(new PartWindowActionRow(EditorActionServoSweep, "Sweep range of motion", true, null));
        if (servos is not null && EditorServoRules.IsLoopLocked(draft, entryId, servos))
            m.Info.Add(new PartWindowInfoRow("Servo", "Locked by a loop: a strut or another path joins both sides of this joint, so it will not move."));
    }

    private static string? ApplyServoEditor(EditorAssemblyDraft draft, string entryId, PartDefinition part, string actionId, double value, ServoCatalogue? servos)
    {
        if (part.Robotics?.Servo is not { } spec)
            return "the part is not a servo or rotor";
        if (double.IsNaN(value) || double.IsInfinity(value))
            return "invalid value";
        Func<RoboticSettings, RoboticSettings>? change = null;
        switch (actionId)
        {
            case EditorActionServoPreview:
            case EditorActionServoSweep:
                // Views of the head: they never change the draft.
                return null;
            case EditorActionServoTarget:
                change = s =>
                {
                    if (spec.Kind == RoboticKind.Rotor)
                        return s with { Target = System.Math.Clamp(value, 0.0, spec.RpmLimit ?? spec.TraverseMax) };
                    var (min, max) = ServoMotion.SoftLimits(spec, s);
                    return s with { Target = System.Math.Clamp(value, min, max) };
                };
                break;
            case EditorActionServoSpeed:
                change = s => s with { Speed = System.Math.Clamp(value, spec.TraverseMin, System.Math.Max(spec.TraverseMin, spec.TraverseMax)) };
                break;
            case EditorActionServoSoftMin:
                change = s =>
                {
                    var (_, max) = ServoMotion.SoftLimits(spec, s);
                    var lo = System.Math.Clamp(value, spec.HardMin ?? value, System.Math.Min(max, spec.HardMax ?? max));
                    return s with { SoftMin = lo };
                };
                break;
            case EditorActionServoSoftMax:
                change = s =>
                {
                    var (min, _) = ServoMotion.SoftLimits(spec, s);
                    var hi = System.Math.Clamp(value, System.Math.Max(min, spec.HardMin ?? min), spec.HardMax ?? value);
                    return s with { SoftMax = hi };
                };
                break;
            case EditorActionServoSpring:
                change = s => s with { Spring = System.Math.Max(0.0, value) };
                break;
            case EditorActionServoDamping:
                change = s => s with { Damping = System.Math.Max(0.0, value) };
                break;
            case EditorActionServoIncrement:
                change = s => s with { Increment = value > 0 ? value : (double?)null };
                break;
            case EditorActionServoTorque:
                change = s => s with { TorqueLimit = System.Math.Clamp(value / 100.0, 0.0, 1.0) };
                break;
            case EditorActionServoPitch:
                change = s => s with { Pitch = System.Math.Clamp(value / 100.0, -1.0, 1.0) };
                break;
            case EditorActionServoLock:
                change = s => s with { Locked = !s.Locked };
                break;
            case EditorActionServoMotor:
                change = s => s with { MotorOn = !s.MotorOn };
                break;
            case EditorActionServoInvert:
                change = s => s with { Inverted = !s.Inverted };
                break;
        }
        if (change is null)
            return "unknown editor action " + actionId;
        return EditorServoRules.Change(draft, entryId, part, servos, change);
    }
}
