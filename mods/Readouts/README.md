# Flight readouts (bundled mod `Readouts`)

The orbit and thrust box of the flight: apoapsis, periapsis, thrust-to-weight, total delta-v and the latitude and longitude row, drawn in the
right-hand column beside the centre clear region, under the top margin. It was part of the flight HUD until plan 2029 and is now a bundled mod,
the same way the alarm clock is (plan 1808, `mods/AlarmClock`).

## Switching it off

On the start menu's Mods page, the **Bundled mods** section has one tick box per bundled mod. Untick **Flight readouts** and restart (the change
takes effect on the next start). With it off:

- the box is not drawn and nothing is laid out for it (the stage stack and the tool panels start at the top margin, as they do with no readouts);
- the `readouts` harness scenario is not available (the head is not listed);
- nothing else changes: the altitude box, the hold buttons, the status box, the burn box, the stage stack and the rail stay as they are.

The saved switch is `DisabledBundledMods` in the Godot head's section of the settings file. A harness run can name the mods to switch off with
`-bundled-disable Readouts` (a comma-joined list of ids), which is read before any mod.

The mod has no rail button: the readouts were always drawn, and the rail has no entry for them, so none is added or removed.

## What is where

| Path | What it is |
|---|---|
| `Sim/ReadoutsMod.cs` | The entry the core finds: the id `Readouts`, the display name, and `Bundled` (on by default, a tick box on the Mods page). No simulation of its own. |
| `Head/ReadoutsHead.cs` | The head: one flight panel, one harness scenario, no tool, no request. |
| `Head/OrbitReadoutPanel.cs` | The box itself: its five rows, their placement (right of the centre clear region) and their texts (`HudText`, the one rule every readout uses). |
| `Head/ReadoutsCheck.cs` | The `readouts` harness scenario: the box is in the tree, and its values equal the texts `HudText` gives the session's snapshot; it writes `readouts-orbit.png`. |

## The seams it uses

- `IPeriapsisMod.Bundled` and the switch in `ModPlugins` (`Installed` is the enabled set; `Discovered` is every mod found).
- `IModUiHead.FlightPanels` (an `IModFlightPanel`: its control, `Place`, `Refresh`, `RightOfCentre`, and the coordinates setting), gathered by
  `ModFlightPanels` (in `godot-modapi/Mods/ModFlightPanels.cs`). The flight's layout asks `ModFlightPanels.RightOfCentreRect()` where the right-hand
  column ends, so the core names no panel.
- `IPeriapsisModHead.Scenarios` (the harness seam of plan 1532).

## Writing a flight panel of your own

Copy `OrbitReadoutPanel.cs` and `ReadoutsHead.cs`: a panel implements `IModFlightPanel`, the head lists it in `FlightPanels`, and the flight adds, places
and refreshes it. Set `RightOfCentre` only if the panel should keep the stage stack and the career bar clear of it (plan 321, plan 427). Every type and
member here has a doc comment, as the clock's does; the bundled-mod boundary test (`tests/Periapsis.Data.Tests/ModBoundaryTests.cs`) keeps that true for `mods/AlarmClock`.
