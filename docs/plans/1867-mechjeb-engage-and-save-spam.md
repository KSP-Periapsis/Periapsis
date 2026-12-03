# 1867: MechJeb ascent (Engage), the DynamicBatteryStorage clear spam, and per-sample logging

Branch `1867-mechjeb-engage`, from `1862-mechjeb-ascent` (b3d27bcf). Not pushed, not merged.

## Problem

1. Dynamic Battery Storage logged "Trying to clear buffer storage" 47,253 times in plan 1862's run 1 (about one per frame), which slowed the runs badly.
2. The ascent scenario (`-mods-autopilot ascent`) did not find the ascent window's Engage button, so guidance never engaged.
3. The ascent scenario wrote its samples only into the report at the end, so a run stopped at its cap kept none.

## Findings

### 1. The spam is OnSave, called every step

The source (`KSPModStewards/DynamicBatteryStorage`, public) clears the buffer in two places: `CalculateBuffer` (after its
"Power production too low, clearing buffer" line, which the runs never printed) and `OnSave`. The spam is therefore `OnSave` ->
`ClearBufferStorage`, not the high-warp branch: the run's warp was 1.0 (`warp=` in the samples). Nothing in the mod waits for anything.

The stand-in calls the save of every mod module at every step: `DemoFreePlaySession.TickExternalModules` calls
`ExternalPartHost.SaveState()` per part and `SaveVesselState()` per vessel, so each module's `OnSave` ran at 30 Hz. The original
runs `OnSave` only when the game saves a vessel (and on the save of a part's state). `ModuleDynamicBatteryStorage` is a
`VesselModule`, so the vessel path was the one firing; the part path was gated too.

### 2. Engage and the menu

The Engage control in the install's MechJeb 2.15 is `#MechJeb_Ascent_button2` ("Engage autopilot", en-us.cfg). The scenario looked
for `Button` kind with text "Engage" once, 0.3 s after the window opened. "Engage" also matches "Disengage autopilot", the button
shown while guidance flies. The window-open and button checks also failed in every run here, and the stop was earlier than the
Engage look: MechJeb's toolbar button was never up (`toolbar: KerbalEngineer.Flight.FlightAppLauncher, ToolbarControl_NS.ToolbarControl`),
and the Kerbal X carries no MechJeb core (`autopilotCores` empty). See "Not verified" below.

### 3. Samples

`AscentSample()` was stored only in `ascent["samples"]` (the report). Plan 1867 prints each sample on the log as `[ascent-sample] ...`.
The line now carries the heading (`hdg`) and the session's warp (`warp`), which the request asked for as altitude, apoapsis,
periapsis, heading and stage. Verified in run 1: 13 samples at the pad before the run stopped.

## Change

- `modhost/Runtime/NativeModuleProvider.cs`
  - `SaveState()` (per part, per step): reads each module's persistent fields first (`FieldsText`). The full save (`OnSave`) runs only when
    the fields changed (or the first time); otherwise the last full save is returned.
  - `SaveVesselState()` (per vessel, per step): the last vessel-module save stands until the vessel's parts change; the step clears
    the cache when a vessel was modified (`_vesselSaves.Clear()` beside `_modifiedVessels.Clear()`).
- `sim/Presentation/DemoFreePlaySession.cs`: `CurrentWarpRate` (read-only, for the harness).
- `godot/Scripts/Harness/Editor/EditorCheck.AutopilotAscent.cs`
  - `[ascent-sample]` log line per sample; `hdg=` and `warp=` in the sample.
  - Engage: `IsEngageControl` (Button or Toggle, text "Engage", not "Disengage"); polled for 15 s before the check; the failure
    message lists the window's controls.
  - Menu: the MechJeb toolbar button by its exact owner, else any owner containing "MechJeb"; the failure lists the toolbar owners.

## Runs (Kerbal X, `editor-part-mods -mods-parts 0 -mods-flight-computers 1 -mods-autopilot ascent`, `PERIAPSIS_MODHOST_NATIVE=1`, `--max-fps 30`, `--audio-driver Dummy`, `-mod-log info`, install `KSP-modtest` read only, temp saves)

- Run 1 (before the fixes, DBS in the native set): `Trying to clear buffer storage` 222 lines at 1,040 log lines, every step. 13 samples at the pad. The ascent window
  and its Engage were not found (no MechJeb window or toolbar button at all).
- Run 2 (after the part gate, before the vessel gate): 1,031 log lines, 73 spam lines; still spamming.
- Run 3 (both gates, DBS in the native set): 1 spam line in 966 log lines. The flight-computer check then failed (no MechJeb button).
- Run 4 (both gates, DBS out of the native set): the MechJeb button still absent; the run was stopped there.

Numbers for the spam are over the same log length in the same kind of run, not over a full 20-minute ascent. A full run was not reached.

## Not verified

- **Orbit: not reached; no ascent measured.** The Kerbal X in the owner's `KSP-modtest` install never got a MechJeb core or toolbar
  button in any of the four runs here, so the autopilot never existed in the flight. The native set used here is six to seven mods
  (MechJeb2, KerbalEngineer, TriggerTech, 001_ToolbarControl, 000_ClickThroughBlocker, StockAlarmClockDisabler, plus DBS in runs 1-3). Plan 1862's
  35-folder list is not in this repo (its run folders are gone). The next step is to find which part or mod list gives MechJeb its core;
  the Engage fix is unverified until a run reaches the window.
- Engage: the new lookup and its poll are untested against a live window.
- The DBS per-step save gate is a behaviour change: a module whose state lives only in `OnSave` (no persistent field changes) is saved
  at the first capture and at vessel changes, not every step. A save-file written by the game takes the last capture.
- DBS's own toolbar and `VesselDataManager` threw at start in run 1 (`DynamicBatteryStorage.Settings.get_HandlerCategories`
  null; `VesselDataManager.FixedUpdate` muted after 10 frames). Not fixed here; the toolbar owner list shows the DBS panel is up.

## Checks

- `dotnet build godot/Periapsis.Godot.csproj`: 0 warnings, 0 errors (after the last change).
- Quick tier, `PERIAPSIS_KSP_INSTALL` = the reference install, `--filter "Tier!=Install&Tier!=Slow"`: `Periapsis.Data.Tests` 1,335 passed; `Periapsis.ModHost.Native.Tests` 222 passed; `Periapsis.Sim.Tests` 6,192 passed, 1 skipped; 0 failed, 0 `error CS`.
- The Godot head builds with 0 warnings after the last change.
