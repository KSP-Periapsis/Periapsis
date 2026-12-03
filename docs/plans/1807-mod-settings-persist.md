# Plan 1807: the mods' first-run windows (present, not started)

**Status:** implemented on branch `mod-settings-persist` (from `experimental-native-modssupport`). Scope changed mid-task by the owner's decision (2026-11-18), see below.

## Problem

Three helper DLLs of the mod set show a first-run window on every start: the click-through blocker's one-time focus dialog (Focus-Follows-Mouse or
Click, Accept, "Save as global default"), the toolbar wrapper's intro window, and the stock alarm-clock disabler's first-run dialog. The owner reported
that the focus choice was not kept, so the dialog came back every start.

## Decision (owner, 2026-11-18)

The original plan was to find where the click-through blocker stores its choice (a file under its own `PluginData`, or the save's custom game
parameters) and make it persist. The owner changed the scope: these helper libraries exist only to do the original game's UI plumbing, and the
player should not see their dialogs at all.

- They are **loaded and their API stays callable**. Other mods reference their types and call their windows and toolbar registration.
- Their **own addons are not started**: no first-run dialog, no settings window.
- The list is data in the native host, not in core: `NativeModLoader.PresentNotStartedAssemblies` (assembly names `ClickThroughBlocker`,
  `ToolbarControl`, `StockAlarmClockDisabler`), skipped in `StartAddons` next to the existing `PatchOnlyAssemblies` list (plan 1648).

**Deferred:** general settings persistence for mods (a mod's own config file under `GameData`, or its custom game parameters in the save). Not done
here; the owner may reopen it for mods whose windows still show.

## Change

- `modhost/Runtime/NativeModLoader.cs`: `PresentNotStartedAssemblies`, checked in `StartAddons`.
- `modhost/Tests/SharedLibraryModsTests.cs`: the two "addon started" assertions for the click-through blocker and the toolbar wrapper now assert that
  they are not started (the assemblies are still loaded and asserted so).
- `modhost/Tests/AlarmClockModTests.cs`: `The_stock_alarm_clock_disabler_turns_ours_off` skipped with its reason. Its effect depends on the disabler's
  addon, which is now not started. Recorded in `docs/plans/known-bugs.md`.

## Checks

- Kerbal Alarm Clock (uses the toolbar wrapper and the click-through blocker API): `AlarmClockModTests`, the flight and space-centre tests, passed.
  Its window opens from its toolbar button in both scenes.
- Census and shared-library mod tests passed with the mod folders of the owner's copy (`PERIAPSIS_MOD_CORPUS`).
- Two starts of the harness `boot` scenario with the mods `000_Harmony, 000_ClickThroughBlocker, 001_ToolbarControl, StockAlarmClockDisabler,
  TriggerTech, SCANsat, KerbalEngineer` and the same `-saves` folder: start 1 (new games seeded) and start 2 (loads the saved game through the menu,
  `-boot-load`) both passed. No dialog window appears on the main menu or in the loaded flight (screenshots in `C:\tmp\ctb-shots`). The log has no
  start line of the three addons.
- Not checked: SCANsat's and Kerbal Engineer's own windows in a flight (`-harness scansat-flight` needs a scanner craft file this run did not make).
  The Kerbal Alarm Clock window test is the check of a window that uses the shared API.
- Quick tier (`dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`): Data 1330 of 1330 and ModHost 113 of 113 passed. Sim 6186 of 6188
  passed, 1 skipped, 1 failed: `SolarPanelShadeTests.One_measurement_on_a_600_part_craft_costs_well_under_a_millisecond_per_cast_set`, a timing
  assertion on a machine running other agents. Run alone it passed (22 of 22). Not related to this change (it touches only modhost).
- Warnings: `dotnet build Periapsis.sln --no-incremental` and `godot/Periapsis.Godot.csproj --no-incremental` 0 warnings.

## Outcome

- The focus dialog is the click-through blocker's own addon window (owner id `ClickThroughFix.OneTimePopup`, the same id the flight and
  harness checks already name). Why its choice was not kept was not investigated, since the addon is no longer started.
- Stock alarm-clock disabler: with its addon not started its patches never install, so our stock-style alarm clock stays on. Open, owner's call (see
  `docs/plans/known-bugs.md`).
- Deferred: general persistence of mod settings (see Decision).
