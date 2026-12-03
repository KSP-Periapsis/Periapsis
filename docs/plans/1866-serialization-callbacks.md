# 1866: B9 switch copies from its prefab (serialization callbacks)

**Status:** partly done, not verified for thrust or EC. Branch `1866-serialization-callbacks` (from `1864-b9-subtype-reactor`). Committed locally, not pushed, not merged.

## Diagnosis (measured)

- **The copy path was right on its own terms.** `SerializedCopy.CopyModule` already calls `OnBeforeSerialize` on the source before reading its fields and
  `OnAfterDeserialize` on the copy after writing them, copies `[SerializeField]` private and public instance fields, and skips `[NonSerialized]`, read-only and
  unmarked private fields. B9's `CustomPartModule` keeps its subtypes in a `[SerializeField] serializedData` container written by `OnBeforeSerialize` and read by
  `OnAfterDeserialize`; that field is copied (a `UnityEngine.Object` reference). Source: `B9PartSwitch/CustomPartModule.cs`, `Fishbones/NodeDataObjectExtensions.cs`.
- **The real failure was the module pairing.** `NativePartHost.Create` (modhost/Runtime/NativeWorld.cs) copied module `i` of the prefab onto module `i` of the
  instance, and only when both lists had the same length. On the second and later `ionArgon-0625` instances in the editor, `AddModules` produced **6 modules
  against the prefab's 7** (one module's `AddModule` failed and was dropped; the failing module was not identified). The length gate then skipped the whole copy,
  so the B9 switch started with **0 subtypes** and `EnsureAtLeastOneUnrestrictedSubtype` threw. The first instance, whose 7 modules matched, copied 2 subtypes
  correctly (`[1866-diag]`, harness run 1 and 2).
- **Measured after the fix (run 3):** `ArgumentOutOfRangeException` lines 0 (was 16 in the same scenario before this plan); the ion's B9 switch has its 2 subtypes at start.

## Changes

- `modhost/Runtime/NativeWorld.cs`, `NativePartHost.Create`: each instance module is copied from the prefab module of the **same type and occurrence** (no
  length gate, no index pairing).
- `modhost/Runtime/SerializedCopy.cs`: `InternalsVisibleTo("Periapsis.ModHost.Native.Tests")` so the tests drive `CopyModule` directly. No behaviour change.
- `modhost/Tests/SerializedCopyCallbackTests.cs` (new, 5 tests, all pass): the source's `OnBeforeSerialize` write is copied; the copy's
  `OnAfterDeserialize` sees the copied value; serialized and public fields copied, `[NonSerialized]`, read-only and private unmarked fields not; serializable list
  items copied by value; a null serialized list comes back empty.

## Result

- Harness `-harness editor-part-mods -mods-part-flight ionArgon-0625` (KSP-modtest, native host, `run3`): exit 0, no `ArgumentOutOfRangeException`.
  **The ion still does not thrust.** The engine reads "2 / 2 kN [active] [flamed out]", `thrusting False` at every sample (0 to 60 s), the EC pool falls slowly
  (12009.8 to 12008.2 of 12010). The craft launched (`Launch` row). Cause not found; the argon tank (`argon-25-1`) is in the craft with no RESOURCE lines, so its
  amounts come from config. Not investigated further.
- Harness `-mods-part-flight nfe-reactor-0625-1` (`run4`): exit 0, **EC pool 0.00 of 12070 throughout**, `thrusting False`, one "Reactor has no fuel!" line.
  **Not fixed.** The reactor's fuel check is still failing.
- Harness `-harness launch` (`run5`, same mod set): exit 0, `modExceptions.total` **18** (top: Kopernicus `ApplyOrbitVisibility` 10, Kopernicus ShadowMan 2,
  TweakScale and TweakScaleCompanion sanity checks). No same-branch baseline was measured, so no regression claim is made.
- Quick tier with `PERIAPSIS_KSP_INSTALL` set: Data 1,335 of 1,335, ModHost.Native 225 of 225, Sim 6,192 of 6,193 (1 skipped). Three `Passed!` lines.
- Build: `godot/Periapsis.Godot.csproj` 0 warnings, 0 errors.

## Open

1. Which module `AddModule` drops on the second and later instances (the instance has 6 of the prefab's 7). The pairing fix makes the copy correct regardless, but
   the dropped module is still missing from those instances. The next step is to log the failing `AddModules` name.
2. Why the ion flames out with the argon tank in the craft (propellant reaching the engine, or a B9 subtype change on `argon-25-1`).
3. Why the reactor makes no EC (fuel check: the "Reactor has no fuel!" line in the run).
