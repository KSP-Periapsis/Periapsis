# 1648: modhost slice 34, the replacement aerodynamics mod and the community fixes

**Status:** done on the experimental branch `experimental-native-modssupport` (never merged to `main`). Limits in "Not done".
**Branch:** `1648-modhost-far`, squashed onto `experimental-native-modssupport`.
**ADR:** ADR-019, ADR-020 (branch scope), ADR-002. **Task doc:** `1648-modhost-far-task.md`. **Builds on:** plans 1620 (census), 1635 (patching
library recorded, not applied), 1641 (flight-integrator stand-ins, read-natively-or-run decision), 1646 (shared libraries). Runs beside plans 1642 and
1647; touches none of their mods' tests.

## Goal
1. Census of the aerodynamics mod's three DLLs and the community fixes; close the gaps that stop them loading and binding.
2. Decide how the mod's model drives our flight, and record it.
3. Its windows and toolbar button through the GUI layer.
4. The community fixes load with 0 exceptions; which of its options matter to us.

## Provenance
The mods' DLL metadata (the census, plan 1620; `modsigs`: names, signatures, string literals, never a method body), the mods' config files read as text,
the reference install's `Physics.cfg` for setting fallbacks, the engine vendor's public script reference for stand-in members. No original or engine
vendor assembly opened, no decompiled source read, no mod source read.

## Decision: option (b), our aerodynamics stays the flight's [C: measured what (a) needs]
Hosting the mod's model (a) needs, beyond the members closed here:
- **Geometry.** Its model voxelises every part from its render meshes (`Mesh.vertices`/`triangles` of each `MeshFilter`, `SkinnedMeshRenderer.BakeMesh`)
  and from a GPU pass (compute shaders, `AsyncGPUReadback`, command buffers: 16 + 16 + 12 census references). The stand-in parts carry `.mu` object trees
  but no vertex data, and the layer has no GPU [C: census; `SystemInfo.supportsComputeShaders` is false here, so the GPU exposure path is off].
- **Forces.** It applies forces per part from its vessel module's `FixedUpdate` through `Rigidbody.AddForceAtPosition`, with the flight-integrator
  mod's hooks replacing the stock drag. Our stand-in flight integrator steps nothing (plan 1641) and stand-in bodies do not move the craft.
- **State.** It reads per-part velocities, mach, density and the vessel's centre of mass and inertia each tick from the stand-ins; only some are mirrored.
- So (a) is a separate project: mesh data for every stand-in part, a driven integrator, and a sim hook (`IAeroModel`-style, per-part force and torque
  overriding ours). Not built: no hook was added to the core, so there was nothing to compare. A force sink is in place for whoever builds it
  (`Part.AddForce`/`AddForceAtPosition`/`AddTorque` sum into `PeriapsisTakeForces`) [H: never read by the host yet].
- (b) is chosen: the mod loads, its addons, settings and windows run, our aerodynamics flies the craft. **The stress breakage of plan 1618 is untouched**:
  it reads our aerodynamic forces, which stay the only ones applied.
- **One consequence on any branch [C: its config files].** Its patches are data, so our config database applies them with it installed:
  `!MODULE[ModuleLiftingSurface]` on 70-odd pods, heat shields and nose parts (their body lift is gone in our model), `!MODULE[ModuleCargoBay]` on every
  part (cargo bays no longer shield), and `GeometryPartModule`/`FARAeroPartModule`/`FARPartModule` on every part (DLL modules; with the native layer on,
  every part becomes a DLL-module part). Recorded in the compatibility doc; a support project could skip the mod's patches when its DLL is not run (backlog).

## Goal 1: census and gaps
- **New stand-in assemblies:** `Scale_Redist` (the rescaling mod's interface library: `TweakScale.IRescalable`, `IRescalable<T>`, `ScalingFactor`,
  `FactorSet`; the mod's wing and geometry modules implement it, so without it neither type loads and the loader held the whole DLL back as a missing
  dependency [C]); `Unity.Mathematics` (the 8 types and 31 members its voxel code uses, modsigs); `Unity.Burst` (the job marker attribute);
  `UnityEngine.UnityWebRequestModule` and `UnityEngine.UnityWebRequestTextureModule` (local files only, as the plan 1634 WWW stand-in).
