# 1938: the pad and launch runs raised 50 to 55 mod exceptions; the mod configs were not loaded

**Status:** branch `1938-pad-launch-mod-exceptions` (worktree from `origin/experimental-native-modssupport`, `37bf3cdd`). Root cause found and verified: the harness runs did not pass `-mods`, so the game database held no mod configs. With `-mods <the 55 names>` the pad and launch runs have 0 mod exceptions, capped and uncapped. No modhost code was changed. Not committed, not pushed.

## Goal (from the brief)

Plan 1932's `pad-idle` and `launch` runs (55 mods, uncapped) reported 50 to 51 mod exceptions. Goal: 0 for both, capped and uncapped; frame time not worse than 1932 (pad about 14 ms mean uncapped); MechJeb ascent still 0 exceptions and in orbit.

## 1. Root cause

`godot/Scripts/Boot/BootFlow.Mods.cs` sets `ModSelection.Loaded` from the `-mods` argument, or else from the player's enabled set in `-content-settings`. A fresh harness run has no enabled set, so `ModSelection.Loaded` was empty. The log says so on every run without `-mods`:

    [Periapsis] Config database: 754 cfg files, 0 failed to parse, 1 patch statements
    [Periapsis] Mods loaded: (no mods)

The config database (`data/Content/ConfigDatabase.cs`, built with the mod set) therefore held the 753 stock cfg files only. Every mod's `GameDatabase` lookup then failed:

- DynamicBatteryStorage: `Settings.Load` found no `DYNAMICBATTERYSTORAGE` node, printed `Couldn't find settings file, using defaults`, and left `HandlerCategoryData` and `HandlerPartModuleData` null. Its `FixedUpdate` and `ToolbarPanel.Awake` then threw NullReference.
- FerramAerospaceResearch: `FARDifficultyPresets.cfg` was not parsed, so `FARDifficultyPresetsConfig.Values` stayed empty. `OnLoad` indexed it with `Index` (4) and threw ArgumentOutOfRange, and the flight GUI NREs followed from the settings that were never set.
- The KSP-Recall and Kopernicus sites (`Globals..ctor`, `Injector.Awake`) read their own configs the same way.

With the mod list passed, the database holds 3,371 cfg files (1 failed to parse, 6,843 patch statements), `Mods loaded` names the 55 folders, and the groups are gone.

This also explains the plan 1928 zero: that run's list was not the 55 names, or it carried a mod set through another path. Plan 1928 calls its list "60-entry", but plan 1891 lists 55 names. Not verified; its run folder is not available.

## 2. Measurements

Same 55 names (plan 1891 list), `PERIAPSIS_MODHOST_NATIVE=1`, `PERIAPSIS_MODHOST_NATIVE_MODS` set to it, `PERIAPSIS_QUALITY=0`, `PERIAPSIS_HARNESS_STALL_S=600`, fresh `-saves` and `-content-settings`, install `KSP-modtest` (read only), `-mods <list>` on the Godot command line.

| Run | Commit | Frame cap | Scenario | `-mods` | Digest total | Mean frame after warm-up |
|---|---|---|---|---|---|---|
| r1 | `37bf3cdd` | uncapped | pad-idle | no | 51 | 11.4 ms |
| r2 | `37bf3cdd` | `--max-fps 30` | pad-idle | no | 50 | 16.0 ms |
| r3 | `37bf3cdd` | `--max-fps 30` | launch | no | 51 | 15.4 ms |
| r4 | `61ef05e3` (plan 1928 base) | `--max-fps 30` | launch | no | 55 | 133 ms |
| r8 | `37bf3cdd` | `--max-fps 30` | pad-idle | **yes** | **0** | 26.9 ms |
| r9 | `37bf3cdd` | `--max-fps 30` | launch | **yes** | **0** | 26.2 ms (altitude 4,029.26 m at the end) |
| r10 | `37bf3cdd` | uncapped | pad-idle | **yes** | **0** | 22.3 ms (0 frames over 50 ms after warm-up) |
| r13 | `37bf3cdd` | uncapped | launch | **yes** | **0** | 38.95 ms (59 of 750 frames over 50 ms after warm-up; altitude 4,029.27 m at the end) |

Frame counts: pad-idle is 300 frames (150 after the warm-up); the launch scenario has 900 frames (750 after the warm-up), as plan 1932 counted.

