# 1964: the save state's field check, struct and string fields, and the runtime culture change

**Status:** branch `1964-persistent-struct-fields` (worktree from `origin/experimental-native-modssupport` at `0544f0eb`, plan 1963). Committed on the branch, not pushed. The save state's allocation on the 55-mod launch fell from about 61.5 KiB a frame to 2.2 KiB. Frame time was not measured in this plan.

## 1. What still allocated (measured first)

Launch: 55 mods (the list of plan 1891), `-harness launch`, `PERIAPSIS_MODHOST_NATIVE=1`, `PERIAPSIS_FRAME_PROF=alloc PERIAPSIS_PART_LAPS=1`, base `0544f0eb` plus the per-type laps of section 2. One run, 900 frames, `--max-fps 30`. Values are KiB a frame after the warm-up, with calls a frame.

| Scope | KiB a frame | calls a frame |
|---|---|---|
| `fw.unchanged` (the whole field walk of the 70 hosts) | 59.32 | 70 |
| `fw.field.Vector3` | 15.73 | 61 |
| `fw.field.Single` | 0 | 265 |
| `fw.field.Boolean` | 0 | 192 |
| `fw.field.Int32` | 0 | 68 |
| `fw.field.String` | 0 | 61 |
| `fw.install-scope` (the install-folder scope) | 0 | 70 |

