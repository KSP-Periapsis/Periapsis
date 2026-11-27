# 2082-altitude-box-to-readouts-mod.md — The altitude box as part of the bundled readouts mod

Status: done (branch `2082-altitude-box-to-readouts-mod`, cut from `origin/main` at `229975b8`; numbers in the Outcome). Not pushed.

## Goal

Plan 2029 moved the orbit and thrust box into the bundled `Readouts` mod and kept the altitude box (radar, sea level, situation line,
top left of the centre) in core. The owner wants that box in the same mod, so switching the Readouts mod off on the Mods page (or
`-bundled-disable Readouts`) removes it too, and Kerbal Engineer can replace it. With the mod on, the box shows the same texts and sits
where it sat; with it off, nothing of it is drawn and the rest of the HUD lays out as it does with no altitude box.

## Findings

1. The altitude box is the top-left box beside the centre clear region. Its texts (`HudText.FormatDistance`, `HudText.SituationLine`) are
   already the one rule of every readout, so only the box itself moves.
2. The core's layout reads the box in five places (`godot/Scripts/Hud.cs`): the signal pill (moves the box under the pill, plan 691), the
   career bar (plan 427), the heat line and the menu under it (plan 327), and the toast's and the harness's checks. Each of these already has a
   no-box branch for the heat line (`altitude is null`), so the core's rules need only read "the left-column panels" instead of a named box.
3. The box is placed from the status panel's rectangle (a narrow screen puts it under the status panel), which is core's. The mod's panel
   therefore receives that rectangle from the layout; nothing else of the core is read.
4. The status panel, the hold column, the burn box and the stage stack stay in core, as in 2029.

## Seams (generic)

1. `IModFlightPanel.LeftOfCentre` (default false), the left-hand twin of `RightOfCentre`.
2. `IModFlightPanel.Place(in FlightPanelLayout layout)`: the layout gives the status panel's rectangle (`FlightPanelLayout.TopLeft`). The orbit box ignores it.
3. `ModFlightPanels.PlaceAll(layout)`, `LeftOfCentreRect()`, `LeftOfCentreControl()`, `LeftOfCentreControls()`. The right-hand union is now a shared helper.
4. `Hud.cs` reads the left-hand union in the career bar, the heat line and the menu, and moves the left-hand panels under the signal pill.

No panel is named in core. The core harness checks name the mod's key only through `ModFlightPanels` and the `-bundled-disable Readouts` argument.

## What moves

| From | To |
|---|---|
| `godot/Scripts/Ui/FlightReadouts.cs`: the altitude box (`_altitudePanel`, radar and sea labels, situation line), its placement in `PlacePanels`, the three `Put` lines in `Refresh`, `AltitudePanel` | `mods/Readouts/Head/AltitudeReadoutPanel.cs` (new), listed by `ReadoutsHead` before the orbit box |
| `godot/Scripts/Hud.cs`: direct reads of `Readouts.AltitudePanel` | the left-hand union (`ModFlightPanels.LeftOfCentreRect()`) |
| `godot/Scripts/Harness/Flight/HudLayoutCheck.cs`, `Harness/Boot/CareerUiCheck.Steps.cs`, `Harness/Map/MapCheck.Network.cs` | read the box through `ModFlightPanels`; `hud-layout` adds `readoutsOff` (with `-bundled-disable Readouts` no flight panel is drawn) |
| `mods/Readouts/Head/ReadoutsCheck.cs` | also reads the altitude texts and checks them against `HudText`; picture renamed `readouts-on.png` |

## Harness

- `readouts` (mod on, `-site orbit`, Kerbal X): altitude and orbit texts equal the HUD rule's texts on every read (181 of 181 each); both boxes in the tree; picture `readouts-on.png`.
- `readouts -bundled-disable Readouts`: the scenario is not listed (exit 2, as in 2029).
- `hud-layout` at 1600x900 and 1280x720, mod on and off, and the baseline (`origin/main`): the nine checked panels' rectangles are identical in all
  of them; mod off adds `readoutsOff: true`.

## Risks and open points

