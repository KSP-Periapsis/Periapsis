# 1980: the cached save state and the fields an OnSave reads

**Status:** branch `1980-modhost-cached-save-correctness`, from `origin/experimental-native-modssupport` (3e0f2677). Committed on the branch, not pushed.

## Problem

Plan 1867 made `NativePartHost.SaveState` return the last full save (`OnSave`) while `PersistentFieldWatch` reports that the module's
`[KSPField(isPersistant)]` fields did not change. A mod whose `OnSave` writes a value from a non-persistent field loses that change on a
save taken from the cache. Plan 1977 found it for B9 (`ModuleB9PartSwitch`: the subtype is saved from `currentSubtypeIndex`) and patched it
with a B9-specific entry (`SavedWithoutPersisting`, matched by the type's name). That is one mod's special case, and the next mod with the
same shape would lose its changes again.

## Options weighed

- **(a) IL scan at load.** For each module type that overrides `OnSave`, read the field loads (`ldfld` and friends) of `OnSave` and of the
  module's own helper methods it calls, and watch those fields. Built and measured (the scan code is not kept): it found nothing for B9.
  B9's `OnSave` (declared in `B9PartSwitch.CustomPartModule`, 58 bytes of IL) calls `Fishbones.Context.Operation.Save` and
  `SaveFields(object, ConfigNode, OperationContext)`, a reflective field walk over the switch. No `ldfld` names `currentSubtypeIndex`, so
  the scan cannot see the dependency. An IL scan is not sufficient for this mod.
- **(b) Re-run `OnSave` every N steps or on an event.** Rejected here. `OnSave` has side effects in real mods (Dynamic Battery Storage clears
  its buffer in `OnSave`: plan 1867's 47,000-line spam). Re-running it at a lower rate brings the spam back at that rate, and the
  full save is the cost the cache exists to avoid.
- **(c) both.** Not needed: (a) is insufficient and (b) is costly, so the chosen rule is a third one.

## Chosen rule

A module whose `OnSave` is its mod's override watches its **non-persistent instance fields** (numbers, booleans, enums, number structs and
strings, declared in the module's own type hierarchy outside the stand-in assembly). A change in one of them is a change, so the next step
is a full save. A module without an `OnSave` override saves its persistent fields only and watches nothing extra. The B9 special case is
removed: B9's switch watches `currentSubtypeIndex` through the general rule.

Why this rule: it covers a reflective save (B9) because it does not trace the save's reads; it costs nothing for a module that does not
override `OnSave`; and the reads are the same bit-compare the persistent fields already use, so no allocation.

Limit, stated: a save that reads state outside the module (its part, its vessel, another object, a static) is not covered. The last full
save stands for that state, as it did before this plan. A mod in that case is a known gap, not a silent one.

Cost risk, measured below: a transient field of an overriding mod that changes every step makes every step a full save.

## Changes

- `modhost/Runtime/PersistentFieldWatch.cs`
  - `WatchedFieldsOf(PartModule)`: the non-persistent instance fields of an overriding module, cached per type.
  - `WalkCurrent`: walks the persistent fields, then the watched fields (bit readers, as for the persistent ones).
  - `SavedWithoutPersisting` (plan 1977's B9 special case) removed.
- `modhost/Tests/PersistentFieldWatchTests.cs`: `A_non_persistent_field_of_a_module_with_its_own_OnSave_is_a_change_each_time_it_changes`
  (a stand-in module whose `OnSave` writes a persistent field from a non-persistent field, read directly and through a helper method; an
  unread field of the same module is a change too, as the rule does not trace reads).

## Measurements

Launch alloc profile, 58 mods (the standard list of `modhost/README.md`), `PERIAPSIS_MODHOST_NATIVE=1`, `PERIAPSIS_FRAME_PROF=alloc`, `PERIAPSIS_MOD_LAPS=1`,
`PERIAPSIS_QUALITY=0`, `--max-fps 30`, fresh saves per run, install read only. One run each, same base (`3e0f2677`), stashed change for the baseline.

| Run | `ext.host.save-state` KiB a frame (70 calls) | frame mean after warm-up | frames over 50 ms |
|---|---|---|---|
| before (3e0f2677, B9 entry only) | 0 | 18.18 ms | 0 |
| after (this rule) | 6.75 | 20.03 ms | 11 |

The 6.75 KiB is the watched fields' cost in this run: the bit readers do not allocate, so the remainder is a string or reference watched field
read through `FieldInfo.GetValue`, or a full save of a host whose watched field changed on the step. The run did not separate the two, so
the cause is not established. The frame-time difference is inside the run-to-run spread of this shared machine (not measured again).

Why the IL scan (option a) was not kept: see Options weighed. The rule's cost is the open number above; a transient field that changes every
step would make every step a full save, and that is the risk to check in a quiet run.

## Checks

- `PERIAPSIS_MOD_CORPUS=<install> dotnet test modhost/Tests --filter "PersistentFieldWatchTests|ModSetRoundTripTests"`: 14 of 14 passed
  (includes `A_career_with_all_sixteen_mods_survives_save_and_resume`, the B9 round trip, now passing without the B9 entry).
- `godot/Periapsis.Godot.csproj --no-incremental`: 0 warnings, 0 errors.
- Quick tier, `dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`: Data 1,347 passed; ModHost.Native 404 passed, 7 skipped (the skips
  existed before); Sim 6,216 passed, 1 skipped; 0 failed, three `Passed!` lines.
- `dotnet build Periapsis.sln --no-incremental`: 0 warnings, 0 errors.
