using Periapsis.Data.Config;

namespace Periapsis.Data.Parts;

/// <summary>
/// Parsed parachute module data from a <see cref="PartDefinition"/> — read from its <c>MODULE</c> child
/// nodes in <see cref="PartDefinition.SourceNode"/>. Keyed by part name like <see cref="LiftingSurfaceData"/>.
/// </summary>
/// <remarks>
/// Read from the reference install's part files (measured 2026-09-26; key names are the evidence,
/// their meanings are readings with the labels below):
/// <list type="bullet">
///   <item><description><b>Module name:</b> <c>ModuleParachute</c> — the five stock chutes
///   (<c>parachuteSingle</c>, <c>parachuteLarge</c>, <c>parachuteRadial</c>, <c>radialDrogue</c>,
///   <c>parachuteDrogue</c>) all carry this module.</description></item>
///   <item><description><b>Key values:</b>
///   <list type="bullet">
///     <item><c>minAirPressureToOpen</c>: 0.04 atm (main) or 0.02 atm (drogue); pressure above which
///     a staged chute opens [P].</item>
///     <item><c>deployAltitude</c>: 1000 m (main) or 2500 m (drogue); height above ground at which
///     semi-deployed → fully deployed [P].</item>
///     <item><c>semiDeploymentSpeed</c>: 0.5 s⁻¹; rate of stowed → semi transition [H].</item>
///     <item><c>deploymentSpeed</c>: 0.12 s⁻¹ (main) or 0.16667 s⁻¹ (drogue); rate of semi → full [H].</item>
///     <item><c>autoCutSpeed</c>: 0.5 m/s; speed below which a landed chute cuts [P].</item>
///   </list>
///   </item>
/// </list>
/// </remarks>
public sealed class ParachuteData
{
    /// <summary>
    /// Build a part-name-keyed join over all given part definitions. Each definition is inspected for
    /// a <c>MODULE</c> node whose <c>name</c> matches <see cref="ModuleName"/>; if found, the module's
    /// deployment keys are extracted.
    /// Returns the joined data plus a corpus count of matched vs total parts with MODULE nodes.
    /// </summary>
    public static ParachuteData Build(IReadOnlyList<PartDefinition> parts)
    {
        Guard.ThrowIfNull(parts);

        var entries = new List<ParachuteEntry>();
        var totalModules = 0;

        foreach (var def in parts)
        {
            if (TryParse(def, out var entry) && entry is not null)
                entries.Add(entry.Value);
        }

        // Count how many PARTs have at least one MODULE node (denominator for corpus-wide reporting).
        foreach (var def in parts)
        {
            foreach (var node in def.SourceNode.Nodes)
            {
                if (string.Equals(node.Name, ModuleNodeName, StringComparison.Ordinal))
                {
                    totalModules++;
                    break;
                }
            }
        }

        return new ParachuteData(entries, totalModules);
    }

    private static bool TryParse(PartDefinition part, out ParachuteEntry? entry)
    {
        Guard.ThrowIfNull(part);

        foreach (var node in part.SourceNode.Nodes)
        {
            if (!string.Equals(node.Name, ModuleNodeName, StringComparison.Ordinal))
                continue;

            var names = node.GetValues("name");
            if (names.Count == 0 || !string.Equals(names[0], ModuleName, StringComparison.Ordinal))
                continue;

            // Parse deployment keys: all required for a valid entry.
            if (!TryParseDouble(node, "minAirPressureToOpen", out var minPressure)
                || !TryParseDouble(node, "deployAltitude", out var deployAlt)
                || !TryParseDouble(node, "semiDeploymentSpeed", out var semiSpeed)
                || !TryParseDouble(node, "deploymentSpeed", out var fullSpeed)
                || !TryParseDouble(node, "autoCutSpeed", out var cutSpeed))
            {
                entry = null;
                return false;
            }

            entry = new ParachuteEntry(
                PartName: part.JoinKey,
                MinAirPressureToOpen: minPressure,
                DeployAltitude: deployAlt,
                SemiDeploymentSpeed: semiSpeed,
                DeploymentSpeed: fullSpeed,
                AutoCutSpeed: cutSpeed);
            return true;
        }

        entry = null;
        return false;
    }

    private static bool TryParseDouble(Config.ConfigNode node, string key, out double value)
    {
        var values = node.GetValues(key);
        if (values.Count == 0)
        {
            value = 0;
            return false;
        }
        return double.TryParse(values[0], System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture, out value);
    }

    /// <summary>Module name confirmed against the reference install.</summary>
    public const string ModuleName = "ModuleParachute";

    /// <summary>
    /// Literal node name every part module is wrapped in (<c>MODULE { name = ... }</c>).
    /// </summary>
    public const string ModuleNodeName = "MODULE";

    /// <summary>All parts that carry a <c>ModuleParachute</c> module.</summary>
    public IReadOnlyList<ParachuteEntry> Entries => _entries;

    /// <summary>Total PARTs inspected that carry at least one <c>MODULE</c> node.</summary>
    public int TotalModuleParts => _totalModuleParts;

    private readonly List<ParachuteEntry> _entries;
    private readonly int _totalModuleParts;

    private ParachuteData(IReadOnlyList<ParachuteEntry> entries, int totalModuleParts)
    {
        _entries = entries.ToList();
        _totalModuleParts = totalModuleParts;
    }
}

/// <summary>Parsed <c>ModuleParachute</c> keys for one part (plan 050).</summary>
/// <param name="PartName">Part name, keyed exactly like <c>CraftAssemblyPart.PartName</c>.</param>
/// <param name="MinAirPressureToOpen">Ambient pressure (atm) at or above which an armed chute opens (semi-deploys) [P].</param>
/// <param name="DeployAltitude">Height above ground (m) at or below which a semi-deployed chute fully deploys [P].</param>
/// <param name="SemiDeploymentSpeed">Rate of the packed → semi-deployed transition, fraction per second [H].</param>
/// <param name="DeploymentSpeed">Rate of the semi-deployed → fully deployed transition, fraction per second [H].</param>
/// <param name="AutoCutSpeed">Speed (m/s) below which a landed chute is cut [P].</param>
public readonly record struct ParachuteEntry(
    string PartName,
    double MinAirPressureToOpen,
    double DeployAltitude,
    double SemiDeploymentSpeed,
    double DeploymentSpeed,
    double AutoCutSpeed);
