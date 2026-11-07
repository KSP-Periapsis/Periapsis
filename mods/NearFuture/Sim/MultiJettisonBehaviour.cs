// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using Periapsis.Data.Config;
using Periapsis.Data.Parts.Modules;

namespace Periapsis.Mod.NearFuture;

/// <summary>
/// Plan 1534: <c>ModuleMultiJettison</c>, the module of the Near Future Electrical fission reactors that throws off their aeroshell panels. Provenance <b>[H]</b>: the keys are the shipped configs' (<c>fairingTransformName</c>,
/// <c>fairingTotalMass</c> in tonnes, <c>jettisonDirection</c> in the part's own axes, <c>jettisonForce</c>); no published source of the module was found, so the rule is read from the key names: the named transforms
/// (all objects of that name) leave together as a debris piece of the stated mass, pushed along the direction. The push strength is a design value (<see cref="ObjectJettisonSpec.MetresPerSecondPerForce"/>).
/// The part is offered to the stage list dimmed (staging is the player's choice) and has a "Jettison panels" part action; the generic debris spawn does the rest (<c>DemoFreePlaySession.ReleaseObjects</c>).
/// </summary>
public sealed class MultiJettisonBehaviour : ModuleBehaviourDefinition
{
    /// <summary>The module name.</summary>
    public const string ModuleName = "ModuleMultiJettison";

    /// <inheritdoc />
    public override string Name => ModuleName;

    /// <inheritdoc />
    public override ObjectJettisonSpec? ObjectJettison(ConfigNode module)
    {
        if (ModuleBehaviourRegistry.Text(module, "fairingTransformName") is not { } names)
            return null;
        var list = names.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (list.Length == 0)
            return null;
        double x = 0, y = 0, z = -1;
        if (ModuleBehaviourRegistry.Text(module, "jettisonDirection") is { } dir)
        {
            var parts = dir.Split(',', StringSplitOptions.TrimEntries);
            if (parts.Length == 3
                && double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var px)
                && double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var py)
                && double.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out var pz)
                && double.IsFinite(px) && double.IsFinite(py) && double.IsFinite(pz))
                (x, y, z) = (px, py, pz);
        }
        var mass = ModuleBehaviourRegistry.Number(module, "fairingTotalMass", 0.0);
        if (mass <= 0.0)
            return null;
        return new ObjectJettisonSpec(list, mass, x, y, z, ModuleBehaviourRegistry.Number(module, "jettisonForce", 1.0));
    }
}
