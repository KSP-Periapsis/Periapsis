// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using Periapsis.Data.Craft;
using Periapsis.Data.Parts;

namespace Periapsis.Sim.Craft;

/// <summary>
/// Parts with a generic open/close animation (cargo and service bays, the inflatable heat shield, docking-port
/// shields, ...) and the state they launch in (plan 193). The state rides on <see cref="DeployState"/> like the
/// panels and legs of plan 111: fraction is the animation position (the saved <c>animTime</c>): 0 is
/// <see cref="DeployPhase.Retracted"/>, 1 is <see cref="DeployPhase.Extended"/>, and the part flies the cube <c>B</c> (0) to
/// <c>A</c> (1). Which pose position 1 is depends on the part: a module with <c>closedPosition = 1</c> (the Mk2/Mk3 bays)
/// is closed there, so for those <c>Extended</c> means closed, which <see cref="ButtonLabel"/> reads from <c>closedPosition</c> (<c>DragCubeBlend.ForAnimateGenericFraction</c>).
/// </summary>
/// <remarks>
/// The scope below is the census result of plan 193 M1 (<c>AnimateGenericCensus193Tests</c>): 19 of the 358 stock
/// parts carry <c>ModuleAnimateGeneric</c>, 18 of them have <c>A</c> and <c>B</c> cubes, and the mapping
/// <c>A</c> = animation time 1, <c>B</c> = time 0 fits every family. <c>[P]</c>: it is read from cube areas and the
/// stock craft's saved <c>animTime</c>, not yet from a shipped-game reading.
/// </remarks>
public static class AnimateGenericDeploy
{
    /// <summary>The module name a part config and a craft file both use (byte-matched data literal).</summary>
    public const string ModuleName = "ModuleAnimateGeneric";

    /// <summary>The craft file's saved animation position, 0..1 (stock craft: 0 x86, 1 x19, 0.15 x1 of 106 blocks).</summary>
    public const string AnimTimeKey = "animTime";

    /// <summary>Config key of a one-shot animation (the inflatable heat shield): it plays once and cannot be reversed.</summary>
    public const string DisableAfterPlayingKey = "disableAfterPlaying";

    /// <summary>Drag-cube labels of the two animation ends (plan 193 M1): <c>A</c> is animation position 1, <c>B</c> is position 0.</summary>
    public const string TimeOneCubeLabel = "A", TimeZeroCubeLabel = "B";

    private const string GrappleModule = "ModuleGrappleNode";
    private const string EngineModulePrefix = "ModuleEngines";

    /// <summary>The part's first <c>ModuleAnimateGeneric</c> block, or null.</summary>
    public static Periapsis.Data.Config.ConfigNode? FindModule(PartDefinition def)
    {
        foreach (var node in def.SourceNode.Nodes)
        {
            if (string.Equals(node.Name, "MODULE", StringComparison.Ordinal)
                && NameOf(node) is { } n && string.Equals(n, ModuleName, StringComparison.Ordinal))
                return node;
        }
        return null;
    }

    /// <summary>True when the part carries a <c>ModuleAnimateGeneric</c> block, whatever else it is.</summary>
    public static bool HasModule(PartDefinition def) => FindModule(def) is not null;

    /// <summary>
    /// True when the part can be opened and closed (plan 193 M2): a <c>ModuleAnimateGeneric</c> block, <c>A</c> and
    /// <c>B</c> cubes, no <c>ModuleEngines*</c> (a thrust reverser would animate without reversing thrust) and no
    /// <c>ModuleGrappleNode</c> (the grapple claw). Decided from the part's data, never from its name. Other
    /// animate-generic parts keep the cube of their saved <c>animTime</c> and have no toggle.
    /// </summary>
    public static bool IsToggleable(PartDefinition def, PartDragCubes? cubes)
    {
        if (FindModule(def) is not { } module)
            return false;
        // Plan 1548: a mod's animate module that says its clip may be played both ways by hand needs no A/B cubes (a mod part has none).
        var manual = IsManualToggle(module);
        if (!manual && (cubes is null
            || !cubes.ByLabel.ContainsKey(TimeOneCubeLabel) || !cubes.ByLabel.ContainsKey(TimeZeroCubeLabel)))
            return false;
        foreach (var node in def.SourceNode.Nodes)
        {
            if (!string.Equals(node.Name, "MODULE", StringComparison.Ordinal) || NameOf(node) is not { } n)
                continue;
            if (n.StartsWith(EngineModulePrefix, StringComparison.Ordinal)
                || string.Equals(n, GrappleModule, StringComparison.Ordinal))
                return false;
        }
        return true;
    }

