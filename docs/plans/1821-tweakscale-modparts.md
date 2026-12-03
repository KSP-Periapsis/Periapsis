# Plan 1821: TweakScale on the mods' parts (B9, DMagic, Firespitter) with all 51 mods

Status: partly done on branch `1821-tweakscale-modparts` (from `1816-tweakscale-companion`). Target `experimental-native-modssupport`, never `main`.
Continues `1816-tweakscale-companion.md`. Not pushed.

## Problem (all 51 mods, `-mods`, `editor-part-mods -mods-tweakscale`)

1. TweakScale's module on B9, DMagic and Firespitter parts: `Setup` throws (`Sequence contains no elements` in `TSGenericUpdater..ctor`;
   `NullReferenceException` in `SetupFromConfig`), and its `ScaleType` and `scaler` stay null.
2. The companion's FS buoyancy integrator: `TweakScale not found!` from `Integrator.Implementation..ctor`, muted after 10 frames.
3. FSfloatStrut: the scale slider reads 0.9 after setting 2.5, the mass stays 0.005 t, the rescale factor stays 1.25.
4. TweakScale's "Houston, we have a Problem" duplicate Scale.PartDB dialog: not re-checked in this plan (see Open).

## Cause, measured

- **Fix 1 and 2, one generic cause (fixed).** `Part.AddModule(Type, name)` (`modhost/Stubs/Assembly-CSharp/World.cs`) woke the module inside
  `AddComponentWithPart` (AddComponent runs Awake) and added it to the part's module list after. TweakScale's `OnAwake` -> `Setup` ->
  `CreateUpdaters` -> `TSGenericUpdater(part)` runs `part.Modules.OfType<TweakScale>().First()` (public TweakScale source, `Source/Scale/Updater.cs`).
  The module was not yet listed, so `First()` threw and `Setup` stopped before it set its state. The companion's integrator, which does
  `part.Modules.GetModule<TweakScale.TweakScale>()` (public `Companion_FS` source, `Source/TweakScalerFSBuoyancy/Integration.cs`), found nothing
  in its first frames and was muted.
- **Not a second copy of the type.** The companion's integrator field and the module's type come from the same `Scale.dll` copy (same module version
  id, `integratorTypes` in the report). `GetModule<TweakScale.TweakScale>` at the checkpoint finds the module.
- **Fix 1, B9 (open).** B9_Adapter_SM1's TweakScale module reads `type = NULL`, `ScaleType` empty, `scaler` empty, `defaultScale = 1.25`. The
  `type = stack` of `TweakScale/Deprecating/patches/B9_Aerospace/B9.cfg` (`%MODULE[TweakScale]`) does not reach the module, while `defaultScale` does.
  The B9 part's own file has only the ModuleB9PartSwitch MODULE (`B9_Aerospace/Parts/Adapter_M1/Adapter_SM1.cfg`), so the TweakScale MODULE is
  added by a patch. Not yet traced: which part-definition node the module's config is read from (`NativeWorld.AddModules`, `ConfigIndex`) for a
  B9 part that switches subtypes.
- **Fix 3 (open).** The FS float's window shows the companion's `tweakScale` field (`ExternalField:5:f:tweakScale`), not TweakScale's own scale.
  Setting it stores `currentScale = 2.5` in the TweakScale module and in the saved craft, but no rescale runs (`rescaleFactor` 1.25, mass 0.005 t)
  and the reload shows `Scale: 0.9` (`editor-tweakscale-reloaded.png`, FS float window). The companion's handling of the `tweakScale` field is not in
  the public `Scaler.cs`; the path that rescales the part after the field changes is not yet identified.

## Change

- `modhost/Stubs/Assembly-CSharp/PartModule.cs`: `PartModule.Awake` lists the module on its owner (`PartModuleList.AddOnce`) before `OnAwake`.
- `modhost/Stubs/Assembly-CSharp/World.cs`: `Part.AddModule(Type, name)` lists once (`AddOnce`), not twice.
- `modhost/Tests/PartModuleWakeTests.cs`: a module is listed on its part when its OnAwake runs, and once.
- `godot/Scripts/Harness/Editor/EditorCheck.TweakScale.cs`, `modhost/Runtime/ModStateProbe.cs`: the `-mods-tweakscale` report adds
  `moduleFieldsBefore`, `assemblyCopies`, `integratorTypes` (the diagnostics above).

