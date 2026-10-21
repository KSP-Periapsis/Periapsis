// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Config;
using Periapsis.Sim.Physics;

namespace Periapsis.Sim.Robotics;

/// <summary>
/// plan 465: a KAL's play head bound to a control axis. The install's crafts save, in a KAL module's <c>AXISGROUPS</c> node, <c>sequencePosition { axisGroup = MainThrottle }</c> (the stock helicopter, the seahawk and the
/// quad taxi), or the same with <c>Yaw</c> or <c>TranslateZ</c> (the rotodyne) <c>[C]</c>: the craft's own description says "Main throttle to control lift/blade pitch", and the throttle does that by moving the KAL's play head,
/// whose key frames drive the blades' deploy angle. Before this plan the node was only kept as text, no axis moved the play head, the blades stayed at pitch 0 and the helicopter never lifted. The mapping of an axis value to a
/// play head position is <c>[H]</c>: the throttle (0 to 1) spans the program's whole length, a signed axis (-1 to 1) spans it from end to end with its middle at half the length.
/// </summary>
public static class KalAxisBinding
{
    /// <summary>The <c>AXISGROUPS</c> field the play head is bound under.</summary>
    public const string PositionField = "sequencePosition";

    private const string AxisGroupsNode = "AXISGROUPS";
    private const string AxisGroupKey = "axisGroup";

    /// <summary>The axis group of the play head saved in a program's kept text (<see cref="KalProgram.Extra"/>), or null when it is unbound (absent or <c>None</c>).</summary>
    public static string? SequenceAxis(string? extra)
    {
        if (string.IsNullOrEmpty(extra) || !extra!.Contains(AxisGroupsNode, StringComparison.Ordinal))
            return null;
        var parsed = ConfigParser.Parse(extra);
        if (parsed.File is not { } file)
            return null;
        foreach (var node in file.Elements.OfType<ConfigNode>())
        {
            if (!string.Equals(node.Name, AxisGroupsNode, StringComparison.Ordinal))
                continue;
            foreach (var field in node.Nodes)
            {
                if (!string.Equals(field.Name, PositionField, StringComparison.Ordinal) || field.GetValues(AxisGroupKey) is not { Count: > 0 } values)
                    continue;
                var name = values[0].Trim();
                return name.Length == 0 || string.Equals(name, "None", StringComparison.OrdinalIgnoreCase) ? null : name;
            }
        }
        return null;
    }

    /// <summary>The value of a named control axis now: the throttle 0 to 1, the others -1 to 1; null for an axis this build does not read (the custom groups and the wheel axes).</summary>
    public static double? AxisValue(string axisName, in FlightControls controls)
    {
        double Unit(double v) => System.Math.Clamp(v, -1.0, 1.0);
        switch (axisName)
        {
            case "MainThrottle":
                return controls.Throttle;
            case "Yaw":
                return Unit(controls.YawRate / FlightControls.AttitudeHoldCivilityCeilingRadPerSec);
            case "Pitch":
                return Unit(controls.PitchRate / FlightControls.AttitudeHoldCivilityCeilingRadPerSec);
            case "Roll":
                return Unit(controls.RollRate / FlightControls.AttitudeHoldCivilityCeilingRadPerSec);
            case "TranslateX":
                return controls.TranslateRight;
            case "TranslateY":
                return controls.TranslateUp;
            case "TranslateZ":
                return controls.TranslateForward;
            default:
                return null;
        }
    }

    /// <summary>The play head position, seconds, an axis value maps to in a program of <paramref name="length"/> seconds (<c>[H]</c>, see the type remarks).</summary>
    public static double PositionFor(string axisName, double axisValue, double length) =>
        (axisName == "MainThrottle" ? System.Math.Clamp(axisValue, 0.0, 1.0) : (System.Math.Clamp(axisValue, -1.0, 1.0) + 1.0) * 0.5) * length;
}