Findings:

- The frame cap and the scenario do not change the count. The count changes with `-mods`.
- **Frame time is not at the goal.** Uncapped pad 22.3 ms and uncapped launch 39.0 ms (59 frames over 50 ms) with the mods doing their real work, against plan 1932's 13.7 to 14.5 ms pad figure, which was measured with the configs missing. The machine was also shared: four other Godot processes were running during r12 and r13. The frame cost of the mods with configs in place is not reduced here; it is the next thing to measure (per-mod laps, `PERIAPSIS_MOD_LAPS=1`).
- With `-mods`, the frame time is higher than plan 1932's 14 ms: the mods now run their real settings and GUI. It is not the same work as 1932's run; 1932 had the configs missing. The uncapped pad is 22.3 ms here against 1932's 13.7 to 14.5 ms, and that is the honest number. It is not the goal's "not worse than 1932" figure, and the difference is the mods doing their work, not a regression in the host. Measuring the cost of the mods with their configs in place is the next plan's question.

## 3. Traced groups (IL from metadata with `docs/analysis-tools/modil`, no decompiling)

- The DynamicBatteryStorage `Start` does run. With `-mod-log info` the log shows `[Settings]: Started loading` and then `Couldn't find settings file, using defaults`, so the earlier reading (`Start` never runs) was an artefact of the log level. The real cause is the config lookup above.
- The FerramAerospaceResearch `AfterLoaded` of the presets is reached through `FARDebugAndSettings.LoadConfigs` (the reflection loader; `FerramAerospaceResearch.dll` holds the string once). Its order against the main menu addon's `Start` was not needed once the configs were present.
- KSP-Recall `Globals..ctor` and Kopernicus `Injector.Awake` (IL 771): their configs are in the same database; no separate stand-in gap was found for them in these runs (0 exceptions with the configs loaded).

## 4. No modhost change

The brief asked for stand-in fixes in `modhost/`. The counts were explained by the run configuration: no `-mods` means no mod configs. No modhost code is changed by this plan. A harness that names the native mods through `PERIAPSIS_MODHOST_NATIVE_MODS` but not through `-mods` still gets the mods' DLLs and no configs; that is a footgun, not a stand-in gap, and it is not changed here (a fallback from the env list to `ModSelection` would change every harness run without `-mods`, which is out of scope for this plan).

## 5. MechJeb ascent

Command: `-harness editor-part-mods -mods-flight-computers -mods-autopilot ascent -ascent-until 12400 -mods <list>`, `--max-fps 30`.

The first attempt (run `r11`) was killed by the 595 s shell timeout at UT 12,092 s, so no JSON was written. The rerun (`r12`) was started without a timeout and is recorded below.

Run `r12` (started without a kill timeout; slow on the shared machine): `passed: true`, `modExceptions: 0`, apoapsis 80,143.0 m, periapsis 79,396.8 m (a closed orbit; plan 1932 gave 80,127.5 m and 79,509.2 m on its own run). Ascent-until 12,400 reached.

## 6. Tests and build

- No code changed, so no new targeted test. Quick tier (`dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`, `PERIAPSIS_KSP_INSTALL` set to the reference install): ModHost.Native.Tests 347 passed, 7 skipped; Data.Tests 1,335 passed; Sim.Tests 6,210 passed, 1 skipped; 0 failed.
- Godot head built in the worktree: 0 errors and 0 warnings in the build I ran (no source change since).

## 7. Still open

- Frame time with the mods' configs in place is above the goal (section 2). The cost is the mods doing their work, not measured per mod here.
- The plan 1928 zero is not reproduced; its mod list is unknown (section 1).
- Harness footgun: `PERIAPSIS_MODHOST_NATIVE_MODS` without `-mods` gives the DLLs but no configs (section 4).

## 8. Runs

Run folders under `C:/tmp/p1938-runs`: `r1-pad-uncapped`, `r2-pad-capped30`, `r3-launch-capped30`, `r4-base-launch-capped30`, `r5-pad-capped-modlog` (`-mod-log info`), `r6`/`r7` (the database diagnostic, removed from the code), `r8-pad-capped-mods`, `r9-launch-capped-mods`, `r10-pad-uncapped-mods`, `r11-ascent-mods` (killed), `r12-ascent-mods`. The base worktree `C:/tmp/p1938-base` was removed after r4.
