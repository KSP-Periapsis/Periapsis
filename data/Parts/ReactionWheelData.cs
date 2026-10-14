// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Config;
using Periapsis.Data.Parts;

namespace Periapsis.Data.Parts;

/// <summary>
/// Parsed reaction-wheel data from a part's MODULE children (plan 021d).
/// Same corpus-validated discipline as <see cref="LiftingSurfaceData"/>:
/// confirm module name and key names against actual part files before writing the parser.
/// </summary>
/// <remarks>
/// Confirmed against the reference install:
/// <list type="bullet">
///   <item><description><b>Module node shape:</b> <c>MODULE { name = ModuleReactionWheel }</c> — the
///   node's own name is the literal <c>MODULE</c>; the module type is its <c>name</c> value. See
///   <see cref="LiftingSurfaceData"/>'s note on the reader defect this corrects.</description></item>
///   <item><description><b>Torque keys:</b> <c>PitchTorque</c>, <c>YawTorque</c>, <c>RollTorque</c> —
///   per-axis torque capacity in <b>kN·m</b>, not N·m (e.g. <c>advSasModuleLarge</c> declares
///   <c>PitchTorque = 30</c>, i.e. 30 kN·m). <see cref="TorquePerAxis"/> holds newton-metres, so
///   <see cref="BuildByPartName"/> multiplies by <see cref="KiloNewtonMetresToNewtonMetres"/>.
///   The earlier revision of this file both documented and consumed these as N·m, which understated
///   every craft's rotational authority by a factor of 1000.</description></item>
///   <item><description><b>Electric charge:</b> each module carries a nested
///   <c>RESOURCE { name = ElectricCharge }</c> draw. Modelling it is deliberately out of scope
///   (021d's plan names this a documented simplification) — torque is available whenever the part
///   is present.</description></item>
/// </list>
/// </remarks>
public static class ReactionWheelData
{
    /// <summary>Module name confirmed against stock parts.</summary>
    public const string ModuleName = "ModuleReactionWheel";

    /// <summary>Literal node name every part module is wrapped in.</summary>
    public const string ModuleNodeName = LiftingSurfaceData.ModuleNodeName;

    /// <summary>Config torque values are kN·m; <see cref="TorquePerAxis"/> is N·m.</summary>
    public const double KiloNewtonMetresToNewtonMetres = 1000.0;

    /// <summary>
    /// Per-part reaction-wheel capacity, keyed by <see cref="PartDefinition.JoinKey"/> so a caller can
    /// join against the parts a specific vessel is actually built from. Parts with no reaction-wheel
    /// module are absent from the result.
    /// </summary>
    /// <remarks>
    /// Use this and <see cref="SumForParts"/> rather than summing over a whole
    /// <c>PartCatalogue</c>: the catalogue is every part in the game, and totalling it hands one
    /// vessel the combined authority of the entire parts list.
    /// </remarks>
    public static IReadOnlyDictionary<string, TorquePerAxis> BuildByPartName(IReadOnlyList<PartDefinition> parts)
    {
        Guard.ThrowIfNull(parts);

        var byName = new Dictionary<string, TorquePerAxis>(StringComparer.Ordinal);

        foreach (var def in parts)
        {
            var pitch = 0.0;
            var yaw = 0.0;
            var roll = 0.0;
            var found = false;

            foreach (var node in def.SourceNode.Nodes)
            {
                if (!string.Equals(node.Name, ModuleNodeName, StringComparison.Ordinal))
                    continue;

                var names = node.GetValues("name");
                if (names.Count == 0 || !string.Equals(names[0], ModuleName, StringComparison.Ordinal))
                    continue;

                found = true;
                pitch += ReadTorque(node, "PitchTorque");
                yaw += ReadTorque(node, "YawTorque");
                roll += ReadTorque(node, "RollTorque");
            }

            if (found)
                byName[def.JoinKey] = new TorquePerAxis(pitch, yaw, roll);
        }

        return byName;
    }

    /// <summary>
    /// Total capacity across one vessel's parts: sums <paramref name="byPartName"/> once per
    /// occurrence in <paramref name="vesselPartNames"/>, so a craft carrying four of the same wheel
    /// gets four times the torque. Unknown part names contribute nothing.
    /// </summary>
    public static TorquePerAxis SumForParts(
        IReadOnlyDictionary<string, TorquePerAxis> byPartName,
        IEnumerable<string> vesselPartNames)
    {
        Guard.ThrowIfNull(byPartName);
        Guard.ThrowIfNull(vesselPartNames);

        var pitch = 0.0;
        var yaw = 0.0;
        var roll = 0.0;

        foreach (var name in vesselPartNames)
        {
            if (name is null || !byPartName.TryGetValue(name, out var t))
                continue;
            pitch += t.Pitch;
            yaw += t.Yaw;
            roll += t.Roll;
        }

        return new TorquePerAxis(pitch, yaw, roll);
    }

    private static double ReadTorque(ConfigNode node, string key)
    {
        var values = node.GetValues(key);
        if (values.Count == 0)
            return 0;
        return double.TryParse(
            values[0],
            System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture,
            out var v)
            ? v * KiloNewtonMetresToNewtonMetres
            : 0;
    }

    /// <summary>Total available torque per axis (pitch/yaw/roll), in newton-metres.</summary>
    public readonly record struct TorquePerAxis(double Pitch, double Yaw, double Roll)
    {
        /// <summary>True when no axis carries any capacity.</summary>
        public bool IsZero => Pitch == 0 && Yaw == 0 && Roll == 0;
    }
}
