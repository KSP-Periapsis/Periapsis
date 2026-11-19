# 1808-alarm-clock-as-mod-task.md — Task for the implementation agent

Status (2026-11-19): the owner answered the plan's questions (base `origin/main`; no enable gate, so Block 2 is dropped; the mod is `AlarmClock`, id `AlarmClock`). The owner chose ADR-019 option (a) (amended in docs/07). Implementation pass: Blocks 1 and 3 done (sim side), Block 4 partly (the head is still in `godot/`), Blocks 5 and 6 partly; Block 2 dropped. See the plan's "Outcome" for what is open and the numbers.

Read `docs/plans/1808-alarm-clock-as-mod.md` for the full context, findings and design. Do not start until the owner has answered its open questions and said "implement". Work in your own worktree under the session scratchpad, on a branch named `1808-alarm-clock-as-mod` cut from the base branch the owner names (plan open question 1). Stop before committing.

## Requirements that apply to every block

- **Over-documentation of the mod (owner, 2026-11-19).** The clock mod is the reference example of a Periapsis mod, so its code is deliberately over-documented. Every type and every public or internal member in `mods/AlarmClock/` has a doc comment. Inside the bodies, each step has an inline comment saying what it does and why: how the mod is discovered (`ModPlugins`), how its constructor registers the id and name, what each save file holds and when it is read and written, how the time listener and warp limiter are called and why, how the head contribution is drawn and where its entry sits, and what the sound call does. Write the comments for a mod author who has not seen the core.
- Every new project-authored source file starts with the licence header from `NOTICE` (`// SPDX-License-Identifier: Apache-2.0` and `// Copyright 2026 Onack and the Periapsis contributors`), on line 1.
- Compare floats with an epsilon, never `==`.
- No mod name in core code (`sim/`, `data/`, the core parts of `godot/`). Mod names live in `mods/` and in the registries that list mods.
- No trademarks in project text (see `docs/06-terminology.md`). The file-format strings the loader matches (`AlarmClockScenario`, `alarms.cfg` node names) are byte-match literals and stay.
- No new build warnings. Count them in the hand-back.
- Name files by topic, never by plan number.
- Do not edit the reference install folder. Do not read anything outside the repo.

## Blocks

### Block 1 — Core seams, no behaviour change

Read: `data/Mods/IPeriapsisMod.cs`, `data/Mods/ModPlugins.cs`, `sim/Save/GameFolder.cs` (lines around 58, 493, 515-546, 667-713), `sim/Presentation/DemoFreePlaySession.Alarms.cs`, `sim/Presentation/DemoFreePlaySession.cs` (around 3725 and 5598), `godot/Scripts/Boot.cs` (around 800-810 and 1530-1545), `godot/Scripts/Boot.Alarms.cs`, `godot/Scripts/Ui/ToolRail.cs` (61-80), `godot/Scripts/Hub/HubView.cs` (70-85), `godot/Scripts/Tracking/TrackingStationView.cs` (100-130).

Add, in the core, generic seams and wire the stock alarm clock through them so behaviour is unchanged:
- per-game save files a mod names, copied with save points and read/written through the game folder (replacing the alarm-named lines in `GameFolder`);
- a list of time listeners, called at the end of each session step with the universal time;
- a list of warp limiters, returning the rate and the step each allows; the core takes the lowest;
- a request queue the head drains each frame (1x warp request, sound or window requests);
- a contribution list for the flight rail, hub rail and station top bar (id, icon, tooltip key, factory).

Acceptance: `-harness alarm-clock` and the hub warp check give the same numbers as before (record them first); `AlarmClockTests` pass unchanged.

### Block 2 — Built-in mods and the enable gate

Read: `data/Settings/EnabledModsSettings.cs`, `data/Content/ModSet.cs`, `data/Content/ModFolderReport.cs`, `godot/Scripts/Boot/BootFlow.Mods.cs`, `godot/Scripts/Boot/StartMenu.cs` (around 80-150 and 290-310), `godot/Scripts/Harness/Boot/ModListCheck.cs`.

