# 1963: the save state's field boxing, and the 1960 frame-time A/B

**Status:** branch `1963-modhost-save-state-boxing` (worktree from `origin/experimental-native-modssupport` at `28566d0a`). Committed on the branch, not pushed. The save state's allocation fell by about 12 KiB a frame (75.8 to 63.8), not the 74 KiB the brief named: the rest is not the bit-typed fields (section 3). Plan 1960's frame-time A/B shows no regression in these runs.

## 1. The boxing

`PersistentFieldWatch.WalkCurrent` read each persistent field with `FieldInfo.GetValue`, which boxes every value-typed field on every step (70 calls a frame on the 55-mod launch).

Change (`modhost/Runtime/PersistentFieldWatch.cs`): a value-typed field (bool, char, the integers, float, double, an enum) is read through a getter compiled once per field (`Expression.Lambda<Func<object,long>>`, cached in a `ConditionalWeakTable<FieldInfo, FieldReader>`). It returns the value's bits: a float or double by its IEEE bits, the others as their integer value. The step compares the bits with the saved entry, and reuses the saved text when the bits and the field type are the same. The value is boxed only when the bits change, to format its text. Any field the compiler cannot read this way (or a property, a reference or a struct that is not a number) is read as before, through `GetValue`.

The answer is the same: a field is a change when its written text differs from the saved entry's text, and the text is reused exactly when the bits (and type) are unchanged. Floats keep counting by bits.

## 2. Tests

`modhost/Tests/PersistentFieldWatchTests.cs` (new cases; the six of plan 1952 are unchanged):
- Value-typed fields (bool, double, ulong, enum, char, short) are a change once each time their value changes, and a repeat is not.
- An enum that goes to an earlier value is a change each step it differs.
- A step over unchanged value-typed fields allocates under 2 KiB for 200 steps (the boxing was about 24 KB for the same steps).

Quick tier, `dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`: three `Passed!` lines, 0 failed: ModHost.Native 394 passed, 7 skipped; Data 1,347 passed; Sim 6,216 passed, 1 skipped.
Warnings: `Periapsis.sln --no-incremental`, 0 warnings, 0 errors. `godot/Periapsis.Godot.csproj --no-incremental`, 0 warnings, 0 errors.

## 3. Measurements (55-mod launch, `-harness launch`, `PERIAPSIS_MODHOST_NATIVE=1`, the list of plan 1891)

Allocation, `PERIAPSIS_FRAME_PROF=alloc PERIAPSIS_MOD_LAPS=1 --max-fps 30`, one run each, KiB a frame (sum over 900 frames):

| Scope | Head 28566d0a | Branch 1963 |
|---|---|---|
| `ext.host.save-state` (70 calls a frame) | 75.8 | 63.8 |
| `session-step` | 1,091.7 | 1,078.9 |
| `alloc.KiB-per-frame` (total) | 1,350.4 | 1,346.5 |

The remaining 63.8 KiB of save state is not the bit-typed fields (they no longer box). The likely cause, not verified: struct-valued persistent fields that are not numbers (a vector or a quaternion-like struct), which still box and format every step. Those need a typed read per struct and a comparison without formatting; named as the next step.

Frame time, 1960 A/B (uncapped, `PERIAPSIS_FRAME_PROF=1`, no `--max-fps`, vsync off), alternating, three runs each:

| Run | Base 72efc87b mean / p95 / frames over 50 ms | Head 28566d0a mean / p95 / frames over 50 ms |
|---|---|---|
| 1 | 21.23 / 36.78 / 3 | 18.68 / 30.72 / 0 |
| 2 | 22.12 / 40.54 / 5 | 19.51 / 31.63 / 1 |
| 3 | 19.55 / 36.50 / 0 | 21.38 / 48.57 / 10 |
| mean of runs | 20.97 / 37.94 / 8 total | 19.86 / 36.97 / 11 total |

Load: three other agents' Godot editor processes were running at the start of the runs and the machine had about 16 logical CPUs with many dotnet build nodes; the load was not sampled per run. The per-run spread (about 3 ms in the means, 20 ms in p95) is larger than the difference between the two means, so these runs show no regression from 1960 and no gain. Scope-level differences were not extracted from the frame-time runs.

## 4. Not done

- The remaining save-state allocation (section 3): struct-valued persistent fields.
- A quiet-machine uncapped A/B. The brief asked for one; the machine was loaded, so the result above is inconclusive either way.
