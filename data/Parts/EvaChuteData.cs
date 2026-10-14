// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Config;

namespace Periapsis.Data.Parts;

/// <summary>
/// The <c>ModuleEvaChute</c> keys of a person outside (plan 196). Read from the first part named <c>kerbalEVA*</c>
/// (ordinal order) that carries the module; the plan 196 census (<c>EvaChuteCensus196Tests</c>) found the module identical on all
/// four full EVA variants and absent from the plain <c>kerbalEVA</c> stub. No value is chosen here: every number is read.
/// </summary>
/// <remarks>
/// Key names are the evidence; what each means is a reading. Open phases, thresholds and rates use the same readings as
/// <see cref="ParachuteEntry"/> (plan 050): <c>minAirPressureToOpen</c> atm <c>[P]</c>, <c>deployAltitude</c> m above ground <c>[P]</c>,
/// <c>semiDeploymentSpeed</c>/<c>deploymentSpeed</c> fraction per second <c>[H]</c>, <c>autoCutSpeed</c> m/s <c>[P]</c>. The three
/// <c>*Drag</c> keys are the module's own drag figures and equal the keys of <c>parachuteLarge</c>, <c>parachuteSingle</c> and
/// <c>parachuteRadial</c> (measured, <c>EvaChuteDataTests</c>). The <c>evaChute</c> cargo part's own cube set is one <c>Default</c> cube
/// (the packed item, ~0.04 m^2 faces), not a canopy, so the open canopy flies the <see cref="CanopyCubePartName"/> <c>PACKED</c>/
/// <c>SEMIDEPLOYED</c>/<c>DEPLOYED</c> set through the stock chute blend <c>[H]</c> (the plan 196 choice: "the same size class as the
/// stock single chute"). The drag keys themselves are kept for the record and are not used by the flight model.
/// </remarks>
/// <param name="SourcePartName">The part the keys were read from.</param>
/// <param name="StowedDrag"><c>stowedDrag</c>.</param>
/// <param name="SemiDeployedDrag"><c>semiDeployedDrag</c>.</param>
/// <param name="FullyDeployedDrag"><c>fullyDeployedDrag</c>.</param>
/// <param name="MinAirPressureToOpen"><c>minAirPressureToOpen</c>, atm.</param>
/// <param name="DeployAltitude"><c>deployAltitude</c>, m.</param>
/// <param name="DeploymentSpeed"><c>deploymentSpeed</c>, fraction per second.</param>
/// <param name="SemiDeploymentSpeed"><c>semiDeploymentSpeed</c>, fraction per second.</param>
/// <param name="AutoCutSpeed"><c>autoCutSpeed</c>, m/s.</param>
/// <param name="CanopyMaxTempKelvin"><c>chuteMaxTemp</c>, K.</param>
public readonly record struct EvaChuteSpec(
    string SourcePartName,
    double StowedDrag,
    double SemiDeployedDrag,
    double FullyDeployedDrag,
    double MinAirPressureToOpen,
    double DeployAltitude,
    double DeploymentSpeed,
    double SemiDeploymentSpeed,
    double AutoCutSpeed,
    double CanopyMaxTempKelvin)
{
    /// <summary>Part-name prefix of the person-outside parts (a byte-matched data literal).</summary>
    public const string EvaPartPrefix = "kerbalEVA";

    /// <summary>The module name (a byte-matched data literal).</summary>
    public const string ModuleName = "ModuleEvaChute";

    /// <summary>The cargo part carried in the person's pack (a byte-matched data literal); names the entry <see cref="ToParachuteEntry"/> makes.</summary>
    public const string CanopyPartName = "evaChute";

    /// <summary>The stock part whose chute cube set the open canopy flies with (a byte-matched data literal; the choice is <c>[H]</c>).</summary>
    public const string CanopyCubePartName = "parachuteSingle";

    /// <summary>The same deployment keys as a stock chute's, so the shared state machine runs unchanged.</summary>
    public ParachuteEntry ToParachuteEntry() => new(
        PartName: CanopyPartName,
        MinAirPressureToOpen: MinAirPressureToOpen,
        DeployAltitude: DeployAltitude,
        SemiDeploymentSpeed: SemiDeploymentSpeed,
        DeploymentSpeed: DeploymentSpeed,
        AutoCutSpeed: AutoCutSpeed,
        CanopyMaxTempKelvin: CanopyMaxTempKelvin);

    /// <summary>
    /// The module's keys from the first <c>kerbalEVA*</c> part that has them; false when none does or a key is missing or
    /// unparsable.
    /// </summary>
    public static bool TryRead(IReadOnlyList<PartDefinition> parts, out EvaChuteSpec spec)
    {
        Guard.ThrowIfNull(parts);
        spec = default;
        var candidates = parts
            .Where(p => p.Name.StartsWith(EvaPartPrefix, StringComparison.Ordinal))
            .OrderBy(p => p.Name, StringComparer.Ordinal);
        foreach (var part in candidates)
        {
            foreach (var node in part.SourceNode.Nodes)
            {
                if (!string.Equals(node.Name, "MODULE", StringComparison.Ordinal))
                    continue;
                var names = node.GetValues("name");
                if (names.Count == 0 || !string.Equals(names[0], ModuleName, StringComparison.Ordinal))
                    continue;
                if (Get(node, "stowedDrag", out var stowed) && Get(node, "semiDeployedDrag", out var semi)
                    && Get(node, "fullyDeployedDrag", out var full) && Get(node, "minAirPressureToOpen", out var pressure)
                    && Get(node, "deployAltitude", out var altitude) && Get(node, "deploymentSpeed", out var speed)
                    && Get(node, "semiDeploymentSpeed", out var semiSpeed) && Get(node, "autoCutSpeed", out var cut)
                    && Get(node, "chuteMaxTemp", out var maxTemp))
                {
                    spec = new EvaChuteSpec(part.Name, stowed, semi, full, pressure, altitude, speed, semiSpeed, cut, maxTemp);
                    return true;
                }
            }
        }
        return false;
    }

    private static bool Get(ConfigNode node, string key, out double value)
    {
        value = 0;
        var values = node.GetValues(key);
        return values.Count > 0 && double.TryParse(values[0], System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture, out value);
    }
}
