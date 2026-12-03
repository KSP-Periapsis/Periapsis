# 1836: ReStock's launch clamp and linked mesh threw at part load

**Status:** on branch `1836-restock-clamp` (based on `1833-texloader-geometry`). Committed, not pushed, not merged.

Closes the three ReStock items that plan 1833 listed as open (section "Open": `Restock.ModuleRestockLaunchClamp.LateUpdate`,
`Restock.ModuleRestockLinkedMesh.OnStart`, `Restock.ModuleRestockLaunchClamp.OnStart`).

## Measured before (the full stacks)

Harness `-harness launch`, native host (`PERIAPSIS_MODHOST_NATIVE=1`), `-mod-log info`, `--max-fps 30 --audio-driver Dummy`, every non-stock
GameData entry of the modtest install (`-install` pointed at it, not copied), loose files included. Run on the branch base.

- `Restock.ModuleRestockLinkedMesh.OnStart`, 8 times: `NullReferenceException` at `NativePartHost.Create` (`NativeWorld.cs`, the module's
  `OnStart` call), from `DescribePart`, from the craft build.
- `Restock.ModuleRestockLaunchClamp.OnStart`, 5 times: the same path.
- `Restock.ModuleRestockLaunchClamp.LateUpdate`, 30 times: in the flight step, from `DemoFreePlaySession.Step`.

## Diagnosis

A probe (temporary, reverted) that printed the module's state at `OnLoad` and `OnStart`:

- **Linked mesh.** `lineObjName` in the config is `line`, and `part.FindModelTransform("line")` finds it. But the stand-in
  `CompoundParts.CModuleLinkedMesh` never assigns its `line` field (`OnStart` was empty), so ReStock's `OnStart` (`line.GetComponentsInChildren`)
  read null. The stand-in member at fault is `line`.
- **Launch clamp.** Every tower name resolves in the model: `obj_yoke`, `obj_stretch`, `obj_girdercap`, `obj_girder`, `obj_ground` all `found=True`.
  ReStock's `OnLoad` finds its own transforms (`towerStretch`, `towerGirder`, `towerAnchor`, `towerPivot`, `towerYoke`) only `if (!HighLogic.LoadedSceneIsGame)`.
  The probe shows why it does not: the prefab's module loads in scene `LOADING` with `LoadedSceneIsGame` still `true` (the host only changed the
  scene and its flight and editor flags), so the prefab's tower fields stayed null, and the flight instance, which copies the prefab's fields,
  copied the nulls. The real game builds prefabs in the loading scene, where `LoadedSceneIsGame` is false.
  The null members are ReStock's fields, not the stand-in's: the stand-in `LaunchClamp` has no tower fields of its own, so no stand-in member could
  be fixed here. The fix is in the host (below).

## Fix

1. `modhost/Stubs/Assembly-CSharp/PartVariants.cs`, `CModuleLinkedMesh`: a `[KSPField] lineObjName` and `OnLoad` sets `line` to the part's model
   transform of that name (empty name or no such object: null, as the stock module would have it).
2. `modhost/Runtime/NativeWorld.cs`, `PrefabOf`: the prefab's modules load with `HighLogic.LoadedSceneIsGame = false` (the loading scene is not a
   game scene), restored in the `finally` with the other scene flags.
3. `modhost/Runtime/SerializedCopy.cs`, `CopyModule`: an engine object of the prefab's hierarchy (a transform or a game object under the prefab's
   root) is copied as the object at the same place under the instance's root, as the engine's instantiate remaps references. Before, the instance's
   copied fields pointed into the prefab (`NativeWorld.Create` now passes `prefab.transform` and `part.transform`). The mapping is by child index
   from the root; an object outside the root keeps its reference.

## Test

`modhost/Tests/ClampAndLinkedMeshStandInTests.cs`:

- `Launch_clamp_tower_is_found_by_the_prefab_load_and_the_flight_instance_keeps_its_own_copy`: a clamp module shaped as ReStock's finds its tower
  in `OnLoad` only without a game scene. Asserts the prefab's load sees `IsGame` false with the tower found, the instance's load sees `IsGame`
  true with the tower non-null, a child of the instance and not of the prefab, and the flight flag is restored.
- `Linked_mesh_stand_in_sets_its_line_from_the_config_name_on_load`: `line` is the model object named by `lineObjName`, a child of the part.

## Measurements

| run | mod exceptions (total, `modExceptions.total`) | ReStock clamp / linked mesh exceptions |
|---|---|---|
| pad launch, before (branch base) | **261** | **43** (LateUpdate 30, LinkedMesh.OnStart 8, LaunchClamp.OnStart 5) |
| pad launch, after (this plan) | **220** | **0** |

The 41 fewer are the 43 ReStock exceptions less 2 new KerbalEngineer `IOException`s (its log writer in the shared app-data log folder, the same
folder other agents' runs write to; not touched by this change). The rest of the top list is identical, line for line.

Editor, `-harness editor-stack` (the Ariane 5, ComSat Lx, Z-MAP and Kerbal X, each with launch clamps, on the same mod set):

| run | clamp / linked mesh exception lines in the log | `editor-stack` checks |
|---|---|---|
| before | 8 | 14 failed, `passed: false` |
| after | 0 | 14 failed, `passed: false` (the same 14 messages) |

The 14 failures are not this plan's: "clamp N has no truss to measure" (9), the drawn fairing's height (3), the stacked-part gap (2) and "the fairing
did not deploy in 40 stage presses" (1), identical before and after. Not traced here.

## Tests

- `dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"` with `PERIAPSIS_KSP_INSTALL` set to the reference install: Data `Passed! 1335`,
  ModHost.Native `Passed! 138` (136 before, plus the two new facts), Sim `Passed! 6188` (1 skipped, the same as before). Three `Passed!` lines,
  none failing, 0 warnings in the build output.
- `dotnet build godot/Periapsis.Godot.csproj`: 0 warnings, 0 errors.

## Open

- The `editor-stack` truss and fairing checks (above): failing before this plan too.
- TweakScale's `IsPartMatchesPrefab` (22) and the other part-load null references (plan 1833, section 2) are unchanged.
- ReStock's `DepthMask.UpdateAllMaterials` (20 + 1) and `ModifyFairingMaterials` ("No fairing module found on part!", 5) appear in the editor run;
  not traced here.
