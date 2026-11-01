// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;

namespace Periapsis.Sim.Craft;

/// <summary>
/// Crossfeed through a part (plan 634): a part with a <c>ModuleToggleCrossfeed</c> module (decouplers, structural pylons) lets fuel flow through it when its
/// crossfeed is on, so the engines on one side can draw the tanks on the other. The state is the craft's or the save's <c>crossfeedStatus</c>; when the file
/// says nothing it is the module's own config <c>crossfeedStatus</c> (false on every stock part with the toggle, so a newly placed decoupler blocks fuel as in the original).<c>[P]</c>: the toggle's two config flags, <c>toggleEditor</c> and <c>toggleFlight</c>, say where the player may change it.
/// </summary>
public static class PartCrossfeed
{
    /// <summary>The module's name in a part config and in a craft.</summary>
    public const string ModuleName = "ModuleToggleCrossfeed";

    /// <summary>The part's toggle module, or null when it has none.</summary>
    public static Periapsis.Data.Config.ConfigNode? ModuleOf(PartDefinition? definition) =>
        definition is null ? null : InventoryParts.FindModule(definition, ModuleName);

    /// <summary>True when the part has a crossfeed toggle at all.</summary>
    public static bool HasToggle(PartDefinition? definition) => ModuleOf(definition) is not null;

    /// <summary>True when the player may toggle it in the editor (<c>toggleEditor</c>, default true).</summary>
    public static bool CanToggleInEditor(PartDefinition? definition) => Flag(ModuleOf(definition), "toggleEditor");

    /// <summary>True when the player may toggle it in flight (<c>toggleFlight</c>, default true).</summary>
    public static bool CanToggleInFlight(PartDefinition? definition) => Flag(ModuleOf(definition), "toggleFlight");

    private static bool Flag(Periapsis.Data.Config.ConfigNode? module, string key)
    {
        if (module is null)
            return false;
        var values = module.GetValues(key);
        return values.Count == 0 || !bool.TryParse(values[0].Trim(), out var on) || on;
    }

    /// <summary>The part config's default: the toggle module's own <c>crossfeedStatus</c> (every stock part with the toggle says false), false when the key is absent.</summary>
    public static bool DefaultOf(PartDefinition definition)
    {
        var values = ModuleOf(definition)?.GetValues("crossfeedStatus");
        return values is { Count: > 0 } && bool.TryParse(values[0].Trim(), out var on) && on;
    }

    /// <summary>
    /// The decoupler part names of a session (the edges the feed sections are cut at), carrying the names whose crossfeed is on by the part config's default: a part of a
    /// saved vessel that says nothing about crossfeed (a save from before the toggle existed) takes it from here. Still an ordinary name set to everything else.
    /// </summary>
    public sealed class DecouplerNameSet : HashSet<string>
    {
        /// <summary>Builds the set from the decoupler definitions; the names of those that have the toggle and a default of on are also in <see cref="CrossFeedByDefault"/>.</summary>
        public DecouplerNameSet(IEnumerable<PartDefinition> decouplers) : base(StringComparer.Ordinal)
        {
            foreach (var def in decouplers)
            {
                Add(def.JoinKey);
                if (EffectiveOf(def, null) == true)
                    CrossFeedByDefault.Add(def.JoinKey);
            }
        }

        /// <summary>Decoupler names that have the toggle and whose config default is on.</summary>
        public HashSet<string> CrossFeedByDefault { get; } = new(StringComparer.Ordinal);
    }

    /// <summary>True when fuel flows through <paramref name="part"/>: its own state, else the default of its name in <paramref name="decouplers"/> when that is a <see cref="DecouplerNameSet"/>.</summary>
    public static bool FlowsThrough(CraftAssemblyPart part, HashSet<string>? decouplers) =>
        part.CrossFeed ?? (decouplers is DecouplerNameSet set && part.PartName is { } name && set.CrossFeedByDefault.Contains(name));

    /// <summary>
    /// The crossfeed a part carries into a craft assembly: the file's value, else the config default, for a part with the toggle; null for a part with none
    /// (it keeps the plain rule, a decoupler cuts the fuel). An unknown part (no definition) keeps whatever the file said.
    /// </summary>
    public static bool? EffectiveOf(PartDefinition? definition, bool? fileValue)
    {
        if (definition is null)
            return fileValue;
        if (HasToggle(definition))
            return fileValue ?? DefaultOf(definition);
        // Plan 930: a decoupler with no toggle takes the part's own fuelCrossFeed (the original's default is true). The stock decouplers and
        // separators say False, so they cut the feed; the engine plates say nothing, so fuel runs from the tank above to the engines below.
        if (Periapsis.Sim.Presentation.PartStagingEligibility.IsDecouplerOrClamp(definition) && PartFuelCrossFeedConfig(definition))
            return true;
        return null;
    }

    private static bool PartFuelCrossFeedConfig(PartDefinition definition)
    {
        var values = definition.SourceNode.GetValues("fuelCrossFeed");
        return values.Count == 0 || !bool.TryParse(values[0].Trim(), out var on) || on;
    }
}