- **Vector3 (the struct case):** a vector is not a bit type, so plan 1963 read it as an object: `FieldInfo.GetValue` boxed it, and its text (the stub's `ToString`, which formats three floats) was formatted on every step. About 260 bytes a call.
- **String and collections:** no allocation on this launch (the strings compare by value without formatting; the launch has no collection-typed persistent field in the walk).
- **The rest of `fw.unchanged`:** 59.32 minus 15.73 minus the scope (0) leaves 43.6 KiB outside any field read. It was the runtime's `Guard` (called once per module, 70 a step): it set `CultureInfo.CurrentCulture` to the invariant culture and back, and that setter allocates (the culture is an async-local). About 620 bytes a call. Confirmed in section 3: the field walk's allocation fell to 0 when the per-module guard stopped changing the culture.

## 2. Changes

1. **Struct fields as bits (`modhost/Runtime/PersistentFieldWatch.cs`).** A value type whose every instance field (public or not) is a bit type, one to four of them (a vector, a quaternion, a colour, a decimal), is read through a compiled getter that returns one bit pattern per field (`Bits4`). A step compares the patterns with the saved entry's and reuses the saved text when they match; the text is formatted only when they differ. The struct's text is a function of its fields, so the same bits give the same text.
2. **Strings by reference, then value.** A string entry is reused when the saved value is the same reference or an equal string.
3. **Objects named by their type.** An object whose `ToString` is not overridden (the object's or the value type's) and that is not formattable writes its type's name, so its saved text depends only on its type: the entry is reused while the type is the same, without formatting. Other objects are formatted each step as before.
4. **Reader lookup order.** The cached reader is read before the type test; the type test (`GetFields` on a struct) allocated an array per field per step, found by the test run (section 4).
5. **Format in the invariant culture only when formatting (`FormatInvariant`).** The formatter runs under the invariant culture the mods save in, changing the culture only for a value that is formatted, so a step that formats nothing changes no culture.
6. **The per-module guard without the culture change (`modhost/Stubs/UnityEngine.CoreModule/EngineRuntime.cs`).** `Guard` is split into `GuardWithoutCulture` (the same catch and log) and the culture-setting `Guard`, which now calls it. The save state's field walk uses `GuardWithoutCulture`; the culture is set by `FormatInvariant` where a value is formatted. An exception logged in the walk is written in the step's culture (not the invariant one): the log text only, not the answer or the saved text.
7. **Per-type laps (`PERIAPSIS_PART_LAPS=1`).** Each persistent field's read and entry is a scope `fw.field.<type>` (calls = fields); `fw.unchanged` and `fw.install-scope` time the walk and the install-folder scope. Off unless the variable is set.

The saved text is unchanged: every changed value is formatted by `ConfigNode.Format` (under the invariant culture, as before), and a reused text is one that formatting gives for the same bits, string or type.

## 3. Measurements

### Allocation, 55-mod launch (`-harness launch`, `PERIAPSIS_MODHOST_NATIVE=1`, `PERIAPSIS_FRAME_PROF=alloc PERIAPSIS_MOD_LAPS=1 PERIAPSIS_QUALITY=0`, `--max-fps 30`, fresh saves and settings per run, install read only)

Alternating, base worktree of `origin/experimental-native-modssupport` (`0544f0eb`) and this branch; KiB a frame, mean after the warm-up:

| Run | `ext.host.save-state` (70 calls) | `session-step` | `alloc.KiB-per-frame` (total) |
|---|---|---|---|
| base 1 | 61.51 | 443.10 | 684.03 |
| branch 1 | 2.19 | 385.95 | 625.57 |
| base 2 | 61.51 | 446.68 | 692.88 |
| branch 2 | 2.19 | 389.61 | 638.76 |

The save state fell by 59.3 KiB a frame (96 %); the total by 54 to 58 KiB.

### Per-type laps after the change (branch, `PERIAPSIS_PART_LAPS=1`, one run)

`fw.unchanged` 0, `fw.install-scope` 0, `fw.field.Vector3` 0 (61 calls), the other field types 0. `ext.host.save-state` 2.19 KiB (70 calls). The 2.19 KiB is outside the watch (the field walk and the install scope are both 0): about 31 bytes a host call, in `host.Part.SaveState()` before or after the watch. Not traced.

## 4. Tests

`modhost/Tests/PersistentFieldWatchTests.cs` (new cases; the nine of plan 1952 and 1963 are unchanged):
- **Text equals the saved text, field by field.** A probe with a vector, a quaternion, a colour, a string, a list, a nullable float and a decimal, each persistent. Every step's texts are compared with the texts the saved config nodes held (`ConfigNode.Format` of each field, in the invariant culture), with the test thread in `nb-NO` (a decimal comma), so a missing invariant format fails. The step's answer is "unchanged" exactly when the texts are the previous ones.
- **An object with its own text** (a `ToString` override) is a change each time its text changes, and a new reference with the same text is not.
- **Allocation.** 200 unchanged steps over a vector, a quaternion, a colour, a string and a list allocate under 2 KiB. Before the reader lookup fix this was 32,000 bytes (160 a step, from the type test); it is now below the threshold.

Results:
- Modhost: `PersistentFieldWatch` 12 of 12 passed. Two of the new cases failed on the first run and were fixed: the reader lookup order (section 2, item 4), and a test expectation that a quaternion's change is a text change (the stand-in's quaternion has no text of its own, so the saved text does not change; the test now checks the texts against the formatter instead).
- Quick tier, `dotnet test C:\tmp\p1964-wt\Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`: three `Passed!` lines: Data 1,347 passed; ModHost.Native 397 passed, 7 skipped (the skips existed before); Sim 6,216 passed, 1 skipped. 0 failed.
- Warnings: `Periapsis.sln --no-incremental` 0 warnings, 0 errors; `godot/Periapsis.Godot.csproj --no-incremental` 0 warnings, 0 errors.

## 5. Not done, named

- The 2.19 KiB a frame left in `ext.host.save-state` (section 3): outside the watch, about 31 bytes a host call. The next step is a lap around `host.Part.SaveState()` and the surrounding host call.
- `Guard` may be called per module or per part in other per-step paths (for example the world's module calls, plan 1952's `ForModules`), which would change the culture twice per call in the same way. Not checked here and not changed: those callers may need the culture for their own output.
- Frame time: not measured (the brief asked for the allocation numbers).
- Stub quaternions and colours have no `ToString` (the text is the type name), so a change in their values is not visible in the saved text in this stand-in. The real game's text for them is a function of their fields, which the bit reader already tracks.