    /// <summary>
    /// Plan 1548: key a mod's stock-equivalent animate block carries when the mod lets the player play the clip back by hand (the part window button and the action group toggle). Written by
    /// the mod's definition (<c>DMagicScienceModuleDefinition</c>), read here; a byte-matched data literal of this project's own.
    /// </summary>
    public const string ManualToggleKey = "periapsisManualToggle";

    /// <summary>True when the animate block carries <see cref="ManualToggleKey"/> = true.</summary>
    public static bool IsManualToggle(Periapsis.Data.Config.ConfigNode module)
    {
        var values = module.GetValues(ManualToggleKey);
        return values is { Count: > 0 } && string.Equals(values[0].Trim(), "true", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>True when the part is a grapple claw (<c>ModuleGrappleNode</c>); its animate module is the arming animation (plan 531).</summary>
    public static bool IsGrapple(PartDefinition def)
    {
        foreach (var node in def.SourceNode.Nodes)
        {
            if (string.Equals(node.Name, "MODULE", StringComparison.Ordinal)
                && NameOf(node) is { } n && string.Equals(n, GrappleModule, StringComparison.Ordinal))
                return true;
        }
        return false;
    }

    /// <summary>
    /// Plan 531: a grapple claw with its arming animation (<c>ModuleAnimateGeneric</c>: Arm, Disarm, Toggle Arming). Armed is animation position 1;
    /// the claw launches shielded (position 0). Needs no drag cubes: the flight window shows Arm / Disarm and an action group toggles it.
    /// </summary>
    public static bool IsArmable(PartDefinition def) => IsGrapple(def) && FindModule(def) is not null;

    /// <summary>True when an armable claw's state is armed: only an armed claw latches onto what it bumps into (plan 531).</summary>
    public static bool IsArmed(DeployState state) => state.Phase is DeployPhase.Extended;

    /// <summary>
    /// Plan 521: true when the part's editor window offers an open / close choice for the launch state: <see cref="IsToggleable"/> without the drag-cube condition (the editor has no
    /// cubes), and not a one-shot part (the inflatable shield cannot start spent).
    /// </summary>
    public static bool IsEditorOpenable(PartDefinition def)
    {
        if (FindModule(def) is null)
            return false; // plan 529: a one-shot part is openable in the editor too (owner decision); only flight spends it
        foreach (var node in def.SourceNode.Nodes)
        {
            if (!string.Equals(node.Name, "MODULE", StringComparison.Ordinal) || NameOf(node) is not { } n)
                continue;
            if (n.StartsWith(EngineModulePrefix, StringComparison.Ordinal)
                || string.Equals(n, GrappleModule, StringComparison.Ordinal))
                return false;
        }
        return true;
    }

    /// <summary>True when the animation plays once only (<c>disableAfterPlaying = true</c>): it never closes again.</summary>
    public static bool IsOneShot(PartDefinition def)
    {
        var values = FindModule(def)?.GetValues(DisableAfterPlayingKey);
        return values is { Count: > 0 } && string.Equals(values[0].Trim(), "true", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Config keys of the two button names and the action-group name of the module (byte-matched data literals).</summary>
    public const string StartEventKey = "startEventGUIName", EndEventKey = "endEventGUIName", ActionNameKey = "actionGUIName", ClosedPositionKey = "closedPosition";

    /// <summary>The words a button uses when the module names none (plan 477).</summary>
    public const string DefaultOpenLabel = "Open", DefaultCloseLabel = "Close";

    /// <summary>The animation position at which the part is closed (<c>closedPosition</c>, 0 when absent: the Mk2/Mk3 bays are closed at 1).</summary>
    public static double ClosedPositionOf(PartDefinition def)
    {
        var values = FindModule(def)?.GetValues(ClosedPositionKey);
        return values is { Count: > 0 } && double.TryParse(values[0].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var p) ? p : 0.0;
    }

    /// <summary>
    /// What the part window's one button says (plan 477): the module's <c>startEventGUIName</c> (Deploy, Open) while the part is closed, its <c>endEventGUIName</c> (Close, Retract) while it is open,
    /// the neutral words when the module names none. <paramref name="atFullTime"/> is the deploy state at animation position 1 (<see cref="DeployPhase.Extended"/> or on its way there). The module's
    /// <c>actionGUIName</c> ("Toggle Cover") names the action in the action-group editor and never appears on this button.
    /// </summary>
    public static string ButtonLabel(PartDefinition def, bool atFullTime)
    {
        var module = FindModule(def);
        var closed = ClosedPositionOf(def) >= 0.5 ? atFullTime : !atFullTime;
        var key = closed ? StartEventKey : EndEventKey;
        var named = module?.GetValues(key);
        if (named is { Count: > 0 } && Periapsis.Data.Localization.LocalizationDictionary.GuiText(named[0]) is { } text)
            return text; // plan 485: a localization key is resolved through the install's dictionary
        return closed ? DefaultOpenLabel : DefaultCloseLabel;
    }

    /// <summary>The module's <c>actionGUIName</c> for the action-group editor, or <paramref name="fallback"/> when it has none.</summary>
    public static string ActionLabel(PartDefinition def, string fallback)
    {
        var named = FindModule(def)?.GetValues(ActionNameKey);
        return named is { Count: > 0 } && Periapsis.Data.Localization.LocalizationDictionary.GuiText(named[0]) is { } text ? text : fallback;
    }

    /// <summary>
    /// The saved <c>animTime</c> of a craft part's <c>ModuleAnimateGeneric</c> block, clamped to 0..1, or null when it
    /// has none. The first block with the key wins.
    /// </summary>
    public static double? ReadAnimTime(CraftPart part)
    {
        foreach (var node in part.ChildNodes)
        {
            if (!string.Equals(node.Name, "MODULE", StringComparison.Ordinal)
                || NameOf(node) is not { } n || !string.Equals(n, ModuleName, StringComparison.Ordinal))
                continue;
            var values = node.GetValues(AnimTimeKey);
            if (values.Count > 0
                && double.TryParse(values[0].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var t)
                && !double.IsNaN(t) && !double.IsInfinity(t))
                return System.Math.Clamp(t, 0.0, 1.0);
        }
        return null;
    }

    /// <summary>
    /// The deploy state for a saved animation position (plan 193 M2). 0 is <see cref="DeployPhase.Retracted"/> and 1
    /// <see cref="DeployPhase.Extended"/>. A position in between: a toggleable part settles at the nearer end (the
    /// part window offers open and close, and a half-open bay with no way to rest there would only mislead; 0.5 and
    /// above counts as open), while a part with no toggle keeps the exact fraction as <see cref="DeployPhase.Extending"/>
    /// paused at that progress, which the session never steps, so it flies the cube of its saved <c>animTime</c>.
    /// </summary>
    public static DeployState StateForAnimTime(double animTime, bool toggleable)
    {
        const double End = 1e-9;
        var t = System.Math.Clamp(animTime, 0.0, 1.0);
        if (t <= End)
            return new DeployState(DeployPhase.Retracted, 0.0);
        if (t >= 1.0 - End)
            return new DeployState(DeployPhase.Extended, 1.0);
        if (toggleable)
            return t >= 0.5 ? new DeployState(DeployPhase.Extended, 1.0) : new DeployState(DeployPhase.Retracted, 0.0);
        return new DeployState(DeployPhase.Extending, t);
    }

    /// <summary>The animation position a deploy state writes back to a craft file: its fraction toward extended.</summary>
    public static double AnimTimeOf(DeployState state) => state.FractionTowardExtended;

    private static string? NameOf(Periapsis.Data.Config.ConfigNode node)
    {
        var names = node.GetValues("name");
        return names.Count == 0 ? null : names[0].Trim();
    }
}
