# 2029-readouts-bundled-mod.md — The flight readouts as a bundled mod

Status: done (branch `2029-readouts-bundled-mod`, cut from `origin/main` at `ca14b032`; numbers in the Outcome at the end). Not pushed.

**Update (plan 2082):** the altitude box (radar, sea level, situation line) was kept in core by this plan and has since moved into this mod, the
same way (`IModFlightPanel.LeftOfCentre`, `Place(layout)`, `ModFlightPanels.LeftOfCentreRect()`). Where this document says the altitude box
stays in core, read it as "stayed in core at plan 2029"; see `docs/plans/2082-altitude-box-to-readouts-mod.md`.

## Goal

The flight's orbit and thrust readouts (the box under the altitude box at the top right of the centre: apoapsis, periapsis,
thrust-to-weight, total delta-v, and the latitude/longitude row) become a bundled mod, `Readouts`, exactly like the alarm
clock (plan 1808): on by default, switched off in the Mods menu, documented the way the clock is (its own README and
doc comments). A player who installs Kerbal Engineer Redux can turn ours off. With the mod on, the panel looks and behaves
as before; with it off, nothing of it is drawn.

Core keeps nothing panel-specific: it gets generic seams only (a bundled-mod switch, a flight-panel contribution for
mod heads, a right-of-centre layout rule) and the readouts' words and numbers stay in the mod.

## Findings (what is on `origin/main` today)