Add to `IPeriapsisMod`: a stable id, a display name, the save file names, the time listener, the warp limiter (all with defaults). `ModPlugins.Installed` returns only the mods whose ids are in the enabled set. A built-in mod is enabled when the saved set does not name it; install-folder mods keep "not in the set means disabled". The Mods menu lists built-in rows with a "built in" tag, toggles them the same way, and asks for a restart like the other rows.

Acceptance: `EnabledModsSettingsTests` pass; new tests from the plan's Verification section for the default-on rule and the enable gate pass.

### Block 3 — Move the clock's sim side to `mods/AlarmClock/Sim`

Create `mods/AlarmClock/Sim/Periapsis.Mod.AlarmClock.csproj` (references `data/` and `sim/`, no engine, as `mods/Firespitter/Sim` does; read that project file for the exact layout). Move:
- `sim/Alarms/AlarmClock.cs` (the model and the file) into `AlarmClockModel.cs` and `AlarmClockFile.cs`;
- `sim/Alarms/AlarmTexts.cs` into the mod;
- the firing, prediction and factory parts of `DemoFreePlaySession.Alarms.cs` into `AlarmClockSession.cs`, reached from the session only through the seams of Block 1. The session must hold no alarm name.

Move `sim/Alarms/AlarmEvents.cs` and `sim/Alarms/TransferWindows.cs` to the neutral orbit or transfer folder (plan open question: pick the folder that matches the existing `sim/Orbit` and `sim/Vessel` layout) and fix the imports in `DemoFreePlaySession.TransferTarget.cs`, `sim/Vessel/CheapestTransfer.cs` and `sim/Vessel/HohmannPlanner.cs`.

`AlarmClockMod.cs` (the `IPeriapsisMod` implementation) registers the id, the name, `alarms.cfg` as its save file, the time listener and the warp limiter. Document each as the over-documentation requirement above says.

Acceptance: `dotnet build` of the Sim project and of `sim/`, no new warnings; `AlarmClockTests` (moved) pass with the same numbers.

### Block 4 — Move the head to `mods/AlarmClock/Head`

Create `mods/AlarmClock/Head/Periapsis.Mod.AlarmClock.Head.csproj` (as `mods/Firespitter/Head`). Move:
- `godot/Scripts/Ui/AlarmClockWindow.cs` into `AlarmClockWindow.cs`, with its three host variants (flight, hub, station) as parameters, not three classes;
- `godot/Scripts/Ui/AlarmStore.cs` into the head mod (the per-game clock holder);
- `godot/Scripts/Boot.Alarms.cs` into the head mod as the listener that plays the sound and opens the window when a request arrives (the mod's head-side document comments follow the over-documentation requirement above);
- `godot/Scripts/Harness/Hub/AlarmClockCheck.cs` into the head mod, scenario name `alarm-clock` unchanged, registered through `IPeriapsisModHead.Scenarios`;
- the alarm icon (`godot/Scripts/Ui/ToolIcons.cs` line 43) and the rail, hub and station entries, through the contribution list of Block 1.

`AlarmClockHead.cs` (the `IPeriapsisModHead` implementation) gives the contributions and the scenario. Document each step as in Block 0.

Remove the stock alarm wiring from `godot/Scripts/Hud.cs`, `Hub/HubView.cs`, `Hub/Boot.Hub.cs`, `Tracking/TrackingStationView.cs`, `Tracking/Boot.Tracking.cs`, `Tracking/TrackingStationController.cs`, `Ui/ToolRail.cs` (`AlarmsId` and its entry), `Audio/FlightSound.cs` (`PlayAlarm` may stay as a generic clip call; decide per plan open question 8).

Acceptance: `godot/Periapsis.Godot.csproj` builds; the flight, hub and station rails show the alarm button when the mod is on and do not when off (screenshots taken with the sun overhead per AGENTS, or noted where the sun was); `ToolRail` harness check from plan 1797 passes.

### Block 5 — Strings, build wiring, the example's README

- Move the `#PERI_al_*` and `#PERI_tool_alarms*` keys from `data/Strings/*.cfg` (seven languages) into the mod's own string files under `mods/AlarmClock/Sim/` (read by the localisation loader used for core strings; check how `OwnText` finds files and add the mod's folder the same way).
- Add one line to `mods/Mods.props` and one to `mods/Heads.props`.
- Write `mods/AlarmClock/README.md`. It explains, in order: what a Periapsis mod is (ADR-019), the folder layout, how `ModPlugins` finds the Sim assembly, the id and name, the save files, the time listener and warp limiter, the head contribution, the strings, how the mod is enabled and disabled in the Mods menu, and the checklist for a new mod (the files to copy, the two props lines, the tests to copy). Write it for an author who has never read the core. Link to `docs/42-modding-surface.md` and `docs/07` ADR-019. Do not put personal paths in it.
- Regenerate the generated tables in `docs/42-modding-surface.md` and `docs/43-mod-compatibility.md` with `tools/modding-doc.ps1 -Write` (or `.sh`).
- Add the dated note to `docs/plans/1391-alarm-clock.md` (the clock is a bundled mod now, plan 1808).

