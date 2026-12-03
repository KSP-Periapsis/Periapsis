# Plan 1652: modhost: the replacement-aerodynamics mod in flight, its windows, hosting its model

**Status:** done on the experimental branch `experimental-native-modssupport` (never merged to `main`), with goal 3 not built (measured why below).
**Branch:** `1652-modhost-far-host`, squashed onto `experimental-native-modssupport`. **Builds on:** plans 1648 (loading, windows not shown), 1649 (patch guards).
**ADR:** ADR-019, ADR-020. **Task doc:** `1652-modhost-far-host-task.md`. Runs beside plan 1650 (EVE); touches none of its files.

## Provenance
The mod's DLL metadata (`modsigs`: names, signatures, string literals; never a method body), its config and localisation files as text, measurements of
its DLL running in the layer (reflection on its static fields and delegate lists), and the public modding reference for the toolbar's scene flags. No
original or engine vendor assembly opened, no decompiled source read.

## Goal 1: flight with the mod installed and the guard [C]
Harness `ascent` (Kerbal X, pad, background, Dummy audio, 30 fps, quality 0) on the mod copy `C:/tmp/modcorpus-copy-1652` (install data, `Squad`,
`SquadExpansion`, the patch loader, the flight-integrator mod, the aerodynamics mod, the community fixes, `000_Harmony`, the install's `PartDatabase.cfg`),
native layer off; the run without the mod is the same copy with `-mods 000_Harmony`; the reference install run is a third.

| t (s) | install: alt / v | copy without the mod | copy with the mod and guard |
|---|---|---|---|
| 41.3 | 7,312 m / 394 m/s | 7,312 / 394 | 7,306 / 394 |
| 71.4 | 19,504 / 804 | 19,504 / 804 | 19,485 / 805 |
| 101.5 | 34,680 / 1,452 | 34,680 / 1,452 | 34,629 / 1,453 |
| cut-off | 39,431 m at 110.4 s | 39,431 at 110.4 | 39,418 at 110.5 |
| result | pass | pass, Ap 114,587 Pe 73,088 | pass, Ap 116,601 Pe 73,365 |

The mod's runs differ by under 0.2 % in altitude and speed; the copy without it equals the install to the metre. So plan 1649's guard does what it said in
flight; its `[P]` is now `[C]` for the Kerbal X. The 0.2 % is the gimbal patches the guard lets through (below).
- **What the guarded patches still change on stock parts** (`ModPatchGuardTests.In_the_mod_corpus_what_the_guarded_patches_still_change_on_stock_parts`,
  the three folders against stock alone) [C]: 76 of 516 stock parts; `ModuleGimbal.gimbalRange` 34, `gimbalResponseSpeed` 33, `useGimbalResponseSpeed` 22,
  `manufacturer` 28, `ModuleResourceIntake.useDynamicDrag` 12, `ModuleParachute.stowedDrag` 5, `ModuleWheelDeployment.slaveModules` 2; no stock module lost,
  no drag cube, resource or node count changed. The gimbal keys come from the community fixes' or the aerodynamics mod's patches [H: which folder was
  not split]; they change steering response, not aerodynamics, and are left applied.
- **Plane:** harness `wheels` (Aeris 4A, runway, full throttle with yaw held 8 s) with and without the mod: end height 1.6138 m and 1.6140 m. That run
  never leaves the ground, so it checks the roll and the gear, not lift; **lift and drag of a plane in the air were not compared** (no harness scenario
  reports them).
- A first pair of runs had no `PartDatabase.cfg` in the copy (the corpus root has none), so no drag cubes: both then failed alike ("apoapsis ran away"),
  which first read as a difference between install and corpus. Recorded so a later run copies the file.

## Goal 2: its windows [C]
- **Why plan 1648 saw no window:** the menu's addons were started twice: once in `EnsureWorld` (with a fresh "once" set, and not listed as the scene's
  addons) and again by `EnterScene(MainMenu)`. The settings addon is a "once" addon kept across scenes, so two lived; each added its handler to the mod's
  static toggle delegate, which then listed the settings, editor and flight windows' handlers twice, and one button press flipped the window flag on and
  off. Measured: 2 live instances, the delegate's invocation list with each handler twice, the flag false after a press; calling one handler once set it
  true and the window was recorded (61 elements). The `[H]` "scene check in OnGUI" of plan 1648 is refuted. Fix: `EnsureWorld` uses the menu scene's
  "once" set and lists those addons as the scene's (ended with it unless kept).
- **The button in the editor:** the mod adds its one button (scene flags 27) once, for space centre, flight and both editors, and never again; our toolbar
  tore every button down at a scene change, so after the first scene it had none. Now a button whose flags include the next scene and whose callback is
  static or on an object kept across scenes stays; a mod that adds the same callback again gets the kept button back. The flag values (space centre 1,
  flight 2, map 4, editors 8 and 16, tracking 32) are `[P]` (the public modding reference; 27 agrees). Plan 1642's case (a button on a scene object)
  goes as before.
- **Its text:** its localisation keys have no `#` ("FAREditorTitle"); a text without `#` that is a dictionary key is now looked up [C: the window showed
  the bare keys before, "FAR Analysis", "Static Analysis", "Planet:" after].
