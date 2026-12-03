# 1921: Kopernicus's StarLightSwitcher (HomeStar) and ShadowMan (scaled-space camera) sites in the MechJeb ascent

Branch `1921-kopernicus-homestar-shadowman`, from `origin/experimental-native-modssupport` (85a765d9). Committed locally, not pushed.

## Result

- **ShadowMan.Init (scaledSpaceCamera): fixed.** The stand-in destroyed the stock camera "Camera ScaledSpace" on the scene change to the editor. Fix: the stock cameras are kept across scenes (`DontDestroyOnLoad`, `StockSystemPrefab.MakeStockCameras`). The site is gone from the run's log, and the check's count fell from 25 to 22 with it.
- **StarLightSwitcher lambda (HomeStar.SetAsActive): open.** HomeStar still returns null in the ascent run. The reason is recorded below. A first attempt did not clear it and was reverted.
- Ascent still closes. Camera-fix run: apoapsis 80,112.6 m, periapsis 79,417.9 m (baseline 80,112.4 m, 79,385.0 m). No new fault site.

## Measurements (`-harness editor-part-mods -mods-flight-computers -mods-autopilot ascent -ascent-until 12400`, the plan 1891 mod list, install `KSP-modtest` read only, `PERIAPSIS_FAULT_SITES=1`)

| Run | Code | Check count (`modExceptions`) | Apoapsis | Periapsis | Fault sites |
|---|---|---|---|---|---|
| base (`85a765d9`) | as pushed | 25 | 80,112.4 m | 79,385.0 m | StarLightSwitcher lambda, ShadowMan.Init, TweakScale.SetupFromConfig, HasModuleImplementingFast (and a Kopernicus.Logger cctor line, once) |
| cam (this branch) | camera kept across scenes | 22 | 80,112.6 m | 79,417.9 m | StarLightSwitcher lambda, TweakScale, HasModuleImplementingFast |

The check's count is the one in the harness failure line. These sample counts are one run each; plan 1917 measured 23 on its branch, so the base here (25) differs from it on the same commit range, as runs do. Per-group counts were not reconciled beyond the fault-site lines.

The harness reports a failed check (the scenario needs zero), so both runs exit non-zero.

## How the sites come about (from the IL, not decompiled source)

Tool: `docs/analysis-tools/modil` (new, uncommitted until this branch's commit). It walks method bodies of one mod DLL with `System.Reflection.Metadata` and prints each instruction with its operands resolved (`--type <class>` dumps a class's methods, `--refs <text>` lists the methods that refer to a name). It never loads the DLL.

**HomeStar** (`StarLightSwitcher::HomeStar`, a property with no cache) is:
`PSystemManager.Instance.localBodies.First(b => b.flightGlobalsIndex == 0).scaledBody.GetComponent<StarComponent>()`.
In the stand-in, `localBodies` is `FlightGlobals.Bodies` (`FlightComputers.cs:925`), which holds the spawn's Sun.
`StarComponent` is added only by `ScaledVersionLoader.Apply` (star branch, `AddComponent<StarComponent>` on `Value.scaledBody`). `Value` is the body Kopernicus's loader made from the Sun template, which is a different object from the spawn's Sun. The run's own log shows this: `Kopernicus star 'Sun' before Start ... the spawn's star is the same body False`.

**The match that SetAsActive needs.** `StarComponent.SetAsActive` (after the loop) calls `KopernicusStar.Current.shifter.ApplyAmbient()`, and `Current` is set only when `KopernicusStar.Stars[i].sun` equals the component's `CelestialBody`, which `StarComponent.Start` takes from `localBodies` by its `scaledBody`. So a fix that only gives the spawn's Sun a `StarComponent` moves the NRE into `SetAsActive` unless the star's `sun` is the spawn's body too. `Update` skips all of this when `KopernicusStar.UseMultiStarLogic` is false (the run reports it false), so the per-frame path is not the risk.

**ShadowMan.SetupMainCameras** takes `Camera.allCameras.FirstOrDefault(c => c.name == "Camera ScaledSpace")` (and Camera 01, Camera 00, Landscape Camera). `Init` dereferences `scaledSpaceCamera` when `HighLogic.LoadedScene != 8`. The probe run (`PERIAPSIS_FAULT_SITES` aside, a temporary destroy log) showed the destroy: `DestroySceneObjects` (`NativeModuleProvider.cs:3034`, called from `EndScene` at the scene change to the editor) destroyed the root "Camera ScaledSpace". The root was not kept across scenes, and it held a component of a mod assembly (ShadowMan's own `BufferManager`, added on its first `Init`), which is the destroy rule. Stock KSP keeps these cameras from the loading screen on.

## Tried and reverted

- **Give the spawn's Sun the star component and redirect the star to it** (`KopernicusStarLight.BeforeStart`: `KopernicusStar.sun` set to the spawn's body, light shifter and `Kopernicus.RuntimeUtility.StarComponent` added to the spawn's `scaledBody`). The run took the spawn's body (log: `taken as the spawn's body True`), but the lambda NRE stayed and `SetAsActive`'s debug line `Set active star` never logged, so `HomeStar` still returned null. Not yet explained: the component was added (`AddComponent(Type)`), so either `localBodies`' index-0 body is not the spawn's Sun in this run, or `GetComponent<StarComponent>` misses a component added from a Type. Reverted; not kept.

## Open (next steps)

- **StarLightSwitcher lambda, 2 stack lines per run (3 exceptions in the check).** Next: log `FlightGlobals.Bodies[0]` (name, identity, scaledBody's components) in the `HomeStar` path at the lambda, to see whether `localBodies` index 0 is the Sun and whether the scaled body holds a `StarComponent` when the lambda fires. If `localBodies` is not the spawn Sun, the fix is the identity of the body Kopernicus registers in `FlightGlobals.Bodies`, not a component.
- **TweakScale, HasModuleImplementingFast** unchanged from plan 1917.

## Verification

- `dotnet build godot/Periapsis.Godot.csproj --no-incremental`, `modhost/Runtime/Periapsis.ModHost.Native.csproj --no-incremental`, `docs/analysis-tools/modil/modil.csproj --no-incremental`: 0 warnings, 0 errors.
- Quick tier, `dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"` with `PERIAPSIS_KSP_INSTALL` set to the workshop's reference install: `Periapsis.Data.Tests` 1335 passed (of 1335); `Periapsis.ModHost.Native.Tests` 338 passed, 7 skipped (of 345); `Periapsis.Sim.Tests` 6196 passed, 1 skipped (of 6197). Three `Passed!` lines.
- Targeted: `StockSystemPrefabTests` 10 of 10, including the new `MakeStockCameras_marks_each_camera_kept_across_scenes`.
- No personal paths in committed files (the runs used `C:/tmp/p1921-runs`, deleted at the end of the task).