Acceptance: the strings resolve in every language (a test or a harness line); `ModdingSurfaceDocTests` pass.

### Block 6 — Tests and harness

- Move `tests/Periapsis.Sim.Tests/AlarmClockTests.cs` to the mod's test project (or keep it in the test project with the mod's reference, whichever the other mods use).
- New tests: disabled bundled mod has no listener, no warp limiter, no head contribution, and is absent from `ModPlugins.Installed`; the default-on rule; the save file copy with and without the mod on; the architecture check that no alarm word remains in core folders; the doc-comment check over the mod's public types.
- Harness: the `alarm-clock` scenario as it is, plus a variant with the mod off (use the existing `-mods` argument, a temporary `-saves` and `-game-settings`) that checks: no alarm button, no alarm fires, `alarms.cfg` bytes unchanged after the run.

Run per AGENTS: the quick tier (`dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`) and the targeted classes. Do not run the full suite. Harness runs: `-harness` implies background, `--max-fps 30`, `--audio-driver Dummy`, `--log-file <out>/godot.log` before `--`, temporary saves and settings, a fresh run folder.

## Acceptance criteria (checklist)

- [ ] Core names no mod: `grep -ri alarm` over `sim/`, `data/` and the core parts of `godot/Scripts/` finds only the generic seam names and the orbit helpers.
- [ ] `mods/AlarmClock/` builds as `Periapsis.Mod.AlarmClock` and `Periapsis.Mod.AlarmClock.Head`, both referenced from `mods/Mods.props` and `mods/Heads.props`.
- [ ] Default: the clock is on in a fresh game; the Mods menu row says "built in".
- [ ] Off: no alarm button in flight, hub or station; no alarm fires; no alarm warp stop; `alarms.cfg` untouched.
- [ ] On again: the same alarms, the due one fires once.
- [ ] Save points copy `alarms.cfg` with and without the mod on.
- [ ] Every type and member in `mods/AlarmClock/` has a doc comment; each step in its bodies has an inline comment saying what and why.
- [ ] `mods/AlarmClock/README.md` exists and explains how to write a mod using this one.
- [ ] No new build warnings; quick tier passes; targeted tests and the `alarm-clock` harness pass with the same numbers as before the change.
- [ ] Generated doc tables regenerated; plan 1391 has the dated note.
- [ ] Nothing committed; the working tree is left for review.

## Hand-back

Report: the branch and base branch, the block status, the files moved and created, the warning count, the harness numbers before and after (warp stop time, hub warp), what was verified and what was not (for example, a screenshot not taken), and any answer to an open question the implementation needed.
