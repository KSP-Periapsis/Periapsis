# Plan 1822: TweakScale on B9 and Firespitter parts (ScaleType null, FS float slider)

Status: partly done on branch `1822-tweakscale-b9-float` (from `1821-tweakscale-modparts`). Not pushed, not merged.

## Problem 1: B9 part's TweakScale ScaleType is null

Measured (`editor-part-mods -mods-tweakscale`, all 51 mods, `PERIAPSIS_TWEAKSCALE_PART=B9_Adapter_SM1`, 30 fps cap):

- Stack: `SetupPrefab` throws NullReferenceException at its own body (no lambda frame), so the cause is the `.config` of a
  `GameDatabase.GetConfigs("PART").FirstOrDefault(c => c.name.Replace('_','.') == part.name)` that matched nothing.
- Cause: the stand-in names the part's game object from the config name with its underscores kept (`B9_Adapter_SM1`). TweakScale
  reads the config name with underscores as dots, so the names differ and nothing matches. A stock fuel tank has no underscores and
  matches (its module reads `type = stack`, `ScaleType` set).
- Fix (`modhost/Runtime/NativeWorld.cs`, `NativePartHost.GameObjectNameOf`): the game object takes the config name with underscores read as
  dots, in both `Create` and `PrefabOf`. Names without underscores are unchanged.

| Run | module `type` | `ScaleType` | slider range | `Setup`/`SetupPrefab` NRE |
|---|---|---|---|---|
| before (`out1`) | NULL | empty | 0 to 1 | `SetupPrefab` NRE at boot (1 per prefab) |
| after (`out2`) | stack | `ScaleType {name = stack, isFreeScale = True, 14 scaleFactors}` | 0.1 to 20.05 | boot NREs remain in `Setup`/`IsPartMatchesPrefab` (27 NRE lines in total, most from the other mods) |

## Problem 1, still open: the rescale does not take

After the fix, the B9 slider is set to 2.5 and the module's `currentScale` becomes 2.5, but the slider text reads `Scale: 1.25`,
`mass` stays 0.031 t and `rescaleFactor` stays 1.25; the reload reads `currentScale=2.5` with the slider at 1.25. The stock fuel tank
does rescale (1.25 to 2.5, mass 2.0 t) in the same build. Not traced: what in the scale path (`OnTweakScaleChanged` /
`HandleTweakScaleChanged` / the scaler) does nothing for a B9 part. The log shows no NRE after the set, so the path returns early.

## Problem 2: Firespitter FSfloatStrut

Not fixed in this plan. The companion `TweakScalerFSbuoyancy.InitModule` still fails with "TweakScale not found!" from
`Integrator.Implementation..ctor` (`this.part.Modules.GetModule<TweakScale.TweakScale>()`, public `Source/TweakScalerFSBuoyancyIntegrator/Integrator.cs`).
The stand-in's `GetModule<T>()` is `m is T`, and the TweakScale module's type is the same `Scale.dll` copy (`integratorTypes` line: same as
module type). The probe added in this plan (`shipOwners`, `ModStateProbe.EditorShipOwners`) shows each module's part; on the B9 part every
module sits on its own part and TweakScale is listed. FSfloatStrut's own run was not repeated with this build, so its owner list is unmeasured.
Next: run `PERIAPSIS_TWEAKSCALE_PART=FSfloatStrut` and read `shipOwners`; if the companion's module sits on a different part, the cause is
`PartModuleAdding.PendingPart` (a module's owner is taken from a static set around `AddComponent`).

## Change

- `modhost/Runtime/NativeWorld.cs`: `NativePartHost.GameObjectNameOf` (underscores read as dots), used in `Create` and `PrefabOf`.
- `modhost/Runtime/ModStateProbe.cs`: `EditorShipOwners()` (each editor-ship part's name, instance id and modules, with whether each module's part is that part).
- `godot/Scripts/Harness/Editor/EditorCheck.TweakScale.cs`: the `-mods-tweakscale` report adds `shipOwners`.

## Verification

- `dotnet build godot/Periapsis.Godot.csproj --no-incremental`: 0 warnings, 0 errors.
- Quick tier: see the commit message / hand-back for the `Passed!` counts.
- Harness runs: `out1` (before) and `out2` (after the name fix), B9_Adapter_SM1, all 51 non-stock folders, `--max-fps 30`, background.

## Open

- Problem 1 rescale: the B9 slider does not change mass or rescale factor (above).
- Problem 2: FSfloatStrut slider and the companion's TweakScale lookup (above). Not re-measured with this build.
- DMagic and Firespitter ScaleType: not measured in this plan.
