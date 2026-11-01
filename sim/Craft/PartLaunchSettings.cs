// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using Periapsis.Data.Craft;

namespace Periapsis.Sim.Craft;

/// <summary>
/// Per-part launch settings a player can configure in the editor (plan 075).
/// Immutable; equality by value. Unset fields mean "the part's default" so existing
/// drafts and craft files are unchanged.
/// </summary>
public readonly record struct PartLaunchSettings
{
    /// <summary>Deploy choice for deployable parts (legs, gear, panels, antennas, radiators).</summary>
    public DeployChoice Deploy { get; init; }

    /// <summary>
    /// Per-resource fill amounts (resource name → amount). Null means "all full" (use definition
    /// maxAmount). A resource absent from the dictionary but present in the definition uses the
    /// definition's amount (full by default).
    /// </summary>
    public IReadOnlyDictionary<string, double>? ResourceFills { get; init; }

    /// <summary>
    /// Engine thrust limit (0–1). Null means 100% (no limit). Stored as a fraction, not a percentage.
    /// </summary>
    public double? ThrustLimit { get; init; }

    /// <summary>
    /// A resource converter (fuel cell) starts running (plan 195): the craft's <c>IsActivated = True</c>. False is the
    /// default and what stock craft save.
    /// </summary>
    public bool ConverterOn { get; init; }

    /// <summary>A command part starts hibernating (plan 197): the craft's <c>hibernation = True</c>.</summary>
    public bool HibernationOn { get; init; }

    /// <summary>A command part hibernates by itself while time is warped (plan 197): the craft's <c>hibernateOnWarp = True</c>.</summary>
    public bool HibernateOnWarp { get; init; }

    /// <summary>The variant a variant part is built in (plan 209): the craft's <c>selectedVariant</c>. Null is the part's default.</summary>
    public string? SelectedVariant { get; init; }

    /// <summary>A steerable wheel's <c>steeringEnabled</c> (plan 228). Null is the default, True.</summary>
    public bool? SteeringEnabled { get; init; }

    /// <summary>A steerable wheel's <c>steeringInvert</c> (plan 228). Null is the default, False.</summary>
    public bool? SteeringInvert { get; init; }

    /// <summary>A steerable wheel's <c>autoSteeringAdjust</c> (plan 228). Null is the part config's value, else True.</summary>
    public bool? AutoSteeringAdjust { get; init; }

    /// <summary>A flag decal part's <c>flagDisplayed</c> (plan 350). Null is the default, True (the decal shows).</summary>
    public bool? FlagShown { get; init; }

    /// <summary>A flag decal part's <c>isMirrored</c> (plan 350). Null is the default, False.</summary>
    public bool? FlagMirrored { get; init; }

    /// <summary>A decoupler's or pylon's <c>ModuleToggleCrossfeed</c> <c>crossfeedStatus</c> (plan 634). Null is the part config's default (<see cref="PartCrossfeed.DefaultOf"/>).</summary>
    public bool? CrossFeed { get; init; }

    /// <summary>A shroud part's <c>ModuleJettison</c> <c>shroudHideOverride</c> (plan 930): true hides the shroud. Null is the default, False (the shroud shows while something is mounted under the part).</summary>
    public bool? ShroudHidden { get; init; }

    /// <summary>The part's action-group assignments as overrides over the defaults (plan 375). Null (or empty) keeps every default.</summary>
    public ActionAssignments? Actions { get; init; }

    /// <summary>
    /// A payload fairing's shell (plan 378): the craft's <c>XSECTION</c> profile with its <c>nArcs</c> and <c>ejectionForce</c>. Null is a base with no shell built yet: the bare
    /// ring (plan 485; before it a placed base was drawn with the config's default shell). Saved and loaded with the craft, so the editor draws the height and shape the file says.
    /// </summary>
    public FairingShell? Fairing { get; init; }

    /// <summary>A servo's or rotor's settings (plan 432, robotics steps 2 and 3): target, speed, soft limits, lock, motor, direction, drive multipliers, and the fields of a saved module this build does not understand. Null (or all default) is the part's own config.</summary>
    public Periapsis.Sim.Robotics.RoboticSettings? Robotics { get; init; }

    /// <summary>
    /// A KAL controller's program (plan 459, robotics step 7): its tracks name the draft's entry ids (the craft writer turns them into the part values of the file, the loader back). Null or default is no program.
    /// </summary>
    public Periapsis.Sim.Robotics.KalProgram? Kal { get; init; }

    /// <summary>
    /// The part's <c>ModuleInventoryPart</c> as config text (plan 447, inventory step 4): the items the player put in its slots, the whole module kept so keys this build does not read survive
    /// (<c>Periapsis.Sim.Inventory.InventoryStateCodec</c>). Null is the part's own start (its <c>DEFAULTPARTS</c>, if any); an emptied container is a module with no items, not null.
    /// </summary>
    public string? InventoryModule { get; init; }

    /// <summary>True when no field is set (all defaults).</summary>
    public bool IsEmpty => Deploy == DeployChoice.Unset
                           && InventoryModule is null
                           && (Kal is null || Kal.IsDefault)
                           && (Robotics is null || Robotics.IsDefault)
                           && (Actions is null || Actions.IsEmpty)
                           && (ResourceFills is null || ResourceFills.Count == 0)
                           && ThrustLimit is null
                           && !ConverterOn
                           && !HibernationOn
                           && !HibernateOnWarp
                           && SelectedVariant is null
                           && SteeringEnabled is null
                           && SteeringInvert is null
                           && AutoSteeringAdjust is null
                           && FlagShown is null
                           && FlagMirrored is null
                           && CrossFeed is null
                           && ShroudHidden is null
                           && Fairing is null;

    /// <summary>Deploy choice for launch settings.</summary>
    public enum DeployChoice
    {
        /// <summary>No preference; use the part's default (legs retracted, gear extended).</summary>
        Unset = 0,
        /// <summary>Start extended.</summary>
        Extended = 1,
        /// <summary>Start retracted.</summary>
        Retracted = 2,
    }

    /// <summary>Return settings with the deploy choice changed.</summary>
    public PartLaunchSettings WithDeploy(DeployChoice choice) => this with { Deploy = choice };

    /// <summary>Return settings with a resource fill amount set.</summary>
    public PartLaunchSettings WithResourceFill(string resourceName, double amount)
    {
        var fills = ResourceFills is null
            ? new Dictionary<string, double>(StringComparer.Ordinal)
            : new Dictionary<string, double>(ResourceFills, StringComparer.Ordinal);
        fills[resourceName] = amount;
        return this with { ResourceFills = fills };
    }

    /// <summary>Return settings with the thrust limit changed (0–1, null = 100%).</summary>
    public PartLaunchSettings WithThrustLimit(double? limit) => this with { ThrustLimit = limit };

    /// <summary>Return settings with the converter's launch state changed (plan 195).</summary>
    public PartLaunchSettings WithConverterOn(bool on) => this with { ConverterOn = on };

    /// <summary>Return settings with the hibernation launch state changed (plan 197).</summary>
    public PartLaunchSettings WithHibernation(bool asleep, bool onWarp) =>
        this with { HibernationOn = asleep, HibernateOnWarp = onWarp };

    /// <summary>Return settings with the part variant changed (plan 209; null = the part's default).</summary>
    public PartLaunchSettings WithSelectedVariant(string? variant) => this with { SelectedVariant = variant };

    /// <summary>Return settings with the wheel steering flags changed (plan 228; null = the default).</summary>
    public PartLaunchSettings WithSteering(bool? enabled, bool? invert) => this with { SteeringEnabled = enabled, SteeringInvert = invert };

    /// <summary>Return settings with the flag decal's shown and mirrored switches changed (plan 350; null = the default).</summary>
    public PartLaunchSettings WithFlagDecal(bool? shown, bool? mirrored) => this with { FlagShown = shown, FlagMirrored = mirrored };

    /// <summary>Return settings with the crossfeed switch changed (plan 634; null = the part config's default).</summary>
    public PartLaunchSettings WithCrossFeed(bool? on) => this with { CrossFeed = on };

    /// <summary>Return settings with the shroud switch changed (plan 930; null = the default, shown).</summary>
    public PartLaunchSettings WithShroudHidden(bool? hidden) => this with { ShroudHidden = hidden };

    /// <summary>Return settings with the action assignments replaced (plan 375).</summary>
    public PartLaunchSettings WithActions(ActionAssignments? actions) => this with { Actions = actions is { IsEmpty: true } ? null : actions };

    /// <summary>Return settings with the fairing shell changed (plan 378; null = no shell, the bare ring).</summary>
    public PartLaunchSettings WithFairing(FairingShell? shell) => this with { Fairing = shell };

    /// <summary>Return settings with the servo or rotor settings replaced (plan 432; null or all default = the part's own).</summary>
    public PartLaunchSettings WithRobotics(Periapsis.Sim.Robotics.RoboticSettings? settings) => this with { Robotics = settings is { IsDefault: true } ? null : settings };

    /// <summary>Return settings with the KAL program replaced (plan 459; null or default = none).</summary>
    public PartLaunchSettings WithKal(Periapsis.Sim.Robotics.KalProgram? program) => this with { Kal = program is { IsDefault: true } ? null : program };

    /// <summary>Return settings with the inventory module text replaced (plan 447; null = the part's own start).</summary>
    public PartLaunchSettings WithInventory(string? moduleText) => this with { InventoryModule = moduleText };

    private static bool SameShell(FairingShell? a, FairingShell? b)
    {
        if (ReferenceEquals(a, b))
            return true;
        if (a is null || b is null || a.ArcCount != b.ArcCount || a.Profile.Count != b.Profile.Count || a.EjectionForce != b.EjectionForce)
            return false;
        for (var i = 0; i < a.Profile.Count; i++)
        {
            if (a.Profile[i] != b.Profile[i])
                return false;
        }
        return true;
    }

    /// <summary>Value equality, including the fill dictionary's contents (a record compares it by reference).</summary>
    public bool Equals(PartLaunchSettings other)
    {
        if (Deploy != other.Deploy || SteeringEnabled != other.SteeringEnabled || SteeringInvert != other.SteeringInvert
            || AutoSteeringAdjust != other.AutoSteeringAdjust || FlagShown != other.FlagShown || FlagMirrored != other.FlagMirrored || CrossFeed != other.CrossFeed || ShroudHidden != other.ShroudHidden || ThrustLimit != other.ThrustLimit || ConverterOn != other.ConverterOn
            || HibernationOn != other.HibernationOn || HibernateOnWarp != other.HibernateOnWarp
            || !string.Equals(SelectedVariant, other.SelectedVariant, StringComparison.Ordinal) || !SameShell(Fairing, other.Fairing)
            || !string.Equals(InventoryModule, other.InventoryModule, StringComparison.Ordinal)
            || !Equals(Actions ?? ActionAssignments.Empty, other.Actions ?? ActionAssignments.Empty)
            || !Equals(Robotics is { IsDefault: true } ? null : Robotics, other.Robotics is { IsDefault: true } ? null : other.Robotics)
            || !Equals(Kal is { IsDefault: true } ? null : Kal, other.Kal is { IsDefault: true } ? null : other.Kal))
            return false;
        var a = ResourceFills;
        var b = other.ResourceFills;
        if ((a?.Count ?? 0) != (b?.Count ?? 0))
            return false;
        if (a is null || b is null)
            return true;
        foreach (var kv in a)
            if (!b.TryGetValue(kv.Key, out var v) || v != kv.Value)
                return false;
        return true;
    }

    /// <inheritdoc />
    public override int GetHashCode()
    {
        var hash = HashCode.Combine(Deploy, ThrustLimit, ConverterOn, HibernationOn, HibernateOnWarp, SelectedVariant);
        hash ^= HashCode.Combine(SteeringEnabled, SteeringInvert, AutoSteeringAdjust, FlagShown, FlagMirrored, Actions?.GetHashCode() ?? 0, Fairing?.Profile.Count);
        hash ^= CrossFeed.GetHashCode() ^ (ShroudHidden.GetHashCode() * 31);
        hash ^= Robotics is { IsDefault: false } ? Robotics.GetHashCode() : 0;
        hash ^= InventoryModule?.GetHashCode() ?? 0;
        hash ^= Kal is { IsDefault: false } ? Kal.GetHashCode() : 0;
        if (ResourceFills is not null)
            foreach (var kv in ResourceFills)
                hash ^= HashCode.Combine(kv.Key, kv.Value); // order-independent
        return hash;
    }

    /// <summary>
    /// Format a double for craft file output (invariant culture, no trailing zeros).
    /// </summary>
    internal static string FormatDouble(double value) =>
        value.ToString("G", CultureInfo.InvariantCulture);
}