- Z-order: the altitude box is now a child of the flight layer after the core readouts, not inside them. The boxes do not overlap any other panel
  (the layout check's overlap list is unchanged), so the drawn order is not visible.
- The narrow-screen case (the box under the status panel and under the signal pill) is not photographed; the code path is the 2029 path with the
  status rectangle from the layout. Not measured on a screen narrow enough to trigger it.
- Strings keep their core keys (`#PERI_hud_radar_altitude`, `#PERI_hud_sea_level`, as 2029 kept the orbit box's).

## Outcome

See the end of this file (filled in at the end of the run).

## Outcome (2026-11-27, branch `2082-altitude-box-to-readouts-mod`, not pushed)

**Status: done as planned.** One commit on the branch; the worktrees are removed after the report.

**What moved.** The altitude box is `mods/Readouts/Head/AltitudeReadoutPanel.cs` (key `Readouts/altitude`, left column). `FlightReadouts` keeps the
status panel, the hold column, the stage and date rows, and no longer has `AltitudePanel`. `ReadoutsHead` lists the altitude box before the orbit box.

**Seams added (generic):** `IModFlightPanel.LeftOfCentre` (default false), `Place(in FlightPanelLayout)` with `FlightPanelLayout.TopLeft` (the status panel's
rectangle), `ModFlightPanels.PlaceAll(layout)`, `LeftOfCentreRect()`, `LeftOfCentreControl()`, `LeftOfCentreControls()`. `Hud.cs` reads the left-hand union for
the signal pill's push, the career bar, the heat line and the menu. No panel is named in core.

**Numbers:**
- `readouts`, mod on, `-site orbit`, Kerbal X, `--max-fps 30`: exit 0, `failed: false`. Altitude box 181 of 181 reads equal the HUD texts (radar 100.0 km,
  sea 100.0 km, "In space low over Water"); orbit box 181 of 181 (apoapsis 100.0 km, periapsis 100.0 km, TWR 0.00, delta-v 6662 m/s).
- `readouts -bundled-disable Readouts`: exit 2, the scenario is not listed (as in 2029). The off assertion is the core `hud-layout` check: `readoutsOff: true`
  (no flight panel of any mod drawn).
- `hud-layout` at 1600x900 and 1280x720 on the pad, against a baseline worktree of `origin/main` (`229975b8`, built and run the same way): the nine checked
  panels' rectangles (status, altitude, hold buttons, data, stage stack, warp bar, tool rail, heat) are identical in all four runs, and the verdict is
  `failures: []` in each. Mod off (1600x900): no altitude or orbit box, `readoutsOff: true`, `failures: []`.

**Pictures:**
- Mod on, both boxes: `C:/tmp/p2082-run-on/readouts-on.png` (the harness's own copy: `harness-readouts.png` in the same folder).
- Mod off, the layout picture: `C:/tmp/p2082-hud-off/hud-layout-1600x900-s1.0.png`; mod on: `C:/tmp/p2082-hud-on/hud-layout-1600x900-s1.0.png`.
- The baseline's layout picture: `C:/tmp/p2082-cmp-base-1600x900/hud-layout-1600x900-s1.0.png`.

**Tests:**
- `dotnet build Periapsis.sln --no-incremental` and `godot/Periapsis.Godot.csproj --no-incremental`: 0 warnings, 0 errors (also the Readouts head project).
- Quick tier (`--filter "Tier!=Install&Tier!=Slow"`): Data `Passed! 1378, 0 failed`; Sim `Passed! 6202, 1 skipped, 0 failed` on the rerun. The first full run had
  one Sim failure that did not come back on the rerun (its name was not captured; no Sim code changed). The first run's Data failure was a missing doc comment
  on `ReadoutsHead._orbit`, fixed in this branch.

**Decisions that differ from the brief (said plainly):**
- The off assertion is in the core `hud-layout` check, not in the mod's `readouts` scenario: the scenario is not listed when the mod is off, so it cannot
  run to assert anything. The check names the switch's id `Readouts` only as the harness's own argument.
- The picture of the on run is renamed `readouts-on.png` (both boxes), from `readouts-orbit.png`; the README and the scenario's doc say so.
- Labels keep their core keys (`#PERI_hud_radar_altitude`, `#PERI_hud_sea_level`), as the orbit box's did in 2029.
- Not photographed: a screen narrow enough for the altitude box to go under the status panel or the signal pill (the code path is the 2029 path with the status
  rectangle from the layout). Not measured.
