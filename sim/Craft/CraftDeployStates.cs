using System.Globalization;
using Periapsis.Data.Craft;
using Periapsis.Data.Parts;

namespace Periapsis.Sim.Craft;

/// <summary>
/// Launch deploy states read from a craft file (plan 074 follow-up). A craft saves each wheel's
/// deployment in its <c>ModuleWheelDeployment</c> block: <c>stateString = Deployed | Retracted</c>
/// and <c>position = 1 | 0</c>. Over the stock ships, 39 of 129 such blocks are saved retracted, so
/// 072c's blanket "legs and gear start extended" launched a craft built with its gear up with the
/// gear down.
/// </summary>
public static class CraftDeployStates
{
    /// <summary>The module whose state a craft saves for legs and gear.</summary>
    public const string WheelDeploymentModule = "ModuleWheelDeployment";

    /// <summary>True for a wheel part that deploys: a landing leg or retractable gear.</summary>
    public static bool IsDeployableWheel(WheelSpec spec) => spec.Kind == WheelKind.Leg || spec.Deployable;

    /// <summary>
    /// State a leg or gear part starts in when nothing saved one (owner's decision, 2026-10-06):
    /// landing legs retracted, wheeled landing gear extended.
    /// </summary>
    public static DeployState LaunchDefault(WheelSpec spec) =>
        spec.Kind == WheelKind.Leg
            ? new DeployState(DeployPhase.Retracted, 0.0)
            : new DeployState(DeployPhase.Extended, 1.0);

    /// <summary>
    /// Launch deploy states for a craft: the saved state where the craft has one (<see cref="Read"/>),
    /// otherwise <see cref="LaunchDefault"/> for every leg and gear part.
    /// </summary>
    public static IReadOnlyDictionary<string, DeployState> ForLaunch(
        CraftDocument craft,
        IReadOnlyList<CraftAssemblyPart> parts,
        IReadOnlyDictionary<string, PartDefinition> catalogue)
    {
        var result = new Dictionary<string, DeployState>(Read(craft), StringComparer.Ordinal);
        foreach (var p in parts)
        {
            if (result.ContainsKey(p.PartInstanceId) || p.PartName is null
                || !catalogue.TryGetValue(p.PartName, out var def)
                || !WheelPartData.TryParseWheel(def, out var spec) || !IsDeployableWheel(spec))
                continue;
            result[p.PartInstanceId] = LaunchDefault(spec);
        }
        return result;
    }

    /// <summary>
    /// Per part instance id, the saved wheel deployment state. Parts without a
    /// <c>ModuleWheelDeployment</c> block, or with no readable state, are absent (the session's
    /// launch default then applies). A non-empty <c>stateString</c> wins; otherwise
    /// <c>position</c> ≥ 0.5 reads as deployed. [P]: on the stock ships both agree wherever both
    /// are set, and <c>stateString</c> is empty on 34 blocks, all with <c>position = 1</c>.
    /// </summary>
    public static IReadOnlyDictionary<string, DeployState> Read(CraftDocument craft)
    {
        var result = new Dictionary<string, DeployState>(StringComparer.Ordinal);
        foreach (var part in craft.Parts)
        {
            foreach (var node in part.ChildNodes)
            {
                if (!string.Equals(node.Name, "MODULE", StringComparison.Ordinal))
                    continue;
                var names = node.GetValues("name");
                if (names.Count == 0 || !string.Equals(names[0].Trim(), WheelDeploymentModule, StringComparison.Ordinal))
                    continue;

                bool? deployed = null;
                var state = node.GetValues("stateString");
                if (state.Count > 0)
                {
                    var s = state[0].Trim();
                    if (string.Equals(s, "Deployed", StringComparison.OrdinalIgnoreCase))
                        deployed = true;
                    else if (string.Equals(s, "Retracted", StringComparison.OrdinalIgnoreCase))
                        deployed = false;
                }
                if (deployed is null)
                {
                    var pos = node.GetValues("position");
                    if (pos.Count > 0 && double.TryParse(pos[0].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var p))
                        deployed = p >= 0.5;
                }

                if (deployed is bool d)
                    result[part.PartValue] = d
                        ? new DeployState(DeployPhase.Extended, 1.0)
                        : new DeployState(DeployPhase.Retracted, 0.0);
                break;
            }
        }
        return result;
    }
}