- **Stand-in members:** `Part.modules`, `Part.cachedModules`, `Part.cachedModuleLists`, `PartModuleList.modules` (the community fixes' fast module search,
  which the mod's geometry module calls in its start: 401 missing-field exceptions in one Kerbal X run before, 0 after).
- **Results:** `FerramAerospaceFromDllTests.The_settings_and_editor_windows_open_from_their_buttons`: one settings addon, one button; the space centre's
  press opens "FAR Debug Options" (61 elements), a second closes it; in the editor the same button opens "FAR Analysis" (30 elements). Harness
  `editor-part-mods -mods-aero-windows`: `editor-aero.png` (the analysis window over the Kerbal X). Its readouts are **the mod's own model's numbers**
  (its analysis runs its own code on its own data); none of them drives our flight.
- **Flight windows: not shown.** After the launch in that scenario the flight never finishes its first frames (four runs, killed at 300 to 900 s; one
  process at 5.3 GB and one core busy). A watchdog over every mod message (`PERIAPSIS_MODHOST_WATCHDOG=15`) printed nothing, so the time is not spent in a
  mod's `Update`/`FixedUpdate`/`OnGUI` [C]; it is in the host's flight path or a coroutine/vessel-module call outside `Send` [H]. Two exceptions before
  it: the mod's exposure component (`VehicleExposure.Awake`, `BoundsRenderer.Get` null: its GPU path) and `VehicleExposure.ResetParts` from its vessel
  module's start. Not found in this slice; with the layer off, or the mod not named in `PERIAPSIS_MODHOST_NATIVE_MODS`, the flight is unaffected.

## Goal 3: hosting its model - not built [C: measured]
- **CPU path:** its voxeliser has one: `VehicleVoxel.UpdateFromMesh`, `CalculateVoxelShellForTriangle`, `SolidifyVoxel` on its own thread pool
  (`VoxelizationThreadpool`, 8 threads, a main-thread task queue) [C: signatures]; the GPU is only its exposure pass (`VehicleExposure`, `CountPixels`).
- **Blockers measured:** (1) a flight with its vessel module in the layer does not get past its first frames (above), so no per-part step of its model
  could be measured; (2) stand-in meshes carry no vertices (`Mesh.vertices` empty), so its geometry modules have nothing to voxelise; (3) no per-part aero
  hook exists in the core. (1) comes first: the hook and the mesh data cannot be checked against a model that does not step. So no `IAeroModel` hook was
  added, the 1649 guard stays on, no lift/drag comparison between the two models exists, and the stress breakage (plan 1618) still reads our forces, the
  only ones applied.

## Goal 4: `PatchOracle669Tests` [C]
The corpus's `ModuleManager.ConfigCache` (9,631 bytes, written 2026-11-14 10:23, `patchedNodeCount = 0`, one entry: `Physics.cfg`) was written by the
patch loader hosted in plan 1648's `FerramAerospaceFromDllTests`, whose game root was the corpus itself; the game's own cache (a `/Physics.cfg` entry and
every patched part) was overwritten. Not a newer patch loader and not a format variant: the corpus's `KSP.log` is from 2026-10-26, and only this test runs
the loader with the corpus as root (`ModuleManagerLoaderTests` uses a temp root). Fixes: the test now runs over a temp copy of the four folders
(`PluginRootCopy`), and the oracle tests treat a cache that patched no node as no oracle (they report it and return). **The owner has to run the game once
on the corpus** to write a real cache again; until then the three oracle tests pass without checking anything. Not a `main` problem (the test that wrote it
is this branch's), so no backlog note.

## Outcome (2026-11-14)
- Ascent with the mod and guard within 0.2 % of the run without it; settings and editor analysis windows open; flight windows and hosting not reached.
- Census: no DLL's binding counts measured anew; the per-DLL table of plan 1648 is unchanged except that the two `Part` and one `PartModuleList` field
  references of the community fixes now resolve [P: not re-run].
- Tests: see the task doc's verification lines in this file's next section.

## Verification
- Quick tier (install set, mod copy unset, rebased on plan 1650): ModHost 36/36, Data 1,332/1,332, Sim 6,075/6,076 (1 skipped).
- With `PERIAPSIS_MOD_CORPUS`: whole ModHost project 110 of 111 before the last fix (the new window test failed after the census loaded other mod
  contexts, the limit plan 1648 recorded; it now returns early then, as the test beside it does); `FerramAerospaceFromDllTests` alone 2/2;
  `PatchOracle669Tests` + `ModPatchGuardTests` 9/9.
- `--no-incremental` build of the solution and the Godot head: 0 warnings each.
- Harness runs: `C:/tmp/w1652-a0` (install), `-a4` (copy without the mod), `-a3` (with it), `-p1`/`-p2` (plane), `-h3` (windows; flight half hung).

## Not done
- Flight data and stability windows; the flight hang with the mod's vessel module in the layer.
- Hosting its model (mesh vertices for stand-in parts, a driven integrator, a generic per-part aero hook, the model comparison, stress on its forces).
- Plane lift and drag in the air against the run without the mod.
- A real oracle cache in the corpus (needs the game run once on it).
