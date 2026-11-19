# 1808-alarm-clock-as-mod.md — The alarm clock as a bundled mod, and the reference example of a Periapsis mod

Status: partly implemented (2026-11-19, see "Outcome" at the end). Owner answers recorded; the Head engine decision is option (a) (ADR-019 amendment in docs/07). Core seams and the clock's sim side are in; the head, strings and mod Head project are open.

**Number.** 1806 and 1807 are taken on the unmerged branch `experimental-native-modssupport` (commits a6d4f070, 53c91406), so this plan takes 1808, not the next free number on `origin/main` (1806). Renumber if those branches are merged first.

**Base branch.** The task named `origin/main`. The mod layer this plan builds on is mostly on `experimental-native-modssupport` (188 commits ahead of `origin/main`, ADR-020, `modhost/`, plan 1728). See open question 1. File references below are `origin/main` unless marked `[exp]` (read with `git show a6d4f070:<path>`).

## Goal

Periapsis's alarm clock is a bundled mod: it ships with the game, is on by default, and appears in the Mods menu, where a player can switch it off (for example when they install another alarm-clock mod). With it off, the game has no alarm clock, no alarm button, no alarm firing and no warp stop for alarms, and the player's alarms stay on disk untouched. The same project is the worked example a mod author copies, so it is written as one: each step of how a mod is found, registers itself, keeps its save data, and hooks the UI and the warp is documented in place.

## Findings

### 1. Where the alarm clock lives now

- **Model (pure sim).** `sim/Alarms/AlarmClock.cs`: `AlarmType` (line 14), `AlarmWarpAction` (38), `Alarm` (46), `AlarmClockSettings` (117), `AlarmClock` (136) with add, remove, reschedule, `SetMargin`, `MoveEvent`, `Acknowledge`, `Fire(now)`, `NextPendingUt`, the warp rule `LimitWarpRate` and the step rule `LimitStepSeconds`, and the file (`ToCfg`, `Parse`). `sim/Alarms/AlarmEvents.cs` (SOI crossings and apsides) and `sim/Alarms/TransferWindows.cs` (planet-to-planet windows) are also in `sim/Alarms/`, but the transfer planner and target code use them too (`sim/Presentation/DemoFreePlaySession.TransferTarget.cs:74`, `sim/Vessel/CheapestTransfer.cs`, `sim/Vessel/HohmannPlanner.cs`). They are orbit maths, not clock behaviour.
- **Session (sim).** `sim/Presentation/DemoFreePlaySession.Alarms.cs`: the clock held by the session (`Alarms`, line 19; `UseAlarmClock`, 22), `TickAlarms` (62, called from `Step` at `DemoFreePlaySession.cs:3725`), `OnAlarmFired` (72, posts the toast with `PostMessage`), vessel lookup, the predicted-event refresh `RepredictAlarms` (311, every 500 ms wall), the alarm factories (`AddManualAlarm`, `AddManoeuvreAlarm`, `AddSoiAlarm` 256, `AddApsisAlarm`, `AddTransferWindowAlarm` 292), and `AlarmSwitchRefusal` / `AlarmWarpRefusal` (125). The warp rule is applied in `DemoFreePlaySession.cs:5598` (`ClampWarpRateCore`). `AlarmLimitedRate` (57) and `AlarmLimitedStep` are used by the hub and the station.
- **Persistence.** One file per game: `alarms.cfg` in the game's folder (`sim/Save/GameFolder.cs`: `AlarmsFileName` 694, `ReadAlarms` 668, `WriteAlarms` 684). Each save point has a copy `<point>.alarms.snap` (`AlarmsSnapshotExtension` 516; copied at 493, restored at 544-546, deleted at 712; listed in `PointExtensions` 58). The format is the original's `AlarmClockScenario` node, and the file name and node name are byte-match strings.
- **Head.** `godot/Scripts/Boot.Alarms.cs` (`HandleFiredAlarms`: sound, then open the window, the message is the session's). `godot/Scripts/Ui/AlarmStore.cs` (static clock per game, `Use` at `godot/Scripts/Boot.cs:805`, shared with the session at 808, saved on every `Changed`). `godot/Scripts/Ui/AlarmClockWindow.cs` (568 lines, one window class, used three times). Its three hosts: the flight HUD (`godot/Scripts/Hud.cs:352`, rail button via `ToolRail.AlarmsId`, 380; the rail list `godot/Scripts/Ui/ToolRail.cs:73`; icon `godot/Scripts/Ui/ToolIcons.cs:43`), the hub (`godot/Scripts/Hub/HubView.cs:75-83` rail button, `BindAlarms` 533, `ToggleAlarms` 545; `godot/Scripts/Hub/Boot.Hub.cs:146` and `WarpHubToAlarm` 1203), and the tracking station (`godot/Scripts/Tracking/TrackingStationView.cs:109-129` top-bar button, `ShowAlarmClock` 134). The sound: `godot/Scripts/Audio/FlightSound.cs:519` `PlayAlarm`, with `sim/Presentation/FlightSoundDirector.cs:245` `AlarmShot`.
- **Warp stop.** Three places: the session's warp rule (`DemoFreePlaySession.cs:5598`), the warp kill after a fired alarm (`godot/Scripts/Boot.cs:1537-1538`, `TakeWarpKillRequest`, which puts the head's warp to 1x), and the hub's and station's own warp (`Boot.Hub.cs:1223`, `1251`, `1266`).
- **Harness.** `godot/Scripts/Harness/Hub/AlarmClockCheck.cs` (609 lines), scenario name `alarm-clock` (line 28), reached from `godot/Scripts/Boot/BootFlow.cs:414` and `529`. It writes and reads `alarms.cfg` and checks the file's keys (line 377).
- **Tests.** `tests/Periapsis.Sim.Tests/AlarmClockTests.cs` (591 lines, 22 facts). Other test classes touch the clock: `InnerPlanetTransferTests`, `MultiLapEncounterTests`, `NodesOnLaterPatchesTests`, `TrackingClearDebrisTests`, `GameCalendarTests`.
- **Strings.** `#PERI_al_*` and `#PERI_tool_alarms*` in `data/Strings/*.cfg` (seven languages).
- **Decision on record.** `docs/plans/1391-alarm-clock.md` (Owner request, 2026-11-02) says the clock "belongs in the game itself ... not as support for the alarm-clock mod". This plan reverses that decision on the owner's new request. The 1391 doc should get a dated note when this plan lands.

