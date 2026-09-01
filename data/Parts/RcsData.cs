using Periapsis.Data.Config;
using Periapsis.Data.Parts;

namespace Periapsis.Data.Parts;

/// <summary>
/// Parsed RCS thruster data from a part's MODULE children (plan 021d).
/// Same corpus-validated discipline as <see cref="LiftingSurfaceData"/> and
/// <see cref="ReactionWheelData"/>.
/// </summary>
/// <remarks>
/// Confirmed against the reference install:
/// <list type="bullet">
///   <item><description><b>Module node shape:</b> <c>MODULE { name = ModuleRCSFX }</c> — the node's
///   own name is the literal <c>MODULE</c>. No plain <c>ModuleRCS</c> instances found in the stock
///   corpus. See <see cref="LiftingSurfaceData"/>'s note on the reader defect this corrects.</description></item>
///   <item><description><b>Thrust key:</b> <c>thrusterPower</c> — force in <b>kN</b> (e.g.
///   <c>rcsBlockRV-105</c> declares <c>thrusterPower = 1</c>, i.e. 1 kN per nozzle).
///   <see cref="RcsEntry.ThrustNewtons"/> holds newtons.</description></item>
///   <item><description><b>Resource key:</b> <c>resourceName</c> — propellant resource name,
///   confirmed to be <c>MonoPropellant</c> on every instance.</description></item>
///   <item><description><b>Specific impulse:</b> nested <c>atmosphereCurve</c>, keyed by ambient
///   pressure in atmospheres — <c>key = 0 240</c> gives the vacuum figure. This reader takes the
///   vacuum (pressure-zero) key as a single scalar; a pressure-dependent curve is a documented
///   simplification, matching how 021d scopes RCS generally.</description></item>
/// </list>
/// </remarks>
public static class RcsData
{
    /// <summary>Module name confirmed against stock parts.</summary>
    public const string ModuleName = "ModuleRCSFX";

    /// <summary>Literal node name every part module is wrapped in.</summary>
    public const string ModuleNodeName = LiftingSurfaceData.ModuleNodeName;

    /// <summary>Config thrust values are kN; <see cref="RcsEntry.ThrustNewtons"/> is N.</summary>
    public const double KiloNewtonsToNewtons = 1000.0;

    /// <summary>Fallback vacuum Isp (s) when a module declares no <c>atmosphereCurve</c>.</summary>
    public const double DefaultVacuumIspSeconds = 240.0;

    /// <summary>
    /// Per-part RCS data, keyed by <see cref="PartDefinition.JoinKey"/> so a caller can join against the
    /// parts a specific vessel is actually built from. A part with several RCS modules is summed into
    /// one entry. Parts with no RCS module are absent from the result.
    /// </summary>
    public static IReadOnlyDictionary<string, RcsEntry> BuildByPartName(IReadOnlyList<PartDefinition> parts)
    {
        Guard.ThrowIfNull(parts);

        var byName = new Dictionary<string, RcsEntry>(StringComparer.Ordinal);

        foreach (var def in parts)
        {
            var thrust = 0.0;
            string? resource = null;
            var isp = 0.0;
            var found = false;

            foreach (var node in def.SourceNode.Nodes)
            {
                if (!string.Equals(node.Name, ModuleNodeName, StringComparison.Ordinal))
                    continue;

                var names = node.GetValues("name");
                if (names.Count == 0 || !string.Equals(names[0], ModuleName, StringComparison.Ordinal))
                    continue;

                var powerVals = node.GetValues("thrusterPower");
                if (powerVals.Count == 0 || !double.TryParse(
                        powerVals[0],
                        System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture,
                        out var power))
                    continue;

                found = true;
                thrust += power * KiloNewtonsToNewtons;

                var resourceVals = node.GetValues("resourceName");
                resource ??= resourceVals.Count > 0 ? resourceVals[0] : "MonoPropellant";

                if (isp == 0)
                    isp = ReadVacuumIsp(node);
            }

            if (found)
            {
                byName[def.JoinKey] = new RcsEntry(
                    def.JoinKey,
                    thrust,
                    resource ?? "MonoPropellant",
                    isp > 0 ? isp : DefaultVacuumIspSeconds);
            }
        }

        return byName;
    }

    /// <summary>
    /// Vacuum Isp from a module's <c>atmosphereCurve</c>: the value of the key at pressure 0.
    /// Returns 0 when the curve is absent or unparseable, letting the caller apply its own default.
    /// </summary>
    private static double ReadVacuumIsp(ConfigNode module)
    {
        foreach (var child in module.Nodes)
        {
            if (!string.Equals(child.Name, "atmosphereCurve", StringComparison.Ordinal))
                continue;

            foreach (var key in child.GetValues("key"))
            {
                var parts = key.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length < 2)
                    continue;
                if (!double.TryParse(parts[0], System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out var pressure)
                    || pressure != 0)
                    continue;
                if (double.TryParse(parts[1], System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out var isp))
                    return isp;
            }
        }

        return 0;
    }

    /// <summary>RCS thruster data for a single part.</summary>
    public readonly record struct RcsEntry(
        /// <summary>Part name — used to join with CraftAssemblyPart.PartName at runtime.</summary>
        string PartName,
        /// <summary>Total thrust in newtons from this part's RCS module(s).</summary>
        double ThrustNewtons,
        /// <summary>Propellant resource name, e.g. <c>MonoPropellant</c>.</summary>
        string ResourceName,
        /// <summary>Vacuum specific impulse in seconds, for the propellant-drain mass flow.</summary>
        double VacuumIspSeconds);
}
