# 1952: the save state's field reads and the launch allocation (55 mods, configs loaded)

**Status:** branch `1952-modhost-fields-save-alloc` (worktree from `origin/experimental-native-modssupport` at `85431b76`). Committed on the branch, not pushed. The allocation goal (under 1 MB a frame) is not met; the frame-time goal is not measured cleanly (section 4).

## Goal (from the brief)

Continue plan 1948's list: (1) the `Fields.Save` reflection in the save state, (2) the remaining allocation on the 55-mod launch. Measure with `PERIAPSIS_FRAME_PROF=alloc` first, cut the largest sources, report before and after.

## 1. Measurements before the change (base `85431b76`)

Launch, 55 mods (the list of plan 1891), uncapped (`vsync` false, `maxFps` 0), `PERIAPSIS_QUALITY=0`, `PERIAPSIS_FRAME_PROF=alloc`, `PERIAPSIS_MOD_LAPS=1`. Allocation is KiB a frame, mean after the 150-frame warm-up.

| Scope (KiB a frame) | Base |
|---|---|
| total (`alloc.KiB-per-frame`) | 1,646.5 |
| `session-step` | 1,394.9 |
| `tick.science` | 1,306.6 |
| `ext.provider-step` | 917.5 |
| `np.world-tick` (the mod tick) | 681.1 |
| `ext.host.save-state` (70 hosts a frame) | 329.4 |
| `mod Assembly-CSharp FixedUpdate` + `Update` | 252.4 + 250.4 |
| `np.gui` | 176.8 |

`ext.host.save-state` is the save state's per-step field capture, `Fields.Save` included. The mod-message scopes were milliseconds in the alloc profile before this plan; they are KiB from the change in section 2 on.

## 2. Changes

1. **The field check without the nodes (`modhost/Runtime/PersistentFieldWatch.cs`, new).** `NativePartHost.SaveState` used to build, every step and for every hosted part, one config node per module (a pair per persistent field, the text of every value) and compare the nodes (plan 1944). `PersistentFieldWatch.Unchanged` walks the same fields in the same order and compares the sequence the nodes held (kind, name, text per entry). A field whose value has the same bits as at the last read keeps its text without formatting it. Only booleans, integers, floats and doubles (by bits), strings and enums take that shortcut; any other value is formatted and compared as text. A field whose read or format throws ends its module's entries where the guarded save did, so the answer is the one the node comparison gave. The full save (`OnSave`) still runs only on a change or the first save (plan 1867).
2. **Clock for the scopes (`EngineRuntime.cs`, hooked from `NativeWorld.cs`).** `AddScope` and the laps of the tick read the frame profiler's clock through two hooks set with the sink (`PeriapsisScopeMark`, `PeriapsisScopeSince`). In `PERIAPSIS_FRAME_PROF=alloc` a scope is the KiB its code allocated; in milliseconds mode the numbers are the same as before.
3. **One delegate for the module calls (`modhost/Stubs/Assembly-CSharp/World.cs`).** `ForModules` ran `Guard(() => call(module))` for every enabled module of every active part, every tick and frame: a closure per call. The call and its module now travel in two fields and one delegate made once runs them. A nested `ForModules` reads its own pair before its call starts, so the fields are safe.

Tests: `modhost/Tests/PersistentFieldWatchTests.cs` (6): the first read is a change and a repeat is not; a changed persistent value is a change once and the new value is then kept; a transient field is not a change; floats count by their text (negative zero is a change); a module added to or removed from the part is a change; a field that throws on every read gives the same sequence each step.

## 3. Measurements after the change

Same launch, same settings, alloc and mod laps on, one run each (the machine was shared with other agents; ratios, not absolutes).

| Scope (KiB a frame) | Base | After change 1 and 2 | After change 3 |
|---|---|---|---|
| total | 1,646.5 | 1,385.4 | 1,316.5 |
| `ext.host.save-state` | 329.4 | 73.8 | 73.8 |
| `np.world-tick` | 681.1 | 679.4 | 604.3 |
| `mod Assembly-CSharp FixedUpdate` | 252.4 | (not in the same run) | 213.6 |
| `mod Assembly-CSharp Update` | 250.4 | (not in the same run) | 211.6 |

Net: launch allocation down 330 KiB a frame (20 %): 255 KiB from the save state, about 75 KiB from the module-call closure (its effect on the total is inside the run-to-run spread, the `np.world-tick` figure moved 75 KiB).

Frame time, same runs, uncapped, mean after warm-up: base 24.99 ms (alloc, no laps, 8 frames over 50 ms), base 25.33 ms (alloc, laps, 6 over 50); after change 3 26.98 ms (alloc, laps, 15 over 50). The alloc profile itself adds cost, and the machine was loaded during the last run, so these do not show a regression or a gain. A clean uncapped A/B with `PERIAPSIS_FRAME_PROF=1` was not run in this plan.

## 4. Goals

- **Save-state field reads: met in cost.** The save state's allocation fell from 329 KiB to 74 KiB a frame (the remaining 74 KiB is the boxing of value-typed fields in `FieldInfo.GetValue`, one per field per step).
- **Allocation under 1 MB a frame: not met** (1.32 MB after the change, base 1.65 MB).
- **Frame time: not measured cleanly** (section 3).
- **Mod exceptions 0 in launch and pad, MechJeb ascent to orbit: not re-run in this plan.** The brief's harness runs were the alloc and laps launches only.

## 5. What is left, named

1. **The Assembly-CSharp message scopes, about 210 KiB each for FixedUpdate and Update.** These are our stand-in part (`World.FixedUpdate`/`Update`) and its stock module stand-ins (`ModuleEngines`, `ModuleDeployablePart`, the converters). They include the mods' modules called from it, so the mods' own work is inside. Attribute by module before cutting; the next measurement is a per-module scope inside `ForModules`.
2. **Boxing in the field read.** `FieldInfo.GetValue` boxes every value-typed persistent field every step (about 74 KiB). A compiled getter per field would remove it; not done.
3. **`ConfigNodeEquality` (`data/Config`).** The product code no longer calls it (the save state compares with `PersistentFieldWatch`); its four tests remain. Remove it with those tests in a later change if nothing else needs it.

## 6. Verification

- Quick tier, `dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`: Data.Tests 1,347 passed; ModHost.Native.Tests 376 passed, 7 skipped; Sim.Tests 6,214 passed, 1 skipped; 0 failed.
- Modhost targeted: `PersistentFieldWatch`, `RenderReadCache`, `MessageInvoker`, `MessageFlags`: 14 of 14 passed.
- Warnings: `godot/Periapsis.Godot.csproj` `--no-incremental` 0 warnings, 0 errors (it builds the modhost runtime too). The solution build in the quick run reported no warning lines.
- Harness: `-harness launch`, 55 mods, `PERIAPSIS_MODHOST_NATIVE=1`, the list in `PERIAPSIS_MODHOST_NATIVE_MODS` and `-mods`, install read only, fresh `-saves` and `-content-settings` per run, `--audio-driver Dummy`, runs under a temporary folder removed at the end of the plan.