1. **The panels that match KER's two windows.** `godot/Scripts/Ui/FlightReadouts.cs` builds, for the flight:
   - the altitude box (radar, sea level, situation line) top left of the centre: stayed core at this plan (moved into the mod by plan 2082);
   - the **orbit and thrust box** (`_dataPanel`, rows `ApoapsisRow`, `PeriapsisRow`, `TwrRow`, `DeltaVRow`, `CoordinatesRow`):
     apoapsis and periapsis (the orbital readouts) and thrust-to-weight and total delta-v (the vessel readouts). **This box moves.**
   - the hold-button column (SAS and the attitude holds, RCS, brake, gear, lights): stays core (controls, not readouts);
   - the status box (stage, UT, warp): stays core (its date and warp colour is the physics-rate marker, plan 1486).
   - Inclination and orbital period are not on the flight HUD today (the transfer planner shows an inclination, the
     orbit list in the tracking station shows the orbit's numbers; neither is a flight readout). Nothing to move for them.
2. **Burn time.** `godot/Scripts/Ui/BurnReadout.cs` (countdown to a burn, the burn's progress) is the manoeuvre's timer. It
   is tied to the manoeuvre node and the staging cues and is placed in the navball's column by `Hud.Place`. **Stays core**
   (decision: it is a manoeuvre cue, not a vessel readout, and it sits in the navball's column with the target and landing
   readouts; moving it would move three boxes' placement for no change of look).
3. **Stage stack** (`StageStackView`, per-stage delta-v and thrust-to-weight, the staging control): **stays core** (it is the
   staging control, the player presses its stages).
4. **Rail buttons.** The flight readouts have **no rail button** today: they are always drawn, and the rail
   (`godot/Scripts/Ui/ToolRail.cs`) has no entry for them. The mod therefore contributes no rail button, and "its rail buttons
   are gone" is trivially true. Adding a toggle button would change the panel's behaviour, which the owner asked not to do.
   Reported as a discrepancy in the brief.
5. **The alarm clock cannot be switched off on `origin/main`.** Plan 1808 Block 2 (the enable gate and the Mods-menu rows) was
   dropped by the owner's answer 2 (2026-11-19). `ModPlugins.Installed` is used unconditionally; `ModHeads.Installed` lists
   every head. The brief's premise ("exactly like the alarm clock, can be disabled in the mod menu") therefore needs the gate
   to exist first. This plan builds it generically (see Seams 1 and 2) and marks the clock bundled too, so the clock gets the
   same switch. Turning the clock off is a behaviour change for the clock: its alarms stay on disk untouched (1808, Design 2).
6. **Layout dependencies.** `Hud.Place` (`godot/Scripts/Hud.cs` around 630-790) reads the orbit box's rectangle in four places:
   the career bar (plan 427), the stage stack's squeeze (plan 321), the tool panels' top (plan 321), and nothing else. Its
   position is set by `FlightReadouts.PlacePanels` (right of the centre clear region, at the top margin).
7. **No readout is read by the harness.** Grep: `DataPanel`, `DataTexts`, `CoordinateTexts`, `SetCoordinatesVisible` are used
   only inside `FlightReadouts.cs` and `Hud.cs`. The new harness check reads the panel by its row names.

## Seams (generic; each is listed with the code that uses it)

1. **Bundled mods and their switch** (`data/Mods/IPeriapsisMod.cs`, `data/Mods/ModPlugins.cs`, `data/Settings/BundledModsSettings.cs`).
   - `IPeriapsisMod.Bundled` (default false): the mod ships with the game and is listed on the Mods page with a tick box.
   - The saved key `DisabledBundledMods` (in the Godot head's section, comma-joined ids) lists the bundled mods that are off.
     Default: on. Not in the saved set means on (the opposite of install folders, which are off unless listed), because a
     bundled mod is part of the game.
   - `ModPlugins.Discovered` (every mod found) and `ModPlugins.Installed` (the enabled ones: a bundled mod in the disabled set
     is left out). `ModPlugins.SetDisabledBundled` is called once at start (before anything reads `Installed`), from the
     saved key or the harness argument `-bundled-disable <id,...>`.
   - `ModPlugins.IsEnabledAssembly` maps a head assembly (`Periapsis.Mod.<X>.Head`) to its Sim mod (`Periapsis.Mod.<X>`): a head
     of a disabled mod is not listed (`ModHeads.Installed`).
2. **Mod heads contribute flight panels** (`godot-modapi/Mods/ModUiContributions.cs`, `godot-modapi/Mods/ModFlightPanels.cs`).
   `IModFlightPanel` (a key, a `Control`, `Place()`, `Refresh(snapshot)`, and `RightOfCentre`), and `IModUiHead.FlightPanels`
   (default empty). `ModUi` gathers them for the flight: `ModUi.FlightPanels`, `ModUi.PlaceFlightPanels()`,
   `ModUi.RefreshFlightPanels(snapshot)`, and `ModUi.RightOfCentreRect()` (the union of the rectangles of the panels that set
   `RightOfCentre`, or null when none is shown).
3. **Layout by rectangle, not by name** (`godot/Scripts/Hud.cs`). Where `Hud.Place` read `Readouts.DataPanel`, it reads
   `ModUi.RightOfCentreRect()` instead; with no such panel the rule is skipped, as with no readouts. Numbers are unchanged
   when the panel is there: the same rectangle comes out of the same placement.

No seam is added for the flight panel's words: they are read through `OwnText` as before (the HUD keys are core keys).

## What moves

| From (`origin/main`) | To | Notes |
|---|---|---|
| `godot/Scripts/Ui/FlightReadouts.cs`: the `_dataPanel` box, its rows, `DataTexts`, `DataPanel`, `CoordinateTexts`, `SetCoordinatesVisible`, the data part of `PlacePanels` and `Refresh` | `mods/Readouts/Head/OrbitReadoutPanel.cs` | Same rows, names, sizes, fonts, placement and text rules (`HudText`). |
| (new) | `mods/Readouts/Sim/ReadoutsMod.cs` | `IPeriapsisMod`: `Id` `Readouts`, `DisplayName`, `Bundled` true. No sim state. |
| (new) | `mods/Readouts/Head/ReadoutsHead.cs` | `IModUiHead`: lists the one panel. Over-documented like the clock. |
| (new) | `mods/Readouts/README.md` | What the mod is, how to switch it off, what it reads. |
| `mods/Mods.props`, `mods/Heads.props` | one line each | |
| `mods/AlarmClock/Sim/AlarmClockMod.cs` | `Bundled => true` | The clock gets the same switch (Seam 1). |

Stays in core: the altitude box, the hold column, the status box, the burn box, the stage stack, the navball, the rail.

## Mods page

`godot/Scripts/Boot/ModListPanel.cs` shows one tick box per bundled mod above the install folders, labelled with the mod's
`DisplayName` and a "bundled" tag. Ticking it saves the disabled set at once (`BootFlow.SaveBundledMods`). The page
says the change takes effect on the next start. Select all and select none work on install folders only.

## Harness

`godot/Scripts/Harness/Mods/BundledModsCheck.cs` (new topic file: bundled mods), scenario `bundled-mods`:
- mode `on` (default): starts a flight on the given craft (default: a Kerbal X on the orbit site, `-site orbit`), waits for
  the readouts, and checks the orbit box is in the tree with the five rows, the numbers equal the snapshot's own texts
  (`HudText.ApoapsisValue`, `PeriapsisValue`, `TwrValue`, `TotalDeltaVValue`), and writes the numbers and a PNG.
- mode `off` (`-bundled-disable Readouts`): the same flight; checks that no node of the orbit box is in the tree, that the
  disabled mod's head is not listed (`ModHeads.Installed`), and writes a PNG.
- The baseline: the same scenario (the file has no new API except the mod's own lookup) run on a worktree of `origin/main`
  with the file copied in, so the numbers of the two builds are compared on the same craft.

## File changes summary

| File | Change |
|---|---|
| `docs/plans/2029-readouts-bundled-mod.md` | New (this) |
| `docs/00-project-plan.md` | One line |
| `data/Mods/IPeriapsisMod.cs` | `Bundled` |
| `data/Mods/ModPlugins.cs` | `Discovered`, enabled `Installed`, `SetDisabledBundled`, `Bundled`, `IsEnabledAssembly` |
| `data/Settings/BundledModsSettings.cs` | New: the key and its read and write |
| `sim/Presentation/ModHeads/ModHeads.cs` | Skip heads of disabled mods |
| `godot-modapi/Mods/ModFlightPanels.cs` | New: `IModFlightPanel` |
| `godot-modapi/Mods/ModUiContributions.cs` | `IModUiHead.FlightPanels`, `ModUi` helpers |
| `godot/Scripts/Ui/FlightReadouts.cs` | The orbit box removed |
| `godot/Scripts/Hud.cs` | Adds the mod's flight panels, places and refreshes them, reads `RightOfCentreRect` |
| `godot/Scripts/Boot/BootFlow.Mods.cs`, `BootFlow.cs` | Reads the switch and `-bundled-disable`; saves the tick boxes |
| `godot/Scripts/Boot/ModListPanel.cs`, `StartMenu.cs` | Bundled tick boxes |
| `data/Strings/*.cfg` | Two keys: the bundled tag and the next-start note (seven languages) |
| `mods/Readouts/**` | New mod (Sim, Head, README) |
| `mods/Mods.props`, `mods/Heads.props`, `mods/AlarmClock/Sim/AlarmClockMod.cs` | Lines as above |
| `godot/Scripts/Harness/Mods/BundledModsCheck.cs` | New: the `bundled-mods` scenario |
| `tests/Periapsis.Data.Tests/BundledModsTests.cs` | New: the switch's rules (pure) |

## Verification

- `dotnet build Periapsis.sln --no-incremental` and `godot/Periapsis.Godot.csproj --no-incremental`: 0 warnings.
- `dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"` (the quick tier) and the new tests.
- Harness `bundled-mods` in mode `on` against the baseline run of `origin/main`: the same numbers (texts equal to the bit) on
  the same craft; PNGs of both.
- Harness mode `off`: no orbit box, no head listed; PNG.
- A flight with the alarm clock switched off (`-bundled-disable AlarmClock`) runs without an exception.

## Risks and open points

- The layout: the stage stack and the tool panels start under the orbit box (plan 321). With the box moved, the rectangle is
  read from the mod panel; a lag of one frame is possible if the panel is placed after the stack. `Hud.Place` places the mod
  panels before it reads their rectangles.
- `FlightReadouts.PlacePanels` also runs on its own `_Ready` (deferred). The mod panel does the same on its own `_Ready`.
- Strings: the orbit box's labels keep their core keys (`#PERI_hud_apoapsis` and the rest). Moving them into the mod's own
  string files is a later pass (as the clock's were in 1808 pass B).
- Not done: a rail button for the readouts (none existed); the burn box and stage stack are not in the mod (see Findings).

## Outcome (2026-11-25, branch `2029-readouts-bundled-mod`, not pushed)

**Status: done as planned.** Commit on the branch; the worktree is removed after the report.

**What moved.** The orbit and thrust box (`FlightReadouts`' `_dataPanel`: apoapsis, periapsis, thrust-to-weight, total delta-v, latitude and
longitude rows, `DataTexts`, `CoordinateTexts`, `SetCoordinatesVisible`, its placement and refresh) is now `mods/Readouts/Head/OrbitReadoutPanel.cs`.
`mods/Readouts/Sim/ReadoutsMod.cs` is the entry (id `Readouts`, display name `Flight readouts`, bundled). `ReadoutsHead.cs` lists the panel and the
`readouts` scenario. `mods/Readouts/README.md` documents it. Stays in core (the altitude box moved to the mod in plan 2082): hold column, status box, burn box, stage stack, rail.

**Seams added (generic):**
- `IPeriapsisMod.Bundled` (default false); `ModPlugins.Discovered` (every mod), `Installed` (the enabled set), `Bundled`, `DisabledBundled`,
  `SetDisabledBundled`, `EnabledOf`, `IsEnabledHeadAssembly`. `ModHeads` skips the heads of a switched-off mod. `SaveFileNames` reads every mod, so a
  switched-off clock keeps its file copied with the save points.
- `data/Settings/BundledModsSettings.cs`: the saved switch `DisabledBundledMods` (ids switched off; no key means all on).
- `godot-modapi/Mods/ModFlightPanels.cs`: `IModFlightPanel` (key, control, `Place`, `Refresh`, `RightOfCentre`, `SetCoordinatesVisible`) and
  `IModUiHead.FlightPanels` (default empty); `ModFlightPanels.All/Find/PlaceAll/RefreshAll/RightOfCentreRect/RightOfCentreControl`.
- `Hud.cs` places, refreshes and lays out by `RightOfCentreRect()` (career bar, stage stack squeeze, tool panel top), not by a named panel.
- Mods page: a bundled section above the folders (`ModListPanel`, `StartMenu`, `BootFlow.SaveBundledMods`), strings `#PERI_mod_bundled_*` in seven languages.
- `-bundled-disable <ids>` harness argument (read before any mod).

**Decisions that differ from the brief (said plainly):**
- The clock could not be switched off on `origin/main` (plan 1808 Block 2 was dropped). The enable gate is built generically now, and the clock is
  marked bundled, so it gets the same tick box. Its `alarms.cfg` is untouched when off.
- The readouts have no rail button today, so the mod adds none and "rail buttons are gone" holds trivially. Not invented.
- Burn box and stage stack stay in core (manoeuvre cue and staging control, not vessel readouts). Inclination and period are not on the flight HUD.
- The check lives in the mod's own head (`ReadoutsCheck.cs`, the plan 1532 mod scenario), not in `godot/Scripts/Harness`. With the mod off the scenario
  is not listed, so the off run is checked through the absence of the scenario (exit 2) and the picture.
- Core harness files that read the box (NavballCheck, CameraInputCheck, HudLayoutCheck, CareerUiCheck, MapCheck.Network) now use the seam; two of
  them (NavballCheck, CameraInputCheck) name the mod's `OrbitReadoutPanel` for the texts. The 1808 ratchet is not changed.

**Numbers (`PERIAPSIS_QUALITY=0`, `--max-fps 30`, `--audio-driver Dummy`, background, fresh temp folders):**
- `readouts` on, `-site orbit`, Kerbal X: exit 0; 181 of 181 reads equal the HUD rule's texts for the same snapshot (apoapsis 100.0 km, periapsis
  100.0 km, TWR 0.00, delta-v 6662 m/s). Picture: the run's `readouts-orbit.png` (the check writes it; copied to the agent's scratchpad as `p2029-readouts-on.png`).
- `hud-layout` at 1600x900 on the pad: mod on, mod off (`-bundled-disable Readouts`), and a baseline run of `origin/main` (`ca14b032`). Mod on and
  the baseline look the same to the eye (the box top right of the centre, the resources panel under it); the check's verdicts are `failures: []`
  in both. Mod off: no box, the rest unchanged. Pictures: the agent's scratchpad (`p2029-hud-on.png`, `p2029-hud-off.png`, `p2029-hud-baseline.png`).
- Alarm clock off (`hud-layout -bundled-disable AlarmClock`): exit 0, no exception, the Alarms rail button gone.
- `modlist` (mods page), mod on: the bundled section with both tick boxes. The scenario's own failures (`the loaded mods are ticked` and others) occur
  identically on `origin/main` with the same arguments, so they are not from this change. Picture: `p2029-mods-page.png`.
- Not compared: the orbit box's numbers against a baseline run of `origin/main`. The baseline has no `readouts` scenario; the texts are the same
  `HudText` rule, and the pad pictures match.

**Tests:**
- `dotnet build Periapsis.sln --no-incremental`: 0 warnings, 0 errors. `godot/Periapsis.Godot.csproj --no-incremental`: 0 warnings, 0 errors.
- Quick tier (`--filter "Tier!=Install&Tier!=Slow"`): Data `Passed! 1375, 0 failed`; Sim `Passed! 6201, 1 skipped, 0 failed` (the census skip as before).
- New: `tests/Periapsis.Data.Tests/BundledModsTests.cs` (7 facts). `ModBoundaryTests` now also checks `mods/Readouts` for doc comments.
