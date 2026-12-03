# 1831: FAR's stress templates were never loaded (its addon loader aborted on missing attribute types)

**Status:** fixed on branch `1831-far-stress-init` (based on `1829-far-stress`). Not pushed, not merged.

Continues plan 1829 (`docs/plans/1829-far-stress-templates.md`), which found `FARAeroStress.StressTemplates` empty at run time.

## Finding: how FAR fills the list

FAR's config classes are plain `[ConfigNode]` types. They are loaded by FAR's own addon loader, not by a Unity event:

- `FARAddonLoader` (a coroutine started from FAR's Instantly-startup addon) runs every class marked `[FARAddon]`, in priority order.
- `ConfigAdapter` is a `[FARAddon(700)]` class. Its `LoadConfigs` / `DoLoadConfig` read each `[ConfigNode]` type from the database (`FARAeroStress` among them).
- `FARAeroStress` holds the static list. Its `FARPartStressTemplate` children add themselves in their `AfterLoaded` hook.

So the list is filled only when the addon loader runs to the end. Checked from the DLL's metadata (type and method names, attributes, and IL call sites in FAR's own assembly). Public FAR source was not reachable (GitHub returned 404 or needs sign-in).

## Cause: the loader aborted on a missing stand-in type

The host log (baseline run, `godot.log`) has the loader's own warning:

    [FAR v0.17.0.0]: Exception while loading FAR addons:
    System.AggregateException ... Could not load type 'UnityEngine.Internal.ExcludeFromDocsAttribute' from assembly 'UnityEngine.CoreModule'
    at FerramAerospaceResearch.FARAddonLoader.InitTask()

`InitTask` reads the custom attributes of every type in the mods (`ReflectionUtils.FindAttribute`). Reading any attribute on a type forces the runtime to resolve every attribute type that type carries. The corpus's assemblies carry Unity's own marker attributes, and the stand-in `UnityEngine.CoreModule` did not define them. The first unresolved one aborts the whole loader, so no FAR addon loads, and `ConfigAdapter` never fills `FARAeroStress`.

The database hook was not the problem: the loader runs inside `EnsureWorld`'s loading frames, after `NativeWorld` has set `GameHooks.DatabaseConfigs`. The failure was the abort, not the timing.

Each missing name stopped the loader in turn, one run each:

| step | first missing name reported by FAR's loader |
|---|---|
| baseline | `UnityEngine.Internal.ExcludeFromDocsAttribute` |
| 2 | `Unity.Collections.LowLevel.Unsafe.NativeContainerAttribute` |
| 3 | `NativeContainerIsAtomicWriteOnlyAttribute` |
| 4 | `Unity.Jobs.LowLevel.Unsafe.JobProducerTypeAttribute` (non-generic, as the message's name has no arity) |
| 5 | `NativeContainerIsReadOnlyAttribute` |
| 6 | none: the loader completes |

## Fix

`modhost/Stubs/UnityEngine.CoreModule/EditorAttributes.cs`: the engine's marker attributes the corpus names, given as empty `Attribute` types in their Unity namespaces:

- `UnityEngine.Internal.ExcludeFromDocsAttribute`
- `Unity.Collections.LowLevel.Unsafe`: `NativeContainerAttribute`, `NativeContainerIsAtomicWriteOnlyAttribute`, `NativeContainerIsReadOnlyAttribute`, `NativeContainerNeedsThreadIndexAttribute`, `NativeContainerSupportsMinMaxWriteRestrictionAttribute`, `NativeContainerSupportsDeallocateOnJobCompletionAttribute`, `NativeContainerSupportsDeferredConvertListToArrayAttribute`, `NativeDisableContainerSafetyRestrictionAttribute`, `NativeDisableParallelForRestrictionAttribute`, `NativeDisableUnsafePtrRestrictionAttribute`, `NativeSetThreadIndexAttribute`, `NativeSetClassTypeToNullOnScheduleAttribute`
- `Unity.Jobs.LowLevel.Unsafe.JobProducerTypeAttribute`

The family is given at once because each missing name costs a full harness run. Only names the corpus's loader was seen to need are confirmed; the others are the same family, declared so the next one does not stop the loader.

No host logic changed. The loader's behaviour, the database hook and the timing are as they were.

## Test

`modhost/Tests/FarStandInTests.cs`: `Reading_the_attributes_of_members_with_the_engine_markers_does_not_throw`. A parameter carrying `ExcludeFromDocs` and a private struct carrying `NativeContainer` are read with `Attribute.GetCustomAttributes`, which must return the marker type. Before the stub, the test did not compile; after, it passes.

Result: `FarStandInTests` 4 of 4 pass (`PERIAPSIS_KSP_INSTALL` set).

## Measurements

Harness `-harness launch`, native host (`PERIAPSIS_MODHOST_NATIVE=1`), `-mod-log info`, `--max-fps 30 --audio-driver Dummy`, install `KSP-modtest` (not copied), `-mods` = all 52 non-stock GameData folders (Harmony and KSPBurst included, the ModuleManager cache folders not) plus `ModuleManager.4.2.3.dll`. ModuleManager and FAR both loaded (log: `Mods loaded`, `FerramAerospaceResearch (mod): 0 parts, 6 patch files, 3 dlls`).

| run | mod exceptions (total) | FARAeroPartModule.Start stress (ArgumentOutOfRange) | FAR addon loader |
|---|---|---|---|
| baseline (plan 1829 branch) | **421** | **70** | aborted (`ExcludeFromDocs` missing) |
| after the full fix | **275** | **0** | completes |

Removed by the fix: the 70 stress exceptions, the FAR flight-GUI groups (20 + 20 + 10 in the baseline top list), and the coroutine groups that came with them. Remaining FAR entries are the old ones this plan does not cover: `GeometryPartModule.DoRebuildMeshFlight` (21 TweakScale null references, 21 + 8 + 5 + 5 + 4 more), `FARVesselAero.FixedUpdate` `HasModuleImplementingFast` (1). The `DetermineStressTemplate` line count in the log is 0 after the fix.

Not measured directly: the list's count. The evidence that `StressTemplates` holds the seven templates is that `DetermineStressTemplate` no longer throws and the loader completes. A probe that reads the list would confirm the count if needed.

## Open (not traced here)

- `GeometryPartModule.DoRebuildMeshFlight` coroutine errors (TweakScale, Restock, `List` index): the host logs only the top frame of a repeated coroutine, so the inner stack is not in the log.
- Other attribute-type gaps may still stop other mods' scans (the same whack-a-mole). Any new "Exception while loading ... addons" line names the next one.
- KSPTextureLoader `TextureLoader` cctor: `UnityEngine.Cubemap` missing from the stand-in (10 exceptions, unchanged).
