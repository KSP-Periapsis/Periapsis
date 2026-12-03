# Plan 1803: TweakScale with all mods enabled (GetTypes must succeed for every loaded assembly)

Status: done on branch `mod-ts-allmods`, squash-merged to `experimental-native-modssupport`. Continues `1789-mod-ts-realstart.md`.
Target `experimental-native-modssupport`, never `main`.

## Problem

With TweakScale alone the head starts (plan 1789). With all 51 mod folders of the modtest install enabled, the owner's log showed two
failures in TweakScaleCompanion's start:

1. `MissingMethodException: Method not found: 'Void System.AppDomain.add_AssemblyResolve(System.ResolveEventHandler)'` from
   `KSPe.Util.SystemTools.Assembly..cctor()`.
2. `ReflectionTypeLoadException` from `KSPe.Util.SystemTools.Type.Find.ByQualifiedName` (`Version`1` static constructor), reached from
   `Type.Find` / `Type.Exists` in `TweakScaleCompanion.FS.Buoyancy.Startup.Awake` and `TweakScaleCompanion.Frameworks.Startup.Start`.

## Findings

- (1) not reproduced on this branch. Two all-mods hub runs (`-harness hub`, modtest copy, 51 folders) and the all-mods editor run log
  no `AppDomain` / `add_AssemblyResolve` line. The shim `modhost/Stubs/FrameworkShims/AppDomain.cs` already has the `AssemblyResolve`
  event (plan 1789). The owner's log may come from a build before 1789 or from a different install; not established.
- (2) reproduced [C]. KSPe's `Type.Find` calls `GetTypes()` on every loaded assembly of the domain. Four loaded assemblies do not return their
  types: `Kopernicus` (65 of 615 types, missing stock types of Assembly-CSharp: `MapSO`, `AtmosphereFromGround`, `LandClass`, the `PQSMod_*`
  family, `LibNoise.*`, `PQSCity` as a `PQSMod`), `KSPTextureLoader` (`Unity.IO.LowLevel.Unsafe.ReadHandle`, `ScreenWrapper` nested in
  `AddDebugScreens`), `KSPTextureLoader.Burst` (`UnityEngine.PropertyAttribute`), and `Unity.Collections` (`Unity.Burst.SharedStatic\`1`,
  `Unity.Jobs.IJob`). Each fails because a stand-in lacks a type it derives from, implements, or holds by value.
- The ModLoader constraint of Kopernicus is `ModLoader<T> where T : PQSMod` (read by reflection in a diagnostic run). The real game's `PQSCity` and
  `PQSLandControl` derive from `PQSMod`, so the stand-ins now do too.

## Changes

Stand-ins (empty types so the mods' types load; members are not modelled):
- `modhost/Stubs/Assembly-CSharp/StockTypesLoadable.cs` (new): the Kopernicus and debug-screen types, the `LibNoise` family and its `Modifiers`,
  `MapSO.MapDepth`, `PQSLandControl`, the `PQSMod_*` family, `AddDebugScreens.ScreenWrapper`, `PSystem`, `LandClass` (top level and nested).
- `modhost/Stubs/Assembly-CSharp/CareerContracts.cs`: `PQSCity` is `partial` and derives from `PQSMod` (was `MonoBehaviour`).
- `modhost/Stubs/UnityEngine.CoreModule/StockEngineTypesLoadable.cs` (new): `Unity.Jobs.IJob`, `Unity.IO.LowLevel.Unsafe.ReadHandle`,
  `GraphicsFormat`, `WaitForSecondsRealtime`, `Texture2DArray`, `Texture3D`, `PropertyAttribute`.
- `modhost/Stubs/UnityEngine.PhysicsModule/StockPhysicsMaterialLoadable.cs` (new): `PhysicMaterial`.
- `modhost/Stubs/Unity.Burst/SharedStatic.cs` (new): `SharedStatic<T>` and `StaticTypeReinitAttribute`.

Test (census, install-backed):
- `modhost/Tests/ModAssemblyTypesTests.cs` (new): loads the corpus folders as the host does (`NativeModLoader.Load`, every folder but the two
  stock ones) and calls `GetTypes()` on every loaded assembly and every stand-in. Asserts none throws `ReflectionTypeLoadException`.

Quick-tier fix from the lead (plan 1800 on origin):
- `tests/Periapsis.Sim.Tests/ModCompatibilityDocTests.cs`: the SCANsat row and totals expect `Works with gaps` (its notes row).

## Outcome

Modtest copy: `C:\tmp\tsall-modtest2` (51 mod folders, PartDatabase.cfg from the reference install). Every run wrote its own logs into the copy,
so the census tests needed a fresh copy (the corpus guard rejects that).

- Census: `ModAssemblyTypesTests`: 112 assemblies checked (mods and stand-ins), 0 whose `GetTypes()` throws (was 4 before the stand-ins).
  `ModLoadCensusTests` passes. Targeted modhost run (census, TweakScale, ModuleManager, stand-in API, exception cap): 26 of 26 passed.
- All-mods hub (`-harness hub -mods <51>`; this run used the head built before the last three stand-ins, `PSystem`, `Texture3D`, `StaticTypeReinitAttribute`):
  - TweakScale / KSPe errors in the log: 0 (`grep` for TypeInitialization, Method not found, ReflectionTypeLoad, Could not load type with
    KSPe or TweakScale: 0). Before the fix the same run showed the `Version`1`, `Buoyancy.Startup` and `Frameworks.Startup` failures.
  - Remaining type-load warnings are other mods: Kopernicus runtime utility (`FlightGlobals.GetBodyByName` missing), KSPTextureLoader's
    texture loader, `PlanetariumCamera.GetCameraTransform` missing. Not in this plan.
  - The hub scenario fails at the pad hover ("hovering the pad's projected point must hover 'LaunchPad'"). The same check failed with the
    previous build (before the stand-ins), so it is not caused by this plan. Not investigated here.
- Editor (`-harness editor-part-mods -mods-tweakscale`, all 51 mods): FL-T400 fuel tank, slider 1.25 to 2.5, `currentScale` 2.5,
  `rescaleFactor` 2.5, mass 2.000 t, LiquidFuel 1440.0 / 1440.0, Oxidizer 1760.0 / 1760.0. The saved craft reloads at 2.5 with the same
  numbers (`massReloadedTonnes` 2). Zero TweakScale or KSPe errors in the run log. This run used the head built before the last three stand-ins
  (`PSystem`, `Texture3D`, `StaticTypeReinitAttribute`); those touch only Kopernicus and KSPTextureLoader.
- Pictures (`C:\tmp\tsall-shots`): `editor-tweakscale-set.png` shows the tank at 2.5 with the window's LiquidFuel and Oxidizer at 1440 and
  1760 and the Scale slider at 2.5. The tank is visibly wider than the stock one behind the window. A Click Through Blocker focus dialog
  (ClickThroughFix's one-time popup) covers the centre; it is that mod's first-run dialog, not a TweakScale message.
  `editor-tweakscale-before.png` is the stock size, `editor-tweakscale-reloaded.png` the reload, and `hub3-overview.png` the hub.
  The readout in the picture reads "1 part, 2.000 t dry".

Failure (1) remains unreproduced; if the owner's all-mods log still shows it, the owner's build predates plan 1789 or its install differs.