### 2. The mod API today (`origin/main`, and `[exp]`)

- **`IPeriapsisMod`** (`data/Mods/IPeriapsisMod.cs`): `Name`, `Modules` (part behaviours), `Aliases`, `ModuleNotes`, `CompatibilityNotes`, `HiddenObjects(part)`, `ResolvePartModels`. Every member has a default. Nothing in it reaches the UI, the clock, the save or the warp. It is a part-module and model registry only.
- **`ModPlugins`** (`data/Mods/ModPlugins.cs`): finds every non-abstract `IPeriapsisMod` with a parameterless constructor in assemblies named `Periapsis.Mod.*` (already loaded, or a file of that name beside the program). Found once, sorted by assembly name. It does **not** read the enabled set: `ModPlugins.Installed` is used unconditionally by `ModuleBehaviourRegistry.cs:30`, `ModuleFamilies.cs:18`, `ModdingSurfaceDoc.cs:78`, `ModCompatibilityNotes.cs:42`. So today a sim-side mod cannot be switched off from the Mods menu.
- **`ModuleFamilies`** (`data/Parts/Modules/ModuleFamilies.cs:18`): reads each mod's `Aliases` to map a mod's module names to stock ones.
- **`ModHeads`** (`sim/Presentation/ModHeads/ModHeads.cs`): `IPeriapsisModHead` with `Scenarios`, `ScienceScripts`. Harness hooks only. No window, no rail button, no sound, no save hook.
- **`ExternalModules`**: on `origin/main` the hook is absent (`sim/World/ExternalModules.cs` does not exist there). On `[exp]` it is the provider for the native host (`ExternalModules.Provider`, README in `modhost/README.md`), and it has `ToolbarButtons`/`ToolbarPress` (plan 1619), which add mod toolbar buttons to the flight tool rail. That is the one head-side UI hook that exists.
- **Enable and disable.** `data/Settings/EnabledModsSettings.cs` (key `EnabledMods`, `Read`, `Write`, `StartSet`, `RecordLoaded`) and `data/Content/ModSet.cs` (a set of install folder names). The Mods menu (`godot/Scripts/Boot/StartMenu.cs:118, 146, 302`) lists `ModFolderInfo` rows (`data/Content/ModFolderReport.cs:6`) from the install's `GameData`. "No saved set, or a mod not in it, means disabled" (`godot/Scripts/Boot/BootFlow.Mods.cs:41`). Turning a mod on or off takes a restart (`BootFlow.Mods.cs:123`, "Restart with").
- **Native-host discovery `[exp]`.** The native host takes its folders from the enabled set (`modhost/README.md`, `NativeModuleProvider.ResolveFolders`), so the Mods menu controls what runs there.
- **Plugin host `[exp]`.** `api/Plugin.cs` (`IPlugin`, `IPluginContext`, `[PeriapsisPlugin(id, level)]`) and `modhost/ModCatalogue.cs` load plugin DLLs in collectible contexts. Its only caller is the harness `godot/Scripts/Harness/Flight/ModsCheck.cs:124`. It registers part modules with `OnFixedSimStep`. It has no UI, save or time hooks either. The owner's "Periapsis's own mod style" could mean this, not `IPeriapsisMod` (open question 2).
- **What a clock mod is missing** (each is a seam in the Design section):
  - an enable gate for bundled mods, and a way to list them in the Mods menu;
  - per-game save data a mod owns (read on load, written on change, copied with save points, kept when the mod is off);
  - a time hook (run each step, fire when due, cap the warp and the step before a due time, and ask the head for a 1x warp);
  - a head UI hook (a window, a rail button in the flight, hub and station, a sound);
  - a place for the clock's text (the strings are one shared table, which a mod can use only if it is loaded in the same way).

### 3. Build, shipping and the saves

- **Build.** Each mod is a project under `mods/<Name>/Sim` (assembly `Periapsis.Mod.<Name>`, referencing `data/` only, ADR-019) and optionally `mods/<Name>/Head`. `mods/Mods.props` (one `ProjectReference` per Sim project, 8 today) and `mods/Heads.props` (2 Head projects) are the one list each. `godot/Periapsis.Godot.csproj:39` and `:41` import them, so the DLLs are copied beside the program.
- **Release.** `godot/build-export.ps1:72` copies every `.dll` of the export folder (`.dll`, `.json`, `.cfg`, `.exe`, `.pck`). A bundled mod DLL in the build therefore reaches the release folder without a change to the export script. `.github/workflows/distributable-build.yml` was not traced further (open question 6).
- **Where it is found at runtime.** `ModPlugins.LoadAssemblies` takes loaded assemblies and `AppContext.BaseDirectory` files named `Periapsis.Mod.*.dll` (`data/Mods/ModPlugins.cs`). The bundled mod needs no install folder.
- **Saves when the mod is off.** Nothing in the clock's data lives in the `.sfs`. It lives in `alarms.cfg` and the `.alarms.snap` copies. If the mod stops reading and writing them, the files stay as they are: nothing deletes them, and re-enabling the mod shows the same alarms again. The save-point code (`GameFolder.cs:493, 544-546, 712`) must keep copying the file even while the mod is off, so the copies stay in step with the save points. That is the generic rule this plan sets (see Design, 4).

## Design

