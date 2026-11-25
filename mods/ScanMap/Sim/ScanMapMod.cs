// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Mods;

namespace Periapsis.Mod.ScanMap;

/// <summary>
/// Plan 2030: the scan map as a bundled mod. The big scan map, the small scan map, the scan instruments section and the scanned ground drawn on the map are drawn
/// by the mod's head (<c>Periapsis.Mod.ScanMap.Head</c>); this class is the entry the core finds.
/// </summary>
/// <remarks>
/// The coverage the scanners reveal (the session's scan maps, the instruments' readings, the contracts and the science that read them) is the core's and is not in
/// the mod: parts and saves depend on it. The mod only shows it. A switched-off mod gets no head, so no window, no rail tool and no layer on the map; the saved
/// coverage is untouched.
/// </remarks>
public sealed class ScanMapMod : IPeriapsisMod
{
    /// <summary>
    /// The mod's stable id: the Mods page's saved key names it (<c>BundledModsSettings</c>), and the head's tools are keyed by it. Changing it would switch the mod back
    /// on for a player who had switched it off, so it stays <c>ScanMap</c>.
    /// </summary>
    public const string ModId = "ScanMap";

    /// <summary>The name for reports (the mod's assembly is <c>Periapsis.Mod.ScanMap</c>).</summary>
    public string Name => "Scan map";

    /// <summary>The id the Mods page and the saved switch use (see <see cref="ModId"/>).</summary>
    public string Id => ModId;

    /// <summary>The name the Mods page shows for the mod.</summary>
    public string DisplayName => "Scan map";

    /// <summary>True: the mod ships with the game. It is on by default; the Mods page has a tick box for it.</summary>
    public bool Bundled => true;
}
