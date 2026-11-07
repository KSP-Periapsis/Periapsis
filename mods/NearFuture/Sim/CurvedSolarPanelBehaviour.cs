// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Config;
using Periapsis.Data.Parts;
using Periapsis.Data.Parts.Modules;

namespace Periapsis.Mod.NearFuture;

/// <summary>
/// <c>ModuleCurvedSolarPanel</c> of Near Future Solar (plan 1395, <b>[P]</b>): the module is a solar panel whose rated output is <c>TotalEnergyRate</c> and which may deploy. Source of the rule: the mod's
/// published code (MIT), https://github.com/post-kerbin-mining-corporation/NearFutureSolar/blob/master/Source/ModuleCurvedSolarPanel.cs, read as text on 2026-11-02; no binary was opened.
/// What that code does: <c>TotalEnergyRate</c> (default 5) is shared over the panel's transforms; each transform gives <c>max(0, cos(angle between its forward axis and the sun))</c> of its share; the sum
/// is scaled by (home distance / vessel distance) squared and added to the part's <c>ResourceName</c>; nothing is made while the panel is not extended (when <c>Deployable</c>); the stock-panel
/// atmosphere and temperature factors are absent. This definition maps it to the stock panel: <c>chargeRate = TotalEnergyRate</c>, <c>animationName = DeployAnimation</c> when <c>Deployable</c>, no sun
/// tracking (the curve of the transforms is the whole "tracking"), so the vessel's sun cosine, inverse-square distance scale and body shadow are the stock ones.
/// <para>
/// <b>[H] gap:</b> the mod averages the cosine over the model's panel transforms; the engine does not read model transforms here, so the panel faces along the part's stock fixed-panel axis, which
/// is the right output when the panel's own axis points at the sun and overstates a curved array seen edge-on. The panel-transform fan is a follow-up (needs the model's transform forwards).
/// </para>
/// </summary>
public sealed class CurvedSolarPanelBehaviour : ModuleBehaviourDefinition
{
    /// <summary>The module name.</summary>
    public const string ModuleName = "ModuleCurvedSolarPanel";

    /// <inheritdoc />
    public override string Name => ModuleName;

    /// <summary>Plan 1397, 1533: the transforms of the panel's array, whose forwards the core reads from the model (<see cref="PanelTransformFan"/>).</summary>
    public override string? PanelTransformName(ConfigNode module) => ModuleBehaviourRegistry.Text(module, "PanelTransformName");

    /// <inheritdoc />
    public override IReadOnlyList<ConfigNode> StockEquivalents(ConfigNode module)
    {
        var rate = ModuleBehaviourRegistry.Number(module, "TotalEnergyRate", 5.0); // KSPField default 5 in the published code
        var stock = new ConfigNode("MODULE");
        stock.Add(new ConfigPair("name", SolarPanelData.ModuleNameDeployable));
        stock.Add(new ConfigPair("resourceName", ModuleBehaviourRegistry.Text(module, "ResourceName") ?? "ElectricCharge"));
        stock.Add(new ConfigPair(SolarPanelData.KeyChargeRate, rate.ToString("R", System.Globalization.CultureInfo.InvariantCulture)));
        stock.Add(new ConfigPair(SolarPanelData.KeyIsTracking, "False"));
        if (ModuleBehaviourRegistry.Bool(module, "Deployable", false) && ModuleBehaviourRegistry.Text(module, "DeployAnimation") is { } animation)
            stock.Add(new ConfigPair(SolarPanelData.KeyAnimationName, animation));
        stock.SourceFile = module.SourceFile;
        return new[] { stock };
    }
}