The rule: **the core names no mod.** It gets generic seams (a bundled mod's save file, a time listener, a warp limiter, a head contribution) and the alarm clock is one user of them. The alarm words, the clock file and the window stay in the mod. The orbit maths that the transfer planner also uses stays in the core, under a neutral name (for example `sim/Orbit/` or `sim/Transfer/`), so it is no longer under `sim/Alarms/`.

1. **Bundled mods and their enable state.** A mod can be built in (its assembly is always beside the program, as now) and declares a stable id and a display name. The Mods menu lists the built-in mods next to the install folders, with a "built in" tag. The enabled set stores their ids as it stores folder names. A built-in mod is on when the saved set does not name it (the default is on); the rule "not in the set means disabled" stays for install folders. `ModPlugins.Installed` becomes the enabled subset, so `ModuleBehaviourRegistry`, `ModuleFamilies`, the docs generator and the head registry all see only the mods the player enabled. Toggling needs a restart, as the install-folder mods do today.

2. **Per-game save data a mod owns.** A mod declares the file names it keeps in the game's folder (the clock's is `alarms.cfg`). The core gives it a read on game start, a write on change (the clock's `Changed` event, as `AlarmStore` does now), and it copies the files into save points and back on a revert, in the same places `GameFolder` copies `alarms.cfg` now (lines 493, 544-546, 712). The copy happens whether the mod is on or off: a disabled mod's files are copied but never read or written. The file name stays `alarms.cfg` (the original's file, with a byte-match node name inside), so existing saves need no migration.

3. **A time hook.** Three generic seams, each a list the core asks in order:
   - a **listener** given the universal time at the end of each session step (replaces `TickAlarms` at `DemoFreePlaySession.cs:3725`, so it runs in every scene as today);
   - a **warp limiter** that returns the warp rate it allows at a time, and the step it allows (replaces the two `Alarms.Limit*` calls at `DemoFreePlaySession.cs:5598` and `DemoFreePlaySession.Alarms.cs:57-58`); the core takes the lowest;
   - a **request queue** the head drains each frame (replaces `TakeWarpKillRequest` and `TakeFiredAlarms`, `Boot.cs:1537-1540`): a listener may ask for a 1x warp and post a sound or a window request. The head's existing `HandleFiredAlarms` becomes the mod head's job, so the head no longer knows what an alarm is.
   The message the alarm posts uses the existing `PostMessage` (no change). The hub and the station keep their own warp; they call the same limiter, through the same accessor the session has now.

4. **A head UI hook.** A head mod contributes: a window (built by the mod's head through a factory the head gives it), a tool-rail entry (flight, `ToolRail.Tools` at `godot/Scripts/Ui/ToolRail.cs:61-73` gets a list of contributions after its stock tools), a hub-rail entry (`HubView.cs:75-83`) and a station top-bar entry (`TrackingStationView.cs:109-129`), each with an icon the mod supplies and a tooltip string key. The stock `ToolRail` order and the mod entries follow the rail's fit layout (plan 1797). On `[exp]` the native host's `ToolbarButtons` path (plan 1619) is the model to match, so the two do not grow apart. The window's three hosts are a parameter (`outsideFlight`, `warpTo`), not three classes. The head contribution is registered by the head project's own registry (`ModHeads` finds it; no core change beyond the contribution list).

5. **The sound.** The mod's head plays its own alarm sound through the existing `FlightSound` clip path (`PlayAlarm` is generic; its name is the only alarm word). Move the `AlarmShot` helper into the head mod, or leave it as a generic "UI clip" helper; decide in the task (open question 8).

6. **Strings.** The mod's words go in its own string files under the mod folder, read through the same localisation loader as the core strings. A mod with no translation falls back to English. If the loader cannot read a mod's files, the mod is reported, not skipped (the ADR-019 rule for `ModPlugins`).

7. **Mods menu copy.** The built-in row shows the mod's name and one line from its `Name` text; no translation work is needed beyond what the menu already does.

### The mod's layout (the example)

```
mods/AlarmClock/
  README.md                      how to write a Periapsis mod, using this one as the example
  Sim/Periapsis.Mod.AlarmClock.csproj
  Sim/AlarmClockMod.cs           IPeriapsisMod: id, name, save files, the time listener and warp limiter
  Sim/AlarmClockModel.cs         the clock (moved from sim/Alarms/AlarmClock.cs)
  Sim/AlarmClockFile.cs          the alarms.cfg reader and writer (moved from AlarmClock.ToCfg/Parse)
  Sim/AlarmClockSession.cs       firing, prediction, factories (moved from DemoFreePlaySession.Alarms.cs)
  Sim/AlarmClockStrings/*.cfg    the mod's words
  Head/Periapsis.Mod.AlarmClock.Head.csproj
  Head/AlarmClockHead.cs         IPeriapsisModHead: the window, the rail, hub and station entries, the sound
  Head/AlarmClockWindow.cs       (moved from godot/Scripts/Ui/AlarmClockWindow.cs)
  Head/AlarmClockCheck.cs        the alarm-clock harness scenario (moved)
  Tests/                         the clock's unit tests (moved from AlarmClockTests.cs)
```

Every file in this tree carries the licence header, and every type and member has a doc comment and an inline comment on each step (owner, 2026-11-19: "the clock mod is the reference example, so its code should be deliberately over-documented"). The comments say how the mod is discovered (`ModPlugins`), how it registers (its constructor and the id), what each save file is for, and what each hook does and why the core calls it.

`mods/Mods.props` gets one line, `mods/Heads.props` one line. `mods/AlarmClock/README.md` is the example's own manual (the one README this plan asks for: the owner asked for it by name).

## File Changes Summary

| File | Change | Rationale |
|------|--------|-----------|
| `sim/Alarms/AlarmClock.cs` | Move to `mods/AlarmClock/Sim/` | The clock is the mod's model |
| `sim/Alarms/AlarmEvents.cs`, `sim/Alarms/TransferWindows.cs` | Move to a neutral orbit or transfer folder, rename namespace | Used by the transfer planners, not clock-only |
| `sim/Alarms/AlarmTexts.cs` | Move to the mod | Alarm words |
| `sim/Presentation/DemoFreePlaySession.Alarms.cs` | Split: firing and factories to the mod; the session keeps no alarm names | Core names no mod |
| `sim/Presentation/DemoFreePlaySession.cs` (`:3725`, `:5598`) | Replace the alarm calls with the listener and the warp limiter | Generic seams |
| `sim/Presentation/DemoFreePlaySession.TransferTarget.cs` | Only the import path | Moved orbit maths |
| `sim/Vessel/CheapestTransfer.cs`, `sim/Vessel/HohmannPlanner.cs` | Only the import path | Moved orbit maths |
| `sim/Save/GameFolder.cs` | Replace `ReadAlarms`/`WriteAlarms` and the alarm snapshot lines with the generic per-mod save files | Core names no mod |
| `sim/Presentation/FlightSoundDirector.cs` | Maybe move `AlarmShot` to the head mod | Mod owns its sound |
| `data/Mods/IPeriapsisMod.cs` | Add the id, display name, save files, time listener, warp limiter | Seams 1-3 |
| `data/Mods/ModPlugins.cs` | `Installed` becomes the enabled subset; built-in ids | Seam 1 |
| `data/Settings/EnabledModsSettings.cs` | Built-in ids in the saved set; default on for built-ins | Seam 1 |
| `godot/Scripts/Boot/BootFlow.Mods.cs`, `StartMenu.cs` | Mods menu lists built-in rows | Seam 1 |
| `sim/Presentation/ModHeads/ModHeads.cs` | Head contributions (window, rail, hub, station) | Seam 4 |
| `godot/Scripts/Boot.Alarms.cs` | Becomes the mod head's listener; the core keeps only the generic request drain | Seam 3 |
| `godot/Scripts/Boot.cs` (`:805-808`, `:1537-1540`) | Generic calls instead of alarm calls | Seams 2-3 |
| `godot/Scripts/Ui/AlarmStore.cs` | Moves to the mod head (the per-game clock holder) | Mod owns its clock |
| `godot/Scripts/Ui/AlarmClockWindow.cs` | Moves to `mods/AlarmClock/Head/` | Mod's window |
| `godot/Scripts/Harness/Hub/AlarmClockCheck.cs` | Moves to the mod head | Scenario stays `alarm-clock` |
| `godot/Scripts/Hud.cs`, `Hub/HubView.cs`, `Hub/Boot.Hub.cs`, `Tracking/TrackingStationView.cs`, `Tracking/Boot.Tracking.cs`, `Tracking/TrackingStationController.cs`, `Ui/ToolRail.cs`, `Ui/ToolIcons.cs`, `Audio/FlightSound.cs` | Stock alarm references replaced by the contribution list; the alarm icon and rail entry move out | Seam 4 |
| `data/Strings/*.cfg` | Remove `#PERI_al_*` and `#PERI_tool_alarms*` keys; add to the mod's string files | Mod's words |
| `mods/Mods.props`, `mods/Heads.props` | One line each | Build the mod |
| `mods/AlarmClock/Sim/*`, `mods/AlarmClock/Head/*`, `mods/AlarmClock/Tests/*`, `mods/AlarmClock/README.md` | New | The mod and its example docs |
| `tests/Periapsis.Sim.Tests/AlarmClockTests.cs` | Move to the mod's tests | Clock tests |
| `tests/Periapsis.Sim.Tests/InnerPlanetTransferTests.cs`, `MultiLapEncounterTests.cs`, `NodesOnLaterPatchesTests.cs`, `TrackingClearDebrisTests.cs`, `GameCalendarTests.cs` | Only the import path, or the clock wiring they use | Shared callers |
| `docs/plans/1391-alarm-clock.md` | Dated note: the clock is now a bundled mod (plan 1808) | Decision reversed |
| `docs/42-modding-surface.md`, `docs/43-mod-compatibility.md` | Regenerated rows (`tools/modding-doc.ps1 -Write`) | Table is generated from the registries |

## Implementation Order

1. Neutral seams in the core, with no behaviour change: the per-mod save files in `GameFolder`, the time listener and warp limiter list, the request queue, the contribution list for the rail, hub and station. Nothing moves yet; the stock clock is wired through the seams so the harness scenario keeps passing.
2. Built-in mods: id and display name on `IPeriapsisMod`, the enable gate in `ModPlugins`, the saved set with built-in ids and the default-on rule, the Mods menu rows.
3. Move the pure clock (model, file, firing, factories) into `mods/AlarmClock/Sim`, and the orbit helpers into their neutral folder. Tests move with them.
4. Move the head (window, store, harness scenario, rail and hub and station entries, sound) into `mods/AlarmClock/Head`, and remove the stock alarm wiring from the core.
5. Add `mods/AlarmClock/README.md` and the over-documented comments; add the two props lines.
6. Regenerate the modding doc tables, add the 1391 dated note, and run the verification below.

## Verification

Functional (harness, `-harness alarm-clock` and the new variants; background runs only, low quality, 30 fps cap):

| Check | Expected |
|---|---|
| Fresh game, mod on by default | Alarm button in the flight rail, hub rail and station top bar; a manual alarm fires with its toast and sound |
| Mod switched off in the Mods menu, restart | No alarm button anywhere; no alarm fires; a warp is not capped by an alarm; `alarms.cfg` bytes unchanged after a full run |
| Switched off, then on, restart | The same alarms are back, unchanged; the due one fires once |
| Save point taken while off, then loaded while on | The alarm list in the point matches the one at the save |
| Manoeuvre-node alarm, burn-time margin | Same times as today (`AlarmClockTests` numbers unchanged) |
| Warp to an alarm from the hub | Stops within the same tolerance as before |

Regression (existing tests must pass unchanged in value): `AlarmClockTests` (22 facts, moved), `InnerPlanetTransferTests`, `MultiLapEncounterTests`, `NodesOnLaterPatchesTests`, `TrackingClearDebrisTests`, `GameCalendarTests`; the `alarm-clock` harness scenario and the `ModListCheck` harness.

New tests:
- Disabled bundled mod: no listener, no warp limiter, no head contribution; `ModPlugins.Installed` excludes it.
- Built-in default: a saved set that does not name the built-in still enables it; a saved set that names it without the built-in disables it.
- Save files: a disabled mod's files are copied with a save point and not read; a re-enabled mod reads them.
- Architecture: no alarm word in the core (a grep-style test over `sim/`, `data/` and `godot/Scripts/` except the registries), like `ModdingSurfaceDocTests`.
- The example's comments: a test that every type in `mods/AlarmClock` has a doc comment (reflection over the assembly's public types).

Build: `dotnet build Periapsis.sln` with no new warnings, `godot/Periapsis.Godot.csproj`, the export folder contains `Periapsis.Mod.AlarmClock*.dll`.

Quick tier per AGENTS (`--filter "Tier!=Install&Tier!=Slow"`) plus the targeted tests; the orchestrator runs the full suite.

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---|---|---|
| The core's seams change the warp path (the hottest code in the session) | High | Seams 1-3 land first with no behaviour change; the warp numbers are compared before and after on the harness (`alarm-clock` and the hub warp) |
| Built-in default-on conflicts with today's "not in the set means disabled" rule | Medium | The rule changes only for built-in ids; a test pins it |
| A disabled mod still copies `alarms.cfg` into save points | Low | Intended: the copy is a file copy, not a read; the test covers it |
| Restart needed to switch the mod on or off | Medium | Same as install-folder mods today; the menu says so |
| The head contribution list changes the rail's layout (plan 1797 fit) | Medium | Same fit code; the `ToolRail` harness check (plan 1797) runs |
| Moving orbit maths out of `sim/Alarms/` breaks the transfer planner | Medium | The moved files are the same code; the transfer tests run |
| Some other mod names the same tool rail entry or the same file name | Low | Ids are per mod; a clash is reported at load, not merged |
| Two alarm-clock mods on at once | Low | Out of scope: the open question asks whether the mod should detect and refuse a second one |
| Over-documentation drifts from the code | Low | The doc-comment test; the README points at the file names, not at line numbers |

## Owner answers (2026-11-19) and the blocker they exposed

The owner answered the open questions below in chat on 2026-11-19 and said to start. The answers are recorded in the table that follows. Answer 2 supersedes Block 2 of the task doc (the enable gate and the Mods-menu rows).

| # | Owner answer |
|---|---|
| 1 | Base is `origin/main`, not the mod branch. The branch `1808-alarm-clock-as-mod` is cut from `origin/main`. |
| 2 | On `main` the mod cannot be switched off yet, and that is fine. No enable gate, no Mods-menu row, no saved-set change. It loads like any mod under `mods/`. This drops Block 2 of the task doc and the "switch off" rows of the Verification table. |
| 3 | Mod style is `IPeriapsisMod` in `mods/AlarmClock/{Sim,Head}`, id `AlarmClock`. Plan 1391's decision (the clock belongs in the game, not in a mod) is reversed: the clock leaves the core. |
| 4 | Keep the file name `alarms.cfg` (no migration). `AlarmShot` moves into the head mod. If another alarm-clock mod is installed, both run (no refusal, no detection). |
| 5 | The mod's code is deliberately over-documented as the reference example: a doc comment on every type and member, an inline comment on each step saying why. A `mods/AlarmClock/README.md` explains how to write a Periapsis mod using this one. |
| 6 | Core seams stay generic. No mod name in core code (`sim/`, `data/`, the core parts of `godot/`). |

### Blocker found while preparing Block 4 (needs an owner decision)

ADR-019 (`docs/07-architecture-decisions.md`, line 345) says a mod's `Head` project is engine-neutral: it references `sim/Presentation/ModHeads` and never an engine, and the Godot head implements the host interfaces (`ModHarnessHost`, `ScienceCheck.ModScripts`). The alarm window (`godot/Scripts/Ui/AlarmClockWindow.cs`, 568 lines) is Godot `Control` code, and so are the rail, hub and station entries, the sound call (`FlightSound.PlayAlarm`) and the harness scenario (`AlarmClockCheck.cs`, 609 lines). Under ADR-019 those cannot move to `mods/AlarmClock/Head` as they are. Options:

- (a) Amend ADR-019: a mod's Head may reference the Godot head's assemblies (the alarm clock's Head project only). Smallest change; the core stays neutral, but one mod head is engine-bound.
- (b) Keep the window and its scenario in `godot/`, under a topic folder, and let the mod's Head project hold only the engine-neutral part (the contribution descriptions, the scenario name, the strings). The mod is then not self-contained on the Godot side, which bends the "one folder per mod" reading of ADR-019.
- (c) Build an engine-neutral UI host (window, list, button, text field) in `sim/Presentation/ModHeads` and port the window onto it. Largest change; a new host interface the core must keep stable.

Recommendation: (a), recorded as an ADR-019 amendment, because it keeps the window's code where it is written and the mod self-contained. Until the owner chooses, Block 4 does not start.

### Status at the end of this pass

- The plan answers are recorded above. No code changed.
- Block 1 (core seams) is not started. It changes the warp and step path (`DemoFreePlaySession.cs:3725`, `:5598`), and its acceptance needs the `alarm-clock` and hub-warp harness numbers recorded before the change. Blocks 3 to 6 depend on Block 1.
- Not done: Blocks 1 to 6, the warning count, the harness runs, the export check, the doc regeneration and the plan 1391 dated note.

## Open questions after the owner's answers

1. Option (a), (b) or (c) of the blocker above for the Godot-side window, scenario and sound.
2. Whether the Head project may reference Godot (follows from 1; only the alarm clock's Head).
3. The release export: `godot/build-export.ps1` copies every `.dll` of the export folder, so the mod DLL would ship, but `.github/workflows/distributable-build.yml` was not read.

## Outcome (2026-11-19, implementation pass on branch `1808-alarm-clock-as-mod`)

**Status: partly done.** The core seams and the clock's session side are in; the head, the strings and the example's head folder are not. Not merged, not pushed.

**Decisions taken in this pass (not in the owner's answers):**
- Option (a) of the blocker, as the owner chose. A cycle stops a head project referencing the Godot head: the Godot head imports `mods/Heads.props`. The build arrangement is open; the window stays in `godot/` until it is solved. The ADR-019 amendment records the decision and says it is not built yet.
- Block 2 (enable gate, Mods-menu rows) dropped, as the owner's answer 2 says. The "switch off" rows of Verification are dropped with it.
- The clock's session methods are extension methods on `DemoFreePlaySession` in `mods/AlarmClock/Sim/AlarmClockSession.cs`, so the call sites keep their names (`session.AddSoiAlarm(...)` after `using Periapsis.Mod.AlarmClock;`). The per-session state lives in a `ConditionalWeakTable` in `AlarmClockMod`. This kept churn down; the head still calls the clock through the same names.
- `TakeFiredAlarms` now reads the mod's requests (kind `fired`), so `TakeModRequests(modId)` leaves other mods' requests queued.
- `HandleFiredAlarms` (`godot/Scripts/Boot.Alarms.cs`) still lives in the Godot head and is still called from `Boot.cs` and the hub. Replacing that call with a generic dispatch is open.

**Done:**
- Block 1 (seams, core): `IPeriapsisMod.Id`, `DisplayName`, `SaveFiles` (defaults); `ModPlugins.SaveFileNames`; `sim/Presentation/Mods/IPeriapsisModSession.cs` (session hooks, `ModRequest`, `ModGameFiles`, `ModSessions`); `sim/Presentation/DemoFreePlaySession.Mods.cs` (step hook, lowest warp and step, next stop, request queue, warp reset). `GameFolder` copies, restores, moves and deletes every declared save file (snapshot `<save>.<stem>.snap`), reads and writes game files by name (`ReadGameFile`, `WriteGameFile`). The session holds no alarm name except the `TransferWindows`/`OrbitEvents` maths, which moved to `sim/Transfer` (neutral).
- Block 3 (sim side): `mods/AlarmClock/Sim/` (`Periapsis.Mod.AlarmClock.csproj`, `AlarmClockMod.cs`, `AlarmClockModel.cs`, `AlarmClockSession.cs`, `AlarmTexts.cs`), listed in `mods/Mods.props`. `sim/Alarms/` is gone.
- Block 4 (partial): the Godot head calls the mod (`Session.Alarms()`, `ModLimitedRate`, `ModNextStopUt`, `ModLimitedStep`, `ModSessions.AttachAll`); `AlarmStore.cs` removed (the clock is per session in the mod). The window, harness scenario, sound and rail/hub/station wiring are unchanged and still in `godot/`.
- Block 5 (partial): `mods/AlarmClock/README.md` (the how-to, this mod as the example); ADR-019 amendment in `docs/07`; the dated note in `docs/plans/1391-alarm-clock.md`; plan 1808 entry in `docs/00-project-plan.md`; `OwnTextTests` reads `mods/` for `#PERI_` keys (the clock's keys are asked from there).
- Block 6 (partial): the 22 `AlarmClockTests` facts, `GameCalendarTests`, `InnerPlanetTransferTests`, `MultiLapEncounterTests`, `NodesOnLaterPatchesTests`, `TrackingClearDebrisTests` and `StarOrbitNodeCostTests` run against the moved code with the same expected values; the existing snapshot test (`quicksave` copy) covers the save-point copy.

**Numbers:**
- Quick tier (solution filter `Tier!=Install&Tier!=Slow`): Data `Passed! 1360 of 1360`; Sim `Passed! 6205 passed, 1 skipped, 0 failed` (the one skip is `ModCompatibilityDocTests`, a census test). The alarm and transfer classes alone: 81 of 81.
- Harness `alarm-clock` (background, `--max-fps 30`, `--audio-driver Dummy`, temp saves and settings), exit 0, `failures: []` in both runs after the change:

| Measure | Before | After run 1 | After run 2 |
|---|---|---|---|
| `hubOvershootSeconds` | 0 | 0 | 0 |
| `stationOvershootSeconds` | 0.001 | 0.001 | 0.001 |
| `flightOvershootSeconds` | 0.056 | 0.049 | 0.039 |
| `flightWarpGrantedAt30s` | 24.25 | 24.222 | 24.222 |
| `alarmSoundsStarted` | 3 | 3 | 3 |
| `stationMaxWarp` | 50 | 50 | 50 |

The flight overshoot moves run to run (0.039 to 0.056), so it is noise. The warp-granted time is 0.028 s lower in both runs after the change, deterministically, and no cause was found in the warp path (the same clock, the same call order). It is recorded here, not explained.

- Warnings: the baseline `dotnet build godot/Periapsis.Godot.csproj` had 0 warnings; the Godot head builds with 0 warnings after the change (`0 Warning(s)`). The no-incremental solution build is in the hand-back.

**Not done (open):**
- Block 4: the head is not moved to `mods/AlarmClock/Head/`; the window, rail, hub and station entries, the sound (`AlarmShot` still in `sim/Presentation/FlightSoundDirector.cs`) and the `alarm-clock` scenario are in `godot/`. The contribution list for rail, hub and station does not exist yet.
- Block 2: dropped by the owner's answer 2. The `IPeriapsisMod` id is there; the enable gate is not.
- Block 5: the strings (`#PERI_al_*`, `#PERI_tool_alarms*`, `#PERI_sim_al_*`) stay in `data/Strings`; a mod has no own string files yet. The `Periapsis.Mod.AlarmClock.Head` project does not exist.
- Block 6: the new tests from the Verification table (default-on rule, the enable gate, the architecture check that no alarm word remains in the core, the doc-comment check over `mods/AlarmClock`) are not written, and the `mods/AlarmClock/Tests` folder does not exist (the tests stay in `tests/Periapsis.Sim.Tests`).
- `tools/modding-doc.ps1 -Write` (generated tables) is run in the hand-back if it ran; see the commit.
- The export was not run. `godot/build-export.ps1` copies the export folder, and the build output holds `Periapsis.Mod.AlarmClock.dll` beside the other mod DLLs (`godot/.godot/mono/temp/bin/Debug/`), so it ships the same way. `.github/workflows/distributable-build.yml` was read only for its export steps: it runs `godot/build-export.ps1` and `.sh` and does not list DLLs itself.
- Over-documentation: `AlarmClockMod.cs` and `AlarmClockSession.cs` (rewritten in this pass) have a doc comment on every type and member and a comment on each step. `AlarmClockModel.cs` and `AlarmTexts.cs` are the moved files with their original comments, which are not per step, and the clock's `Parse`/`ToCfg` are not yet explained step by step. The requirement is partly met; the test that checks every public type has a doc comment is not written.

### Pass B (2026-11-19, branch `1808-alarm-clock-as-mod`, worktree `C:/tmp/1808-b`, not pushed)

**Status: the clock's strings, the freed-sound guard, the rail placement, the documentation and the boundary tests are in; the head's wiring in `godot/` is still there (a ratchet list, not a move).** Commits: `5ca015d4` (strings and the loader), `88c1a173` (sound guard and rail placement), `dde4e7cb` (documentation), `d715e3a9` (tests), then the test analyzer fix and the export-script fix.

**Done:**
- Strings: the clock's `#PERI_al_*`, `#PERI_sim_al_*` and `#PERI_tool_alarms*` keys (67 per language, seven languages) moved from `data/Strings` to `mods/AlarmClock/Sim/Strings/<code>.cfg`, embedded by the mod's project with the core's logical names. `OwnText.Build` reads the core's tables, then every `Periapsis.Mod.*` assembly's tables (`ModPlugins.Assemblies`); a key already named is not replaced. Five keys the neutral code asks for stay in the core under their names: `#PERI_al_vessel` and `#PERI_al_switch` (the vessels panel), `#PERI_al_body`, `#PERI_al_soi_enter`, `#PERI_al_soi_leave` (`sim/Transfer/OrbitEvents.cs`, `TransferTarget`). Renaming them would have touched seven files for five keys; left for a later pass.
- Sound: `FlightSound.After` checks `GodotObject.IsInstanceValid` before it makes the timer and when it fires, so a repeat due after the scene changed is dropped (no `ObjectDisposedException`).
- Rail: `ModToolContribution` takes an optional `RailBefore` (a stock flight tool's id); `ToolRail.AddExtra` inserts the button in front of it. The clock names `messages`. The flight rail's screenshot shows Alarms directly above Messages.
- Documentation: every type and member of `AlarmClockWindow.cs`, `AlarmClockModel.cs` and `AlarmTexts.cs` has a doc comment (checked by the new test); step comments (what and why) in the window's constructor, form, list and countdown code, the model's `ToCfg`, `Parse`, `NextId`, `Text`/`Untext`, and the texts' `ParseSpan`, `FormatEditable` and `Countdown`. Only comments were added to the window (the diff removes no code line).
- Tests (`tests/Periapsis.Data.Tests/ModBoundaryTests.cs`, five facts): no alarm identifier in the code of `sim/`, `data/`, `godot/`, `godot-modapi/` (comments and strings aside; the harness scenario and a ratchet list excepted); every file on the ratchet list still names the clock; every type and member in `mods/AlarmClock` has a doc comment; the clock is the mod with id `AlarmClock`, name `Alarm clock`, save file `alarms.cfg`; no key sits in two string tables.
- `tools/modding-doc.ps1 -Write` run: `docs/42-modding-surface.md` regenerated, no change in the file (the clock adds no module rows). `docs/43` not changed.
- `godot/build-export.ps1`: its "outside the repository" check was a string prefix test, so `C:\tmp\1808-b-export` was refused as inside `C:\tmp\1808-b`. It now compares whole path segments (found by this pass's export check).

**Open (said plainly):**
- The architecture check is a ratchet, not the full rule. Eight `godot/` files still name the clock in code: `Boot.Alarms.cs` (the harness forwarders), `Boot/BootFlow.cs` (the harness dispatch), `Hub/Boot.Hub.cs` (the hub warp and `SwitchFromAlarmOutsideFlight`), `Hub/HubView.cs`, `Hud.cs`, `Tracking/Boot.Tracking.cs`, `Tracking/TrackingStationController.cs`, `Tracking/TrackingStationView.cs` (the window and button handles named for the clock, and `BindAlarms`). Each needs its own generic name (or the harness reads the head directly) before the file leaves the list.
- The documentation is over every member, but the step comments cover the window's constructor, form, list and countdown code and the model's file and number functions, not every line of every body.
- No enable gate (Block 2, dropped by the owner's answer 2), so the "mod off" harness variant was not run.

**Numbers:**
- Harness `alarm-clock` (`--max-fps 30`, `--audio-driver Dummy`, `--log-file` in the run folder, fresh temp saves and settings, `-install` the reference install): exit 0, `failures: []`. Against the pass A numbers: `hubOvershootSeconds` 0 (0), `stationMaxWarp` 50 (50), `stationOvershootSeconds` 0.001 (0.001), `alarmSoundsStarted` 3 (3), `flightWarpGrantedAt30s` 24.222 (24.222), `flightOvershootSeconds` 0.037 (0.039 to 0.056 across the earlier runs, noise). The log has 0 `ObjectDisposedException` (3 in pass A).
- Quick tier (`dotnet test Periapsis.sln --no-build --filter "Tier!=Install&Tier!=Slow"`): Data `Passed! 1365, 0 failed`; Sim `Passed! 6205, 1 skipped, 0 failed` (the census skip as before).
- Warnings, `--no-incremental`: `dotnet build Periapsis.sln` 0 warnings, 0 errors (after one xUnit2031 warning in the new test was fixed); `godot/Periapsis.Godot.csproj` 0 warnings, 0 errors.

### Pass A (2026-11-19, branch `1808-alarm-clock-as-mod`, worktree `C:/tmp/1808-a`)

**Status: the head is a mod head; the window and the sound moved; the rest of Block 4 and Block 5 stay open.** Not pushed, not merged; the commits are on the branch (`fc893ee0`, `2c239fd1`, `696b9602`, `bc3789dd`, then the README and this note).

**Done:**
- `godot-modapi/` (project `Periapsis.Godot.ModApi.csproj`, its own `nuget.config` restoring Godot only from `godot/.nuget-local`): `Ui/UiKit.cs`, `UiTheme.cs`, `DraggablePanel.cs`, `WindowLayoutStore.cs` and `ToolIcons.cs` moved in with their namespace `Periapsis.GodotHead.Ui` (no caller edit). The Godot head references it.
- Contribution seams in `godot-modapi/Mods/`: `ModUiContributions.cs` (`ModSurface`, `ModToolContribution`, `ModToolSite`, `IModUiHost`, `IModSoundHost`, `IModUiHead`, `ModUi.ToolsFor` and `ModUi.Dispatch`) and `ModToolWindows.cs` (one screen's windows, made once). `ToolIcons.FromSvg` and `ToolIcons.Document` let a mod draw its icon.
- `mods/AlarmClock/Head/` (`Periapsis.Mod.AlarmClock.Head.csproj`, references `godot-modapi` and the Sim project, listed in `mods/Heads.props`; `mods/nuget.config` for its Godot restore): `AlarmClockHead.cs` (the tool, the sound, the request handling, the counts, all over-documented), `AlarmClockWindow.cs` (moved from `godot/Scripts/Ui`).
- The sound: `AlarmShot` left `sim/Presentation/FlightSoundDirector.cs`; the repeat loop left `FlightSound.PlayAlarm`. `FlightSound` implements `IModSoundHost` (`UiVolume`, `ClipSeconds`, `Play`, `After`).
- The Godot head has no alarm name in its rail, hub or station code: `ToolRail.AlarmsId` is gone (the button is `AddExtra` after the stock tools, so it now sits after Messages, not before it); `Hud`, `HubView` and `TrackingStationView` build their mod tool buttons and windows from `ModUi`; `Boot.Alarms.cs` is the generic dispatch (`DispatchModRequests`, `OpenModTool`) and the harness forwarders (`AlarmsFired`, `LastAlarmTitle`, `AlarmSoundsStarted`). `HubView.AlarmClock`/`ToggleAlarms`/`AlarmsButton` and the station's `AlarmClock`/`AlarmsButton` stay as the clock's named handles for the harness.
- The harness scenario stays in the head (`godot/Scripts/Harness/Hub/AlarmClockCheck.cs`); it now names `AlarmClockHead.Key` instead of `ToolRail.AlarmsId` and reads the counts from `Boot`.
- ADR-019 amendment in `docs/07` names `godot-modapi` (the mod Head references it, never the Godot head) and says the mechanism is built.
- `OwnTextTests` also reads `godot-modapi/` for the keys the code asks for (the UI kit moved; without it `#PERI_uik_click_to_fold_or_unfold` read as dead text).
- `mods/AlarmClock/README.md` section 8 rewritten for the Head project.

**Numbers:**
- Harness `alarm-clock` (`-harness alarm-clock`, background, `--max-fps 30`, `--audio-driver Dummy`, `--log-file` in the run folder, temp `-saves`, `-content-settings`, `-game-settings`, `-install` the reference install), exit 0, `failures: []`. Against the Outcome's baseline: `hubOvershootSeconds` 0 (baseline 0), `stationOvershootSeconds` 0.001 (0.001), `flightOvershootSeconds` 0.046 (0.039 to 0.056 noise), `flightWarpGrantedAt30s` 24.222 (24.222 after the seams), `alarmSoundsStarted` 3 (3), `stationMaxWarp` 50 (50). The flight rail's screenshot shows the Alarms button at the foot of the rail and the window open.
- Quick tier: Data `Passed! 1360 of 1360` (after the scan fix above; the first run had one failure, the moved key); Sim `Passed! 6205, 1 skipped, 0 failed` (the Sim run was before the Data fix and touches no Data test).
- Warnings, `--no-incremental`: `dotnet build Periapsis.sln` 0 warnings, 0 errors; `godot/Periapsis.Godot.csproj` 0 warnings, 0 errors (which builds `godot-modapi` and the mod Head too).

**Known, not fixed (report):**
- The delayed repeat of the alarm sound can fire after the flight sound has been freed (the scene changed from the flight to the hub). It logs `ObjectDisposedException` (3 in the harness log, `Periapsis.GodotHead.FlightSound`). The same lambda existed in `PlayAlarm` before this pass; the harness counts are unchanged. A `GodotObject.IsInstanceValid` guard in `FlightSound.After` is the fix, and it would drop the late repeat (and so change the count of a run that leaves the flight mid-repeat). Not done.
- `AlarmClockWindow.cs` (moved) keeps its original comments; it does not yet have the per-step comments the reference-example rule asks for, nor a doc comment on every member. `AlarmClockModel.cs`, `AlarmTexts.cs` and the clock's `Parse`/`ToCfg` are as in the previous pass.

**Still open (pass B and after):** Block 2 (dropped by the owner's answer 2); the strings (`#PERI_al_*`, `#PERI_tool_alarms*`) are still in `data/Strings` (no mod string files yet); the doc-comment test over `mods/AlarmClock`; the architecture test (no alarm word in the core); the `tools/modding-doc.ps1 -Write` regeneration; the plan 1391 dated note is already in; the export folder check.
