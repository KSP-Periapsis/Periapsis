// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Mods;

namespace Periapsis.Mod.Readouts;

/// <summary>
/// Plan 2029: the flight readouts as a bundled mod. The orbit and thrust box under the altitude box (apoapsis, periapsis, thrust-to-weight, total delta-v and the
/// latitude and longitude row) is drawn by the mod's head (<c>Periapsis.Mod.Readouts.Head</c>); this class is the entry the core finds.
/// </summary>
/// <remarks>
/// The mod has no simulation of its own: every number is the session's, read through <c>HudText</c>. Its job is the switch. A player who switches it off on the Mods
/// page gets no head, so no panel is drawn and nothing is laid out for it; the flight's stage stack and tool panels then start at the top margin, as they do
/// when there are no readouts. The mod is bundled, so it is on by default; it is the model for a bundled mod with a head and no session hooks (the alarm clock
/// is the model for one with both, see <c>mods/AlarmClock</c>).
/// </remarks>
public sealed class ReadoutsMod : IPeriapsisMod
{
    /// <summary>
    /// The mod's stable id: the Mods page's saved key names it (<c>BundledModsSettings</c>), and the head's panels are keyed by it. Changing it would switch the mod
    /// back on for a player who had switched it off, so it stays <c>Readouts</c>.
    /// </summary>
    public const string ModId = "Readouts";

    /// <summary>The name for reports (the mod's assembly is <c>Periapsis.Mod.Readouts</c>).</summary>
    public string Name => "Flight readouts";

    /// <summary>The id the Mods page and the saved switch use (see <see cref="ModId"/>).</summary>
    public string Id => ModId;

    /// <summary>The name the Mods page shows for the mod.</summary>
    public string DisplayName => "Flight readouts";

    /// <summary>
    /// True: the mod ships with the game. It is on by default; the Mods page has a tick box for it, and a switched-off mod contributes no head and no panel.
    /// </summary>
    public bool Bundled => true;
}
