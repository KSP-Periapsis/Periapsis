// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using Godot;
using Periapsis.GodotHead.Mods;
using Periapsis.GodotHead.Ui;
using Periapsis.Sim.Presentation.Mods;

namespace Periapsis.Mod.ScanMap.Head;

/// <summary>
/// Plan 2030: the scan map's head, the entry point the core finds through <see cref="IPeriapsisModHead"/> (the <c>ModHeads</c> registry lists every mod head assembly
/// beside the program, unless its mod is switched off). It contributes two tools: the big scan map, on the flight's tool rail (flight and map view) and in the tracking
/// station's top bar; and the small scan map, which has no rail button of its own (plan 2044): the big scan map's icon button opens it. It also contributes the scanned
/// ground on the map (<see cref="ScanMapBodyOverlay"/>).
/// </summary>
/// <remarks>
/// <b>How the core uses it.</b> The flight and the station build a window per tool (<see cref="ModToolWindows"/>) and a rail or top-bar button per tool (none for a tool
/// with <c>RailButton</c> false); the map builds the layers (<see cref="IModUiHead.MapLayers"/>). Nothing in the core names this class or its windows except the places
/// that read the scan map's own state (the flight's and the station's <c>ScanMap</c> property, the flight's wiring of the big map's small-map button, the harness). The
/// big and the small map are <c>Floating</c>: they place themselves, not in the tool column.
/// </remarks>
public sealed class ScanMapHead : IModUiHead
{
    /// <summary>The big scan map's tool id within the mod (its rail id is <see cref="ScanMapKey"/>).</summary>
    public const string MapToolId = "scanmap";

    /// <summary>The small scan map's tool id within the mod.</summary>
    public const string SmallMapToolId = "scansmallmap";

    /// <summary>The big scan map's tool key: the rail id, and what the screens look its window up by (<see cref="ModToolContribution.Key"/>).</summary>
    public static string ScanMapKey => ScanMapMod.ModId + "/" + MapToolId;

    /// <summary>The small scan map's tool key.</summary>
    public static string SmallMapKey => ScanMapMod.ModId + "/" + SmallMapToolId;

    /// <summary>The head's name for the mods report.</summary>
    public string Name => "Scan map";

    /// <summary>The mod's id: the requests of this mod (none today) would be handed to this head under it.</summary>
    public string ModId => ScanMapMod.ModId;

    /// <summary>The icon bodies (the same 64-unit space as the stock icons, see <see cref="ToolIcons.Document"/>): a framed world map with a grid, and a small framed map.</summary>
    private const string MapIconBody = "<rect x='6' y='12' width='52' height='40' rx='4'/><path d='M6 32h52M32 12v40M19 12v40M45 12v40'/>";

    /// <summary>The small map's icon body: a framed map with a centre cross, in the same 64-unit icon space as the big map's icon (the big map's icon button shows it).</summary>
    internal const string SmallMapIconBody = "<rect x='14' y='20' width='36' height='24' rx='3'/><path d='M14 32h36M32 20v24'/>";

    /// <summary>
    /// The tools: the big map (flight and station; the rail lists it in front of Messages, where the stock scan tools were) and the small map (flight only; no rail
    /// button, plan 2044: the big map's icon button opens its window). Labels and tooltips are string keys, read in the active language when a button is built.
    /// </summary>
    public IReadOnlyList<ModToolContribution> Tools { get; } = new[]
    {
        // Step 1: the big scan map: the flight's rail and the station's top bar. The window starts on the home body from the station (plan 1482), from flight on the vessel's body.
        new ModToolContribution(
            ScanMapMod.ModId,
            MapToolId,
            "#PERI_tool_scan_map",
            "#PERI_tool_scan_map_tip",
            () => ToolIcons.FromSvg(ScanMapKey, ToolIcons.Document(MapIconBody)),
            new[] { ModSurface.Flight, ModSurface.Station },
            site => new ScanMapWindow(site.Session) { DefaultToHomeBody = site.Surface == ModSurface.Station },
            // The stock tool the rail puts the button in front of (the messages tool's id; the core's stock list, not a reference to it).
            "messages",
            Floating: true),
        // Step 2: the small scan map: a corner map of the body under the vessel, opened from the big map's icon button (no rail button of its own).
        new ModToolContribution(
            ScanMapMod.ModId,
            SmallMapToolId,
            "#PERI_tool_mini_map",
            "#PERI_tool_mini_map_tip",
            () => ToolIcons.FromSvg(SmallMapKey, ToolIcons.Document(SmallMapIconBody)),
            new[] { ModSurface.Flight },
            site => new ScanSmallMapWindow(site.Session),
            "messages",
            Floating: true,
            RailButton: false),
    };

    /// <summary>The flight's layers of the map: the scanned ground drawn on the bodies, with its rows in the Overlays tool. A new one is made for each map.</summary>
    public IReadOnlyList<IModMapLayer> MapLayers => new IModMapLayer[] { new ScanMapBodyOverlay() };

    /// <summary>The harness scenarios the head adds: none (the scan map is checked by the map harness's <c>scanmap</c> phase, in the core).</summary>
    public IReadOnlyList<ModHarnessScenario> Scenarios { get; } = Array.Empty<ModHarnessScenario>();
}
