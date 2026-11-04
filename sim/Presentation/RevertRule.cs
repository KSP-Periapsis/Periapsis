// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Craft;
using Periapsis.Sim.Save;

namespace Periapsis.Sim.Presentation;

/// <summary>Where a revert puts the craft back, and which craft file it launches.</summary>
/// <param name="CraftPath">The craft file of the flight being reverted.</param>
/// <param name="Site">The site it launches from again.</param>
public readonly record struct RevertTarget(string CraftPath, SpawnSite Site);

/// <summary>
/// Which site a revert returns to and which craft it launches (plan 310, moved out of the Unity host's <c>RevertToPad</c> / <c>CurrentLaunchSite</c> and the
/// Godot <c>RevertToLaunch</c> / <c>FromRunway</c>): the site saved with the flight when there is one (so a loaded save remembers it), otherwise the last site a
/// craft was launched from; the craft file the flight recorded.
/// </summary>
public static class RevertRule
{
    /// <summary>The line for a revert with no craft file to launch.</summary>
    public static string NoCraftMessage => Periapsis.Data.Localization.OwnText.Get("#PERI_sim_revert_no_craft");

    /// <summary>
    /// The site to revert to: <paramref name="savedSite"/> (the session's <c>PrimaryLaunchSite</c> text, case-insensitive) when it names a site,
    /// otherwise <paramref name="lastSite"/>.
    /// </summary>
    public static SpawnSite ResolveSite(string? savedSite, SpawnSite lastSite) =>
        // By name only: Enum.TryParse also takes "7" for the eighth site (plan 346 gave the enum more than two), and a number is not what a save stores.
        !string.IsNullOrEmpty(savedSite) && !char.IsDigit(savedSite![0]) && Enum.TryParse<SpawnSite>(savedSite, true, out var saved) && Enum.IsDefined(typeof(SpawnSite), saved) ? saved : lastSite;

    /// <summary>True when the revert returns to the runway (the flight report then says "Revert to runway" and "Revert to SPH").</summary>
    public static bool FromRunway(string? savedSite, SpawnSite lastSite) => ResolveSite(savedSite, lastSite).IsRunway();

    /// <summary>The revert target, or false with the reason when there is nothing to revert to.</summary>
    /// <param name="craftPath">The craft file the flight recorded, or null.</param>
    /// <param name="savedSite">The session's saved launch site text, or null.</param>
    /// <param name="lastSite">The last site a craft was launched from.</param>
    /// <param name="fileExists">Says whether the craft file is still there; null skips the check.</param>
    /// <param name="target">The craft and site when true.</param>
    /// <param name="reason">The line for the player when false.</param>
    public static bool TryResolve(string? craftPath, string? savedSite, SpawnSite lastSite, Func<string, bool>? fileExists, out RevertTarget target, out string? reason)
    {
        if (string.IsNullOrEmpty(craftPath) || (fileExists is not null && !fileExists(craftPath)))
        {
            target = default;
            reason = NoCraftMessage;
            return false;
        }
        target = new RevertTarget(craftPath, ResolveSite(savedSite, lastSite));
        reason = null;
        return true;
    }

    // ---- plan 324: the revert record ----------------------------------------------------------------------------------------------

    /// <summary>The pause menu's launch entry.</summary>
    public static string RevertToLaunchLabel => Periapsis.Data.Localization.OwnText.Get("#PERI_sim_revert_to_launch");

    /// <summary>True when the flight can be reverted: it carries a record of its launch (a save written before plan 324 has none, and its revert entries are hidden).</summary>
    public static bool CanRevert(RevertRecord? record) => record is not null;

    /// <summary>Plan 402: the revert to launch is offered: the flight has a record and the game's difficulty allows it.</summary>
    public static bool CanRevertToLaunch(RevertRecord? record, Periapsis.Sim.Career.GameDifficulty difficulty) => CanRevert(record) && difficulty.AllowRevertToLaunch;

    /// <summary>Plan 402: the revert to the building is offered: the flight has a record and the game's difficulty allows it.</summary>
    public static bool CanRevertToEditor(RevertRecord? record, Periapsis.Sim.Career.GameDifficulty difficulty) => CanRevert(record) && difficulty.AllowRevertToEditor;

    /// <summary>The pause menu's editor entry: "Revert to VAB" or "Revert to Hangar" (plan 648: the plane building is called the Hangar here, for new players), by the building the craft came from.</summary>
    public static string RevertToEditorLabel(RevertRecord record) =>
        Periapsis.Data.Localization.OwnText.Get(record.Facility == RevertRecord.SphFacility ? "#PERI_sim_revert_to_hangar" : "#PERI_sim_revert_to_vab");

    /// <summary>Plan 519: the confirmation title of a revert (to launch, or to the building named <paramref name="buildingLabel"/>, e.g. "VAB"; null for a launch).</summary>
    public static string ConfirmTitle(string? buildingLabel) => buildingLabel is null ? Periapsis.Data.Localization.OwnText.Get("#PERI_sim_revert_launch_q") : Periapsis.Data.Localization.OwnText.Get("#PERI_sim_revert_building_q", buildingLabel);

    /// <summary>Plan 519: what the confirmation says is lost: the flight's progress and everything it changed in the career (it reads as at launch).</summary>
    public static string ConfirmText(string? buildingLabel) =>
        buildingLabel is null
            ? Periapsis.Data.Localization.OwnText.Get("#PERI_sim_revert_launch_text")
            : Periapsis.Data.Localization.OwnText.Get("#PERI_sim_revert_building_text", buildingLabel);

    /// <summary>The site a revert to launch returns to: the one recorded at launch.</summary>
    public static SpawnSite SiteOf(RevertRecord record) => ResolveSite(record.Site, SpawnSite.Pad);

    /// <summary>
    /// The name the editor shows after a revert to the building (plan 393): the name the craft was saved or typed under when it was launched, else the ship name in the craft text
    /// when that is a real one; "" for a craft that was launched without ever having a name (the launch file's own ship name is not one).
    /// </summary>
    public static string EditorShipName(RevertRecord record)
    {
        if (IsRealName(record.CraftName))
            return record.CraftName;
        var fromText = EditorCraftFiles.ShipNameOf(record.CraftText);
        return IsRealName(fromText) ? fromText! : "";
    }

    /// <summary>The craft file a revert to the building saves over (plan 393): the file the craft was saved to or loaded from, or null when it had none (the launch file is not one).</summary>
    public static string? EditorSavedPath(RevertRecord record) =>
        string.IsNullOrWhiteSpace(record.CraftPath) || EditorCraftFiles.IsBookkeepingFile(record.CraftPath) ? null : record.CraftPath;

    private static bool IsRealName(string? name) =>
        !string.IsNullOrWhiteSpace(name) && !string.Equals(name, EditorCraftFiles.LaunchShipName, StringComparison.Ordinal);

    /// <summary>
    /// The universal time a revert to launch (and to the editor) puts the clock back to: the UT of the launch. The flight since is undone, so the time it took is too;
    /// the vessel is spawned after the clock is set, so it stands at the launch UT.
    /// </summary>
    public static double UtAfterRevert(RevertRecord record) => record.LaunchUt;
}
