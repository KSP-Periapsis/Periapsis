# 1982: the save-state watch's cost (follow-up of 1980)

**Status:** branch `1982-save-watch-cost`, from `origin/experimental-native-modssupport` (830f6724, plan 1980). Committed on the branch, not pushed.

## Problem

Plan 1980 made modules whose `OnSave` is a mod's own override also watch their non-persistent instance fields. Correct, but on the 58-mod launch
`ext.host.save-state` went from 0 to 6.75 KiB a frame, and the frame mean may have risen (18.2 to 20.0 ms, one noisy run each).

## What costs (measured first)

Launch: the standard 58-mod list (`modhost/README.md`), `-harness launch`, `PERIAPSIS_MODHOST_NATIVE=1`, `PERIAPSIS_FRAME_PROF=alloc`,
`PERIAPSIS_MOD_LAPS=1`, `PERIAPSIS_QUALITY=0`, `--max-fps 30`, fresh saves per run, install read only. 900 frames.

Watch counters (`PERIAPSIS_SAVE_WATCH_STATS=1`, a gated diagnostic kept in the code), totals over the run:

| Counter | Total over 900 frames | Reading |
|---|---|---|
| `sw.steps` | 63,093 | 70 host steps a frame |
| `sw.change.MechJebCore._lastSettingsSaveTime` | 6 | the only steady-state watched change |
| `sw.change.TweakScale.*` (14 fields), other MechJeb fields | 61 each, 1 each | first-save events of each host, not steady state |
| `sw.full-saves` | 85 | 70 of them first saves; about 0.01 a frame after warm-up |

Per-type laps (`PERIAPSIS_PART_LAPS=1`, baseline build), KiB a frame after warm-up: `fw.field.Boolean`, `Single`, `String`, `Vector3`,
`Int32` all 0; `fw.install-scope` 0; `fw.unchanged` 0.0013 (70 calls). The field walk allocates nothing, so the string reads through
`FieldInfo.GetValue` cost nothing measurable here.

Conclusion on the brief's two questions:

1. **Which fields change every step.** None, in this launch. No watched field changed in steady state except MechJeb's
   `_lastSettingsSaveTime` (6 changes in 900 frames). A transient timer does not exist in this set of mods.
2. **String and reference reads.** Not a cost in this launch (0 KiB per type).

The 6.6 KiB a frame is therefore the full saves: about 0.01 a frame after warm-up, which at 6.6 KiB a frame is roughly 650 KiB per full save.
That is an estimate from the counts, not a measured size. Each full save follows a real change of a watched field whose module text changed,
so the noise rule (below) cannot skip it.

## Changes

- `modhost/Runtime/PersistentFieldWatch.cs`
  - **Typed string readers.** A string field is read through a compiled getter (`FieldReader.Text`, `BuildString`), not `FieldInfo.GetValue`.
    Reference equality is checked first in `SameText`, as before.
  - **Noise rule.** After each full save, `FullSaved(moduleTexts)` gets each module's saved text. A watched field that triggered a step is
    noise when its module's text is the same as at the previous full save. A noisy field is carried over unread (`Record` of the previous
    entry) until a forced save, which runs every `RecheckSteps` (300) steps after the last full save, about 10 s at 30 frames a second.
    A module whose text changed loses its noisy fields, which then trigger again.
  - **Stats (gated, `PERIAPSIS_SAVE_WATCH_STATS=1`).** `sw.steps`, `sw.change.<Type>.<field>` and `sw.full-saves` counters in the frame profiler.
- `modhost/Runtime/NativeModuleProvider.cs`: `SaveState` calls `FullSaved` with each module's text (`ModuleTexts`) before the cached text is
  replaced; the full-save counter in the stats.
- `modhost/Tests/PersistentFieldWatchTests.cs`: three cases. A watched field the save does not write is noise after a full save, and a
  change of a field the save writes ends the noise; a noisy field is checked by a forced save within the recheck interval; a field the save
  writes triggers at every change.

Limit, stated: a noisy field's effect on the save is seen at the next forced save, up to `RecheckSteps` steps late. A save that reads state
outside the module is still not covered (plan 1980's limit).

## Measurements

Two runs each, alternating baseline (`origin/experimental-native-modssupport`, 830f6724) and this branch. Same env, no `PERIAPSIS_PART_LAPS`
except baseline 1 (it had per-type laps on, a small extra cost).

| Run | `ext.host.save-state` KiB a frame (70 calls) | frame mean after warm-up |
|---|---|---|
| baseline 1 (with per-type laps) | 6.66 | 18.55 ms |
| baseline 2 | 6.38 | 19.00 ms |
| this branch 1 | 6.07 | 17.03 ms |
| this branch 2 | 6.05 | 16.61 ms |

The save state fell about 7 percent (6.5 to 6.06 KiB a frame). The frame means are within the spread of this shared machine (the baseline
pair ranges 18.6 to 19.0, the branch pair 16.6 to 17.0), so the frame-time difference is not established either way.

The rule did not remove the full saves. The noise counters on this branch match the baseline's: the full saves are driven by MechJeb's
`_lastSettingsSaveTime` changes, and each of those changed the module's saved text, so the rule correctly treats them as real. Cutting that cost
needs MechJeb's own save (out of scope here, plan 1965).

## Checks

- `PERIAPSIS_MOD_CORPUS=<install> dotnet test modhost/Tests --filter "PersistentFieldWatchTests|ModSetRoundTripTests"`: 17 of 17 passed
  (14 before, three new).
- Quick tier, `dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`: Data 1,347 passed; ModHost.Native 407 passed, 7 skipped (the skips
  existed before); Sim 6,216 passed, 1 skipped; 0 failed, three `Passed!` lines.
- `Periapsis.sln --no-incremental`: 0 warnings, 0 errors.
- `godot/Periapsis.Godot.csproj --no-incremental`: 0 warnings, 0 errors.

## Not done, named

- The full-save cost of MechJeb's `OnSave` (6 changes of `_lastSettingsSaveTime` in 900 frames, about 0.01 full saves a frame): plan 1965.
- The full-save size is inferred from the counts (about 650 KiB), not measured per module.
- The frame-time effect is not established by these runs.
