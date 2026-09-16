using System.Globalization;
using Periapsis.Data.Config;

namespace Periapsis.Data.Parts;

/// <summary>
/// Parsed wheel module data (plan 039a).
/// </summary>
public sealed record WheelSpec(
    string WheelName,
    double RadiusMetres,
    double SpringRatio,
    double DamperRatio,
    double SuspensionDistanceMetres,
    double MaximumLoadKg,
    double MaxBrakeTorque,
    double SteeringRangeDegreesOrZero,
    double WheelSpeedMax,
    bool HasMotor,
    string? SuspensionTransformName = null,
    string? SteeringTransformName = null);

/// <summary>
/// Parse wheel-module data from PART definitions (plan 039a).
/// </summary>
public static class WheelPartData
{
    /// <summary>
    /// Per-part wheel data, keyed by <see cref="PartDefinition.JoinKey"/>.
    /// A part with no active wheel module is absent from the result.
    /// Parsing is done via <see cref="TryParseWheel"/>, the single source of truth
    /// for wheel module extraction.
    /// </summary>
    public static IReadOnlyDictionary<string, WheelSpec> BuildByPartName(
        IReadOnlyList<PartDefinition> parts)
    {
        Guard.ThrowIfNull(parts);

        var byName = new Dictionary<string, WheelSpec>(StringComparer.Ordinal);

        foreach (var def in parts)
        {
            if (TryParseWheel(def, out var spec))
                byName[def.JoinKey] = spec;
        }

        return byName;
    }

    /// <summary>
    /// Parse wheel module data from a part definition.
    /// Returns false and leaves <paramref name="spec"/> unchanged if no wheel module is found.
    /// </summary>
    public static bool TryParseWheel(PartDefinition definition, out WheelSpec spec)
    {
        Guard.ThrowIfNull(definition);
        spec = null!;

        foreach (var node in definition.SourceNode.Nodes)
        {
            if (!string.Equals(node.Name, "MODULE", StringComparison.Ordinal))
                continue;

            var names = node.GetValues("name");
            if (names.Count == 0)
                continue;

            var moduleName = names[0].Trim();

            // Look for ModuleWheelBase to determine wheel properties
            if (string.Equals(moduleName, "ModuleWheelBase", StringComparison.Ordinal))
            {
                var radiusMetres = TryGetDouble(node, "radius", 0.5); // fallback default
                var wheelName = FirstOrNull(node, "wheelTransformName") ?? "wheel";

                // Now extract suspension, motor, braking, and steering data from sibling MODULE nodes.
                var springRatio = 28.0; // default
                var damperRatio = 2.0;
                var suspensionDistance = 0.2;
                var maximumLoad = 10.0;
                var maxBrakeTorque = 2.0;
                var steeringRange = 0.0;
                var wheelSpeedMax = 20.0;
                var hasMotor = false;
                string? suspensionTransformName = null;
                string? steeringTransformName = null;

                // Find sibling MODULE nodes with suspension, motor, steering, and brake data.
                foreach (var sibling in definition.SourceNode.Nodes)
                {
                    if (!string.Equals(sibling.Name, "MODULE", StringComparison.Ordinal))
                        continue;

                    var siblingNames = sibling.GetValues("name");
                    if (siblingNames.Count == 0)
                        continue;

                    var siblingModule = siblingNames[0].Trim();

                    if (string.Equals(siblingModule, "ModuleWheelSuspension", StringComparison.Ordinal))
                    {
                        springRatio = TryGetDouble(sibling, "springRatio", springRatio);
                        damperRatio = TryGetDouble(sibling, "damperRatio", damperRatio);
                        suspensionDistance = TryGetDouble(sibling, "suspensionDistance", suspensionDistance);
                        maximumLoad = TryGetDouble(sibling, "maximumLoad", maximumLoad);
                        suspensionTransformName = FirstOrNull(sibling, "suspensionTransformName");
                    }
                    else if (string.Equals(siblingModule, "ModuleWheelMotor", StringComparison.Ordinal) ||
                             string.Equals(siblingModule, "ModuleWheelMotorSteering", StringComparison.Ordinal))
                    {
                        // ModuleWheelMotorSteering (e.g. the XL3) is the combined variant, but in
                        // the corpus it carries no steeringRange/caliperTransformName of its own —
                        // that part simply has no steering hinge (steeringTorque there is a
                        // differential-braking effect, not a literal turning transform). A separate
                        // ModuleWheelSteering block, when present, is still the only steering source.
                        hasMotor = true;
                        wheelSpeedMax = TryGetDouble(sibling, "wheelSpeedMax", wheelSpeedMax);
                    }
                    else if (string.Equals(siblingModule, "ModuleWheelBrakes", StringComparison.Ordinal))
                    {
                        maxBrakeTorque = TryGetDouble(sibling, "maxBrakeTorque", maxBrakeTorque);
                    }
                    else if (string.Equals(siblingModule, "ModuleWheelSteering", StringComparison.Ordinal))
                    {
                        steeringRange = TryGetDouble(sibling, "steeringRange", 0.0);
                        steeringTransformName = FirstOrNull(sibling, "caliperTransformName");
                    }
                }

                spec = new WheelSpec(
                    wheelName,
                    radiusMetres,
                    springRatio,
                    damperRatio,
                    suspensionDistance,
                    maximumLoad,
                    maxBrakeTorque,
                    steeringRange,
                    wheelSpeedMax,
                    hasMotor,
                    suspensionTransformName,
                    steeringTransformName);
                return true;
            }
        }

        return false;
    }

    private static string? FirstOrNull(ConfigNode node, string key)
    {
        var v = node.GetValues(key);
        return v.Count > 0 ? v[0] : null;
    }

    private static double TryGetDouble(ConfigNode node, string key, double fallback)
    {
        var vals = node.GetValues(key);
        if (vals.Count == 0)
            return fallback;
        return double.TryParse(
            vals[0],
            NumberStyles.Float,
            CultureInfo.InvariantCulture,
            out var result)
            ? result
            : fallback;
    }
}
