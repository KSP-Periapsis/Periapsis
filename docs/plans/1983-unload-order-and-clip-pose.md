# 1983: unload order and clip pose (the two items 1981 diagnosed)

**Status:** partly done. Branch `1983-unload-order-and-clip-pose` from `origin/experimental-native-modssupport` (plan 1981's head). Not pushed. Item 1 (the nearby craft's unload) is fixed and its test passes. Item 2 (the seismic hammer's arm) is partly fixed: the stand-in now poses the clip's transforms, but the thump still misses; the remaining gap is recorded below. The one-time NRE at IL 0x16 is diagnosed, not fixed.

## Goal

Plan 1981 left two DMagic DLL items open (`docs/plans/1981-dmagic-seismic-laser-reset.md`):

1. `NativeFlightWorldTests.A_nearby_vessel_not_controlled_runs_its_dll_modules_is_saved_and_unloads`, line 198: `VesselsLoaded` holds 2 where 1 is expected.
2. `DMagicSeismicTests` (2 tests): the thump ray misses because the stand-in `Animation` poses no geometry; the hammer's arm is moved by the clip `hammerAnimation`.

## Results (run alone, corpus `KSP-modtest`)

| Test | Before | After | Cause |
|---|---|---|---|
| NativeFlightWorldTests.A_nearby_vessel_not_controlled_runs_its_dll_modules_is_saved_and_unloads | fail at line 198 (`VesselsLoaded` 2, expected 1) | **pass** | Two causes, both fixed. (a) The session ran the provider's `MirrorUnloaded` before `EnsureExternalHosts` in the same step, so the provider's guard still saw the craft's DLL part and skipped it. (b) The whole-vessel mirror places plain "bare" pod parts on a craft only while it is loaded; when the craft left range nothing removed them, so the loaded stand-in kept its pod (`DropIfEmpty` needs no parts) and stayed in `FlightGlobals.VesselsLoaded`. |
| DMagicSeismicTests.The_seismic_hammer_alone_loads_arms_and_scores_from_its_dll | fail at the thump (line 129) | fail at the thump (line 129) | The arm now moves (see below), but the thumper casing's forward stays horizontal through the clip, so the ray does not point down at the ground. |
| DMagicSeismicTests.An_armed_pod_100_m_away_pairs_with_the_hammer_from_their_dll | fail at the thump (line 129) | fail at the thump (line 129) | Same as above. |

## Changes

- `sim/Presentation/DemoFreePlaySession.ExternalModules.cs` (`TickExternalModulesHeld`): `EnsureExternalHosts()` now runs before `MirrorUnloadedExternal`. A craft that left the load range has its hosts disposed in the step it leaves, and the mirror then sees no DLL part of it.
- `modhost/Runtime/NativeModuleProvider.cs` (`MirrorUnloaded`): a craft that is mirrored as unloaded has its loaded stand-in emptied of bare parts (`RemoveBareParts` with no part kept) and dropped (`DropIfEmpty`) before its unloaded stand-in is made.
- `modhost/Stubs/UnityEngine.AnimationModule/Animation.cs`: `AnimationClip.Pose` (a host delegate, given the clip time). `Animation.Sample()` calls it for each enabled state, and `EngineTick` now advances the states and then calls `Sample()`.
- `modhost/Runtime/ModelClipPlayer.cs` (new): a clip's transform curves are resolved onto the stand-in's transforms once, when the part is built (`ClipTargets.ResolveOwner` and `ResolveCurveTarget`, the shared resolver over a `Transform` tree), and each step the shared sampler (`ClipPose.SampleAll`, the same one the Godot head uses) poses them. The clips come from the part's `.mu` files through the data layer's `ModelAnimation` (no new parser).
- `modhost/Runtime/NativeWorld.cs`: `BuildModel` takes `ModelClip` (name, seconds, owner path, the data clip) and binds each clip after the model's objects exist. `NativePartHost.Create` keeps its tuple overload (name and seconds, no curves) so the callers that have no model file are unchanged.
- `modhost/Runtime/NativeModuleProvider.cs` (`Clips`): returns `ModelClip` with the curves.

## Item 2: what the stand-in now does, and the gap left

Measured with the hammer on the pad (the clip `hammerDeploy`, 11 transform curves, 3 target paths resolved: `Base/MainArm`, `Base/MainArm/RotationTransform/ThumperBody`, `.../ThumperCasing/Thumper`; the clip `Arm` also binds, with 3 targets): `Base/MainArm`'s local rotation moves each step, and the thumper's world position drops by about 0.3 m over the clip. The thumper's forward (the ray direction, `ExtensionTransform`) stays at (-0.50, 0.17 to -0.00, 0.85) and does not tilt down, so the ground ray still does not meet the ground in `RunThumper` ("can't impact the surface from here").

**Not established:** why the casing's forward does not tilt with the arm. Candidates: the `RotationTransform` or `ThumperBody` rotation curves cancel the arm's tilt, a channel is not sampled (`localEulerAnglesRaw` or a missing axis), or the thump is judged at a clip time the arm is not yet down. The clip curves for those two transforms were not dumped.

## One-time NRE at IL 0x16 (not fixed)

The NRE in `DMSeismicHammer.Update` is on the hammer's first Update: the handler's static `instance` is still null. Start order in our host (`modhost/Stubs/UnityEngine.CoreModule/EngineRuntime.cs`, `Tick`): the start-check loop sends `Start` to every live, not-yet-started behaviour in the tick's snapshot, and only then the `Update` loop runs. That matches Unity's rule (every `Start` of a frame before the first `Update`). So the ordering in our tick is not the cause. The handler is therefore not yet started at the hammer's first Update because it is created after that tick's snapshot or is not created until later. Not verified which; the test still counts the NRE in `_exceptions`.

## Checks

- Item 1 alone: pass (the corpus run above).
- Seismic class: 0 of 2 (the thump, line 129); the arm moves.
- Regression (animation-driven classes, corpus): see the hand-back.
- `dotnet build` of the modhost runtime with `--no-incremental`: 0 warnings.
