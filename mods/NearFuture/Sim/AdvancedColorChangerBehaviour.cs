// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Config;
using Periapsis.Data.Parts;
using Periapsis.Data.Parts.Modules;

namespace Periapsis.Mod.NearFuture;

/// <summary>
/// <c>ModuleAdvancedColorChanger</c> of Near Future Spacecraft (plan 1452, <b>[P]</b>: the mod's published source, <c>NearFutureSpacecraft/Source/NearFutureUtils/ModuleAdvancedColorChanger.cs</c>, read as text;
/// the one shipped use is the cabin lights of <c>command-25-1</c>). It is the stock colour changer with a list of transforms to colour: a position 0..1 moves toward its goal at <c>animRate</c> per second, the
/// goal follows a toggle (<c>animState</c>, an action in <c>defaultActionGroup</c>), and the colour comes from the three curves on <c>shaderProperty</c>. A module that drives the emissive colour from the
/// <c>Light</c> group is therefore written as the stock <c>ModuleColorChanger</c> beside it, so the cabin light switch (the U key), its action and its colour follow the stock cabin lights unchanged.
/// <para><b>[H] gap:</b> <c>includedTransformList</c> is not read: the stock changer colours every emissive surface of the part (the shipped pod's list names the one model object that has them). A module on another
/// property or action group has no stock equivalent and stays inert.</para>
/// </summary>
public sealed class AdvancedColorChangerBehaviour : ModuleBehaviourDefinition
{
    /// <summary>The module name.</summary>
    public const string ModuleName = "ModuleAdvancedColorChanger";

    /// <inheritdoc />
    public override string Name => ModuleName;

    /// <inheritdoc />
    public override IReadOnlyList<ConfigNode> StockEquivalents(ConfigNode module)
    {
        if (!string.Equals(ModuleBehaviourRegistry.Text(module, "shaderProperty"), ColorChangerSpec.EmissiveProperty, StringComparison.Ordinal)
            || !string.Equals(ModuleBehaviourRegistry.Text(module, "defaultActionGroup"), ColorChangerSpec.LightGroup, StringComparison.OrdinalIgnoreCase))
            return Array.Empty<ConfigNode>();
        var stock = new ConfigNode("MODULE");
        stock.Add(new ConfigPair("name", ColorChangerSpec.ModuleName));
        stock.Add(new ConfigPair("shaderProperty", ColorChangerSpec.EmissiveProperty));
        stock.Add(new ConfigPair("defaultActionGroup", ColorChangerSpec.LightGroup));
        if (ModuleBehaviourRegistry.Text(module, "animRate") is { } rate)
            stock.Add(new ConfigPair("animRate", rate));
        foreach (var child in module.Nodes)
            if (child.Name is "redCurve" or "greenCurve" or "blueCurve" or "alphaCurve")
                stock.Add(child);
        stock.SourceFile = module.SourceFile;
        return new[] { stock };
    }
}
