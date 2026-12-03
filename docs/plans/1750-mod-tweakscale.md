# Plan 1750: TweakScale (part rescaling) through the native host

Status: partly done on branch `mod-tweakscale` (see Outcome). Owner's request: pick popular mods, install them, make them work. This plan is TweakScale.
The target branch is `experimental-native-modssupport`, never `main`.

## Problem

TweakScale 2.4.8.9 (the `TweakScale/TweakScale` GitHub release `RELEASE/2.4.8.9`, 2026-03-22, `TweakScale-2.4.8.9.zip`, 463,697 bytes, SHA-256
`436AF514AE90E900902CDC77272794BFB9095FB28646B06B5916DCC5C72B3BEC`) lets a player resize a part, and its mass and cost follow. Its rescaling is the DLL's
(`ModuleTweakScale`, the `Scale.dll` engine, `KSPe.Light.TweakScale.dll`); nothing of it exists in the sim. By default the native host runs only
`DMagicOrbitalScience` (`PERIAPSIS_MODHOST_NATIVE_MODS`), so TweakScale's DLLs never run.

## Measured state (native census, no harness)

Test copy: a temporary copy of the reference install (4,508 files, 5.58 GB) with `GameData/TweakScale` and `GameData/999_Scale_Redist.dll` from the
release. Not copied: ModuleManager (a dependency TweakScale does not ship; the patch files are read by our own patcher, so the copy does not need it) and
`ModuleManagerWatchDog` (its DLL is a ModuleManager hook). Probe: `modhost/Tests/TweakScaleFromDllTests.cs` (corpus-gated, `PERIAPSIS_MOD_CORPUS`).

| DLL | Types loaded | Methods compiled | Game-side refs missing (before, after this plan) |
|---|---|---|---|
| `999_Scale_Redist.dll` | 6 of 6 | 8 of 8 | 0, 0 |
| `KSPe.Light.TweakScale.dll` | 201 of 212 | 671 of 770 | 60, 24 |
| `Scale.dll` | 84 of 110 | 246 of 321 | 81, 31 |
| `TweakScale.WatchDog.dll` | 24 of 26 | 0 of 61 | 27, 0 |

The denominators are the census's own (every type and method the DLL defines). Before this plan's change the same run gave the same type and method counts:
the missing references were the `UnityEngine` names, not the failures.

## Cause of the missing references

A mod built against the single engine assembly names `UnityEngine.GUI`, `GUIStyle`, `GUIStyleState`, `GUIContent`, `GUILayout`, `GUILayoutOption`, `GUISkin`,
`Event`, `EventType`, `FontStyle`, `TextAnchor` and `Input` under `UnityEngine`. The loader maps `UnityEngine` to the core stand-in, but those types are
defined in the IMGUI, text and input stand-ins, so the reference does not resolve.

## Fix (generic, no mod name in the core)

- **Forwards.** `modhost/Stubs/Assembly-CSharp/UnityModuleForwards.cs`: `TypeForwardedTo` for the 12 names. `Assembly-CSharp` already referenced the IMGUI and
  text stand-ins (plan 1635 forwards the framework shims the same way); it now also references `UnityEngine.InputLegacyModule`.
- **Rewrite.** `ModAssemblyRewriter.UnityEngineForwards` lists the names; a DLL's `TypeRef` to `UnityEngine.<name>` is pointed at the `Assembly-CSharp`
  row (the rewriter's existing mechanism, one coded index). `ForwardedType` gives the type a census lookup needs.
- **Census.** `NativeLoadCensus.Present` and the kind-reference filter follow a forwarded name, so the census reports it present where the module defines it.

Tests: `modhost/Tests/UnityEngineForwardTests.cs` (each listed name resolves through `Type.GetType(name + ", Assembly-CSharp")` to the module's type; a nested
name resolves through its forwarded outer type) and the corpus probe's assertion that no forwarded name is reported missing for the TweakScale DLLs.

## Not done (and why)

- **The runtime rescale.** Not wired. Nothing runs `ModuleTweakScale` by default; with `PERIAPSIS_MODHOST_NATIVE=1 PERIAPSIS_MODHOST_NATIVE_MODS=TweakScale`
  the part would get a stand-in module, but scaling the stand-in part, its mass, cost and attach nodes in the sim is not built and was not measured.
- **The remaining load failures.** 11 types of the main DLL and 26 of `Scale.dll` fail with a `UnityEngine` file-load exception ("An operation is not legal
  in the current state", 0x80131509) that the forwards did not touch; its cause is not known. Also missing: `Assembly-CSharp` members (`Matrix4x4D`,
  `ConfigNode.Value` constructor, `ConfigNode.SetValue`, `AssemblyLoader.LoadPlugin`, `HighLogic.fetch`, `GameSaveFolder`, `Part.attPos`, `AttachNode.offset`,
  `FloatCurve.Curve`, `ModelParticleFX`, `XKCDColors.OffWhite`, `BaseFieldList.ReflectedType`), `Transform.hasChanged` and `Translate`, `Debug.logger`,
  `Time.smoothDeltaTime`, `System.AppDomain.Load` (the shim forwards the type, not these overloads), and the Windows-only `Directory` access-control methods.
- **Harness runs.** None. The harness needs a double-precision Godot editor, which this machine did not have (no C++ toolchain, no SCons, and no built editor
  in the logs), so the editor scale, save/load and flight checks are not done. The screenshots asked for are not taken.
- **The compatibility table.** `docs/43` is generated from the owner's full test copy (47 folders). Regenerating it from a copy that holds only
  TweakScale would drop 46 rows, so the table was not rewritten here. The row is in `sim/Docs/ModCompatibilityNotes.cs` (status `Not loaded`, plan 1750),
  so the next full regeneration includes it.
- **The patch files.** TweakScale's `patches/*.cfg` (`#@TWEAKSCALEBEHAVIOR`, `TWEAKSCALEEXPONENTS`, `BULKHEADSCALE`) were not checked against the stock parts.
  The `#@` edits are not known to be in our patch dialect (`docs/40`, 31 such nodes unsupported in the earlier count).

## Outcome

See the task doc `1750-mod-tweakscale-task.md` for the commit, the test runs and the warnings count.