## Measured (all 51 mods, editor harness, 30 fps cap, background)

| Run | `Sequence contains no elements` | `TweakScale not found!` | `SetupFromConfig` NRE | FS slider after set |
|---|---|---|---|---|
| before (`base`, `fs2`) | 8 | 1 (integrator muted) | 1 (boot) | `Scale: 0.9` |
| after the wake fix (`fs6`) | 0 | 1 (boot, not repeated) | 1 (boot) | `Scale: 0.9` (unchanged) |
| B9_Adapter_SM1 after the fix (`b9`) | 0 | - | - | `Scale: -1.0`, `type = NULL` |

Quick tier after the change: `Passed!` ModHost 124/124 (123 + the new test), Data 1335/1335, Sim 6188/6189 (1 skipped).
`dotnet build Periapsis.sln --no-incremental` and `godot/Periapsis.Godot.csproj --no-incremental`: 0 warnings, 0 errors.

## Round 2 findings

- **Houston dialog (fix 4): gone on this branch, present on the base.** `-harness tour -tour-bodies 1`, all 51 mods, `--max-fps 30`:
  `origin/experimental-native-modssupport` (`7fa43af9`) shows "Houston, we have a Problem!" ("Missing Class: The Assembly Scale.PartDB.19x is
  already loaded!") and logs "The Assembly TweakScalerFSBuoyancyIntegrator is already loaded!". This branch (`c23fbc86`, wake-order fix `0944c404`):
  no dialog, no integrator line, tour passed.
- **B9_Adapter_SM1 (fix 1, config side).** The patched part database holds `name = TweakScale; type = stack; defaultScale = 1.25` (report
  `patchedModules`), so the B9 patch does apply. The module still reads `type = NULL`. TweakScale's `OnLoad` (public source) runs
  `SetupPrefab` on the prefab path (`partInfo` null while modules load) and `ExecuteMyUpgradePipeline` -> `IsPartMatchesPrefab` on the instance
  path; both throw NullReferenceException in the B9 run. `OnLoad` then sets `type = ScaleType?.Name ?? "NULL"`, so a null `ScaleType`
  overwrites the config's `stack`. Not traced: which dereference in `SetupPrefab` / `IsPartMatchesPrefab` is null for a subtype-switching part.
  DMagic and Firespitter sets not re-measured.
- **FSfloatStrut slider (fix 3): the callback is bound.** The slider is TweakScale's own `tweakScale` field (`UI_ScaleEdit`). Its
  `onFieldChanged` has 2 subscribers in the editor ship (probe `sliderCallbacks`). The editor's set runs `onFieldChanged` under `Guard`
  (`NativeModuleProvider.EditorSetField`). Still open: what inside the rescale does not take (no Guard warning found in the log). Next: a probe
  after the set of the rescale path (`OnActiveFieldChange` / `HandleTweakScaleChanged` / the updaters' `OnRescale`).
- **Hang after the checkpoint (fix 4 of the coordinator's list).** The scenario writes its checkpoint, presses Launch, then waits in
  `Add(flight hub inactive)`. The 600 s scenario timeout counts frames (`_seconds`), so a blocked main loop never reaches it. A watchdog thread
  (`EditorCheck.StallCheck`: no frame for 90 s of wall time -> `harness-stalled.txt`, exit 3) is added and the timeout message now names the step.
  Not verified: the verification run exited with code 0 after the editor autosave, with no stall file and no scenario result line. The blocking
  call is not identified. No managed dump tool is installed on this machine.

## Open

- Fix 1 (B9, DMagic, Firespitter `ScaleType` null): traced to the `OnLoad` NullReferenceExceptions above; the dereference is not found.
- Fix 3 (FS float slider): the callback is bound; the rescale inside it does not take.
- Hang: the blocked call is not identified; the watchdog is unverified.