- **Stand-in members** (`Stubs/Assembly-CSharp/Aerodynamics.cs`, `PatchTargets.cs`, `Stubs/UnityEngine.CoreModule/AeroGeometry.cs`,
  `Stubs/UnityEngine.PhysicsModule/BodiesAndBoxes.cs`, `Stubs/UnityEngine.UI/ScalerAndOverflow.cs`, `Stubs/0Harmony/Instructions.cs`, each labelled at its
  point of use): drag-cube faces, 26 physics settings (fallbacks the install's `Physics.cfg` [C]; writes kept for the process), part, vessel and body
  fields, `ConfigNode` value overloads, `ParseExtensions`, the mod's settings file (`KSP.IO.PluginConfiguration`, in memory [H]), save-upgrade pipeline
  names, `Vector3`/`Vector4`/`Bounds`/`Matrix4x4.inverse`/`Rect.Set`/mesh index members, compute and command-buffer names (no device [H]),
  `WaitUntil`/`WaitWhile` (`CustomYieldInstruction`), `ColorUtility`, `BoxCollider`, `Rigidbody` inertia, the generic `LoadAllAssetsAsync<T>`.
  Shape fixes: `Vessel.rootPart` is a field (4 DLLs) with a `get_rootPart()` method; `ModuleResourceIntake.area` is a double (2 DLLs);
  `PhysicsGlobals.SurfaceCurves` is a value-type field; `Vessel.velocityD` a field.
- **Loader.** A DLL is present under its assembly name too (the patch loader's file `ModuleManager.4.2.3.dll` is assembly `ModuleManager`, which the
  community fixes reference: they were held back as missing a dependency [C]).
- **Census (corpus totals; before is the branch before slice 33's rebase, after is on f7943d00) [C]:**

| DLL | types | methods | game refs |
|---|---|---|---|
| FerramAerospaceResearch.dll | 215/224 -> **224/224** | 1,088/1,323 -> **1,590/1,590** | 1,071/1,293 -> **1,331/1,331** |
| FerramAerospaceResearch.Base.dll | 150/167 -> **167/167** | 500/550 -> **638/640** | 199/289 -> **353/360** |
| ferramGraph.dll | 3/3 | 46/49 -> **49/49** | 81/83 -> **83/83** |
| KSPCommunityFixes.dll | 313/321 -> **321/321** | 1,232/1,828 -> **1,290/1,860** | 1,738/3,633 -> **1,883/3,655** |
| corpus | 7,514 -> 7,569 of 7,776 | 64,132/66,884 -> 65,060/67,397 | 21,482/26,322 -> 22,152/26,469; distinct missing 4,359 -> 3,981 |

  The 2 Base methods and 7 refs left are the raw-pointer helpers of its GPU path (`UnsafeUtility.MemClear`, `GetUnsafePtr`); the stand-in arrays are
  managed, so they are not given [H].

## Goal 3: running and windows
- **The loading screen gets frames (all mods).** `EnsureWorld` started the menu addons in the same frame as the "instantly" ones. Now the loading addons
  start, then whole frames run until 25 in a row have no coroutine pending and no extra pool thread busy (cap 1,500), the post-load hooks run, and again
  [P: the original's loading screen runs frames]. The mod finds its addons and reads its settings in background tasks there; its menu addon read an
  empty per-body table and threw (`KeyNotFoundException`) when the menu started first [C: the same call later succeeded].
- **Bodies before addons.** Bodies the head supplies before the world exists are mirrored before any addon starts (`SupplySceneBodies`).
- **Patch-only DLLs.** `NativeModLoader.PatchOnlyAssemblies` = the community fixes: loaded (the aerodynamics mod references it) but its addons and
  post-load hooks are not run. Its 7 addons install runtime patches (recorded, never applied, plan 1635) or replace the original's loader, config-node
  parser and load report, which our engine does not have; started, they threw 10 exceptions in the menu [C].
- **Result [C]:** `FerramAerospaceFromDllTests`: the patch loader, flight integrator, aerodynamics mod and community fixes load; menu (5 addons),
  space centre (3), editor (`EditorGUI`), tracking station and space centre again, 5 steps and GUI passes each: **0 exceptions** (from 55 at the first run).
  The settings button is on the space centre toolbar with `FerramAerospaceResearch/Textures/icon_button_stock` once its background load finishes.
- **Windows: not shown.** Pressing the settings button sets it on, but no window is recorded in the GUI pass [C]; why is not found (its window flag is a
  static the toggle sets; an `OnGUI` scene check is the guess [H]). The flight data and stability windows need a flight with its modules on parts, not run.
  No harness PNGs were made: with no window to draw they would show only the button.

## Goal 4: the community fixes
0 exceptions as loaded here (addons not started) [C]. None of its options matter to us: every one patches the original's code or loading. Its
`Settings.cfg` toggles are not read.

## Outcome (2026-11-14)
- Census above. `ModLoadCensusTests` passes again on f7943d00 (the 10 canvas members the new DLLs reference: `CanvasScaler`, `Graphic.material`,
  `Text` overflow, `Canvas.planeDistance`/`sortingLayerID`/`WillRenderCanvases`, `EventSystem.SetSelectedGameObject(go, data)`,
  `AssetBundle.GetAllScenePaths`).
- Compatibility doc: notes for both folders; `docs/43` regenerated.
- The whole ModHost project with the corpus: **102 of 103** before the test fix below, the failure being this slice's own test after the census in
  the same process [C].
- **A limit found that way [C]:** the mod's addon loader scans every assembly of the process; a missing reference in any of them (the census loads every
  corpus DLL, among them add-ons whose dependency is absent) aborts its settings load, and its menu addon throws again. A game process holds one mod
  context with held-back DLLs left out, so this does not occur there; the test checks the zero-exception bar only when no other mod context is loaded.
- Tests and builds: see the task doc's verification.

## Not done
- Option (a) (above). The settings, flight data, stability derivative and editor analysis windows. Harness pictures.
- The mod's `SaveUpgradePipeline` lookup logs "Could not find SaveUpgradePipeline" (an error line, no exception).
- Shader bundle: 5 of its shaders are not found in its bundle by name (error lines).
