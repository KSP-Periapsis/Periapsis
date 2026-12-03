# Flight readouts (bundled mod `Readouts`)

The two readout boxes of the flight that are not controls:

- the **altitude box** (plan 2082): radar altitude, sea-level altitude and the situation line, drawn in the left-hand column beside the centre clear region,
  under the status panel at the top left (or at the top margin on a wide screen);
- the **orbit and thrust box** (plan 2029): apoapsis, periapsis, thrust-to-weight, total delta-v and the latitude and longitude row, drawn in the
  right-hand column beside the centre clear region, under the top margin.

Both were part of the flight HUD until plans 2029 and 2082 and are now a bundled mod, the same way the alarm clock is (plan 1808, `mods/AlarmClock`).

## Switching it off

On the start menu's Mods page, the **Bundled mods** section has one tick box per bundled mod. Untick **Flight readouts** and restart (the change
takes effect on the next start). With it off:

- neither box is drawn and nothing is laid out for them: the heat line sits at the top centre and the career bar, the stage stack and the tool panels
  start at the top margin, as they do with no readouts;
- the `readouts` harness scenario is not available (the head is not listed), and the core's `hud-layout` check finds no flight panel of any mod;
- nothing else changes: the hold buttons, the status box, the burn box, the stage stack and the rail stay as they are.

Plan 2056: with the switch off, two boxes still show at the top left of the flight, and neither is this mod's. The core altitude box (**Radar
altitude / Sea level**, left of the centre) stays by design. The box with **Altitude (Terrain)**, **Vertical Speed**, **Horizontal Speed**, **Biome**
and **Situation**, and the box with **Apoapsis Height**, **Periapsis Height** and **DeltaV**, are Kerbal Engineer's own flight readouts (its
PopOut readouts, drawn by its DLL on the native host). They go when Kerbal Engineer is left out of the mod list; the bundled switch does not touch them.

The saved switch is `DisabledBundledMods` in the Godot head's section of the settings file. A harness run can name the mods to switch off with
`-bundled-disable Readouts` (a comma-joined list of ids), which is read before any mod.

The mod has no rail button: the readouts were always drawn, and the rail has no entry for them, so none is added or removed.

## What is where

| Path | What it is |
|---|---|
| `Sim/ReadoutsMod.cs` | The entry the core finds: the id `Readouts`, the display name, and `Bundled` (on by default, a tick box on the Mods page). No simulation of its own. |
| `Head/ReadoutsHead.cs` | The head: two flight panels, one harness scenario, no tool, no request. |
| `Head/AltitudeReadoutPanel.cs` | The altitude box: its two altitude rows and the situation line, their placement (left of the centre clear region, under the status panel when the screen is narrow) and their texts (`HudText`). |
| `Head/OrbitReadoutPanel.cs` | The orbit box: its five rows, their placement (right of the centre clear region) and their texts (`HudText`, the one rule every readout uses). |
| `Head/ReadoutsCheck.cs` | The `readouts` harness scenario: both boxes are in the tree, and their values equal the texts `HudText` gives the session's snapshot; it writes `readouts-on.png`. |

## The seams it uses

- `IPeriapsisMod.Bundled` and the switch in `ModPlugins` (`Installed` is the enabled set; `Discovered` is every mod found).
- `IModUiHead.FlightPanels` (an `IModFlightPanel`: its control, `Place(layout)`, `Refresh`, `RightOfCentre`, `LeftOfCentre`, and the coordinates setting),
  gathered by `ModFlightPanels` (in `godot-modapi/Mods/ModFlightPanels.cs`). The flight's layout asks `ModFlightPanels.RightOfCentreRect()` and
  `LeftOfCentreRect()` where the two columns' panels end, and passes the status panel's rectangle to `Place`, so the core names no panel.
- `IPeriapsisModHead.Scenarios` (the harness seam of plan 1532).

## Writing a flight panel of your own

Copy `OrbitReadoutPanel.cs` (right column) or `AltitudeReadoutPanel.cs` (left column) and `ReadoutsHead.cs`: a panel implements `IModFlightPanel`, the head
lists it in `FlightPanels`, and the flight adds, places and refreshes it. Set `RightOfCentre` only if the panel should keep the stage stack and the career
bar clear of it (plan 321, plan 427); set `LeftOfCentre` only if the heat line, the menu and the career bar should sit under it (plan 2082). Every type and
member here has a doc comment, as the clock's does; the bundled-mod boundary test (`tests/Periapsis.Data.Tests/ModBoundaryTests.cs`) keeps that true for `mods/AlarmClock`.
