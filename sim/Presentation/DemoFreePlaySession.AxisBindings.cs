// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Robotics;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Robotics;

namespace Periapsis.Sim.Presentation;

/// <summary>
/// plan 467: the generic part-field axis bindings a craft saves (<see cref="AxisBindings"/>) take effect. A servo's or rotor's module keeps its <c>AXISGROUPS</c> node in its settings' kept text; a rotor blade's is kept in a record
/// of its own in the servo states (a holder: no servo, the saved deploy angle and the node), made at spawn. Each step the control axis a field is bound to is read (<see cref="KalAxisBinding.AxisValue"/>) and the field is written as a
/// command, the way a KAL track writes it (<see cref="KalPlayback.Apply"/>): a position servo's target between its soft limits, a rotor's rpm target between 0 and its limit, its torque share, its speed, and the pitch of the rotor
/// that carries a bound blade. A binding writes when the axis moved (and once at the start), so a value the player sets by hand stands until the axis is touched again <c>[H]</c>; a playing KAL runs after it and wins on a field both drive.
/// </summary>
public sealed partial class DemoFreePlaySession
{
    private readonly Dictionary<(string Id, string Field), double> _axisBoundLast = new();
    private IReadOnlyList<CraftAssemblyPart>? _axisBoundRoot;

    private static double AxisFieldValue(KalField field, RoboticServoSpec spec, RoboticSettings settings, double fraction)
    {
        static double Lerp(double a, double b, double t) => a + (b - a) * t;
        return field switch
        {
            KalField.Target => spec.Kind == RoboticKind.Rotor
                ? fraction * (spec.RpmLimit ?? spec.TraverseMax)
                : Lerp(settings.SoftMin ?? spec.SoftMin ?? spec.HardMin ?? -180.0, settings.SoftMax ?? spec.SoftMax ?? spec.HardMax ?? 180.0, fraction),
            KalField.Speed => Lerp(spec.TraverseMin, System.Math.Max(spec.TraverseMin, spec.TraverseMax), fraction),
            KalField.TorqueLimit => fraction * 100.0,
            _ => fraction >= 0.5 ? 1.0 : 0.0,
        };
    }

    /// <summary>Writes the fields bound to a control axis of the controlled vessel from the axes now. Runs before <see cref="StepKals"/>.</summary>
    private void StepAxisBindings()
    {
        if (World.Vessels.Count <= PrimaryVesselIndex)
            return;
        var entry = World.Vessels[PrimaryVesselIndex];
        if (entry.ServoStates is not { Count: > 0 } states || entry.AssemblyParts is not { Count: > 0 } parts)
            return;
        var root = PartListLineage.RootOf(parts);
        if (!ReferenceEquals(_axisBoundRoot, root))
        {
            _axisBoundLast.Clear();
            _axisBoundRoot = root;
        }
        var targets = KalTargetsFor(parts);
        Dictionary<string, ServoState>? changed = null;
        foreach (var kv in targets)
        {
            if (!states.TryGetValue(kv.Key, out var held) || held.Settings.Extra is not { } extra)
                continue;
            foreach (var binding in AxisBindings.Parse(extra))
            {
                if (!KalAxisNames.TryField(binding.Field, out var field) || KalAxisBinding.AxisValue(binding.Axis, _controls) is not { } axisValue)
                    continue;
                var fraction = AxisBindings.Fraction(binding.Axis, axisValue, binding.Inverted);
                if (_axisBoundLast.TryGetValue((kv.Key, binding.Field), out var last) && System.Math.Abs(last - fraction) < 1e-9)
                    continue;
                _axisBoundLast[(kv.Key, binding.Field)] = fraction;
                var current = changed is not null && changed.TryGetValue(kv.Key, out var c) ? c : held;
                var settings = KalPlayback.Apply(kv.Value.Spec, current.Settings, field, AxisFieldValue(field, kv.Value.Spec, current.Settings, fraction));
                if (settings != current.Settings)
                    (changed ??= new Dictionary<string, ServoState>(states, StringComparer.Ordinal))[kv.Key] = current with { Settings = settings };
            }
        }
        // A bound blade's deploy angle is the pitch of the rotor that carries it, as a share of the blade's range: the axis at rest is the angle the craft saved, the ends are the full range either way [H].
        if (ServoParts.HasRotors)
        {
            foreach (var kv in KalBladesFor(parts))
            {
                if (!states.TryGetValue(kv.Key, out var holder) || holder.Settings.Extra is not { } extra || kv.Value.RangeDegrees <= 1e-9 || !targets.TryGetValue(kv.Value.RotorId, out var rotor))
                    continue;
                foreach (var binding in AxisBindings.Parse(extra))
                {
                    if (binding.Field != KalAxisNames.DeployAngle || KalAxisBinding.AxisValue(binding.Axis, _controls) is not { } axisValue)
                        continue;
                    var unit = AxisBindings.Fraction(binding.Axis, axisValue, binding.Inverted) * 2.0 - 1.0;
                    if (_axisBoundLast.TryGetValue((kv.Key, binding.Field), out var last) && System.Math.Abs(last - unit) < 1e-9)
                        continue;
                    _axisBoundLast[(kv.Key, binding.Field)] = unit;
                    var saved = System.Math.Clamp((holder.Settings.Target ?? 0.0) / kv.Value.RangeDegrees, -1.0, 1.0);
                    var pitch = unit >= 0.0 ? saved + (1.0 - saved) * unit : saved + (1.0 + saved) * unit;
                    var rotorState = changed is not null && changed.TryGetValue(kv.Value.RotorId, out var c) ? c
                        : states.TryGetValue(kv.Value.RotorId, out var s) ? s : ServoMotion.Initial(rotor.Spec, null);
                    var settings = rotorState.Settings with { Pitch = System.Math.Clamp(pitch, -1.0, 1.0) };
                    if (settings != rotorState.Settings || !states.ContainsKey(kv.Value.RotorId))
                        (changed ??= new Dictionary<string, ServoState>(states, StringComparer.Ordinal))[kv.Value.RotorId] = rotorState with { Settings = settings };
                }
            }
        }
        if (changed is not null)
            World.SetServoStates(PrimaryVesselIndex, changed);
    }
}
