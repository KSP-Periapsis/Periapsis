# Plan 1774: Procedural Parts, part 3 (the tank's ends, its fuel and mass, the editor resize, pictures)

**Status:** in progress on branch `mod-procparts-3`, from `origin/experimental-native-modssupport` at `0dd6045b` (plan 1772). Owner's request, 2026-11-18.
Continues `1772-mod-procparts-2.md` (its "Not done" list). Steps are squashed and pushed to `experimental-native-modssupport` one at a time.
Texture pixels are not in this plan (plan 1773).

## Problem

The default tank (`proceduralTankLiquid`) builds its shape (plan 1772), but a picture of it on the pad shows a hollow tube with an open top, it holds no
fuel, and its mass is the config's 1 t, not the module's dry mass. The editor resize is not built.

## Step 1: the ends (done)

What the flight draws is the head's copy of the part's model (the `.mu` objects, hidden by name when a module turns them off). The render-object channel
(plan 1765/1770) reads only mesh objects a mod's code made (`GameObject.PeriapsisModMade`, `CreatePrimitive`) under a part. Procedural Parts writes its
sides and ends into the model's own `sides` and `ends` objects (`stretchyTank/sides`, `stretchyTank/ends`): so neither reached the channel, and the head
drew the built `.mu` copy, which has no ends. The plan 1772 note that the channel drew them was wrong (measured: `modMade=False` on both).

Measured with a probe on the pad (install copy `C:\tmp\pp3-install`): the `ends` renderer is enabled, active, with a material, and its mesh is the
mod's `EndsMesh` (56 vertices, 156 indices); `sides` the same with 58 and 168; neither was in the channel.

Fix, generic:

- `Mesh` (stub) counts its data changes (`Revision`): the mod rewrites its mesh in place, so identity alone does not show it.
- `ModelObjectVisibility.RecordBuild` records each model renderer's mesh and revision as built. `MeshReplaced(renderer)` is true when the object's mesh
  is another mesh or the same mesh has new data (a renderer the model build did not make is never replaced).
- The render channel (`NativeModuleProvider.RenderObjects`) reads a replaced model renderer as a mesh object (as it reads a mod's own), and reports the
  part once as changed.
- `ModelObjectVisibility.HiddenNames` names the replaced model objects, so the head hides its built copy (the existing hidden-object channel).

Tests: `ModelMeshReplacedTests` (no install, 4 facts: built mesh not replaced; data rewritten in place replaced; another mesh replaced; a renderer the
build did not make never replaced), and `Procedural_tank_sides_and_ends_are_drawn_as_the_mods_meshes` (install-backed: both carry the mod's mesh, both are
held and replaced, both are hidden).

Numbers: quick tier `dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`: 1313 + 94 + 6186 passed, 0 failed, 1 skipped (Sim).
Install-backed Procedural Parts and the new tests: 8 passed.

## Step 2: fuel and mass (not done; blocked)

What the tank's start does, measured with reflection and the IL's member references (a throwaway probe, not kept):

- The tank's resources are made by `TankContentSwitcher.OnTankTypeChanged`, which runs from `OnStartFinished`. It called `Part.SetResource(ConfigNode)`,
  `Part.RemoveResource(PartResource)` and `UIPartActionWindow.ListItems`, `UIPartActionResourceEditor` and its fields. The first two were missing from the
  stand-in and are now added (`AeroAndWheels.cs`, `PartVariants.cs`); with them the method creates LiquidFuel and Oxidizer at full amount (46.19 and 56.45
  units on a 0.589 m3 tank, measured by calling the method by reflection).
- In the host's start on the pad (flight scene) `OnTankTypeChanged` does not run its resource part, so the tank still holds none in flight. The craft's
  saved RESOURCE nodes are meant to carry the fuel in flight; this is not checked.
- The dry mass the module gives is 0.0641474 t (`TankContentSwitcher.mass`); `PartScale` still returns the part's own 1 t, see below.
- Blocker: `PartScale` (the editor's part) builds the tank in the editor scene (`WithEditorPart`, now with the editor scene and `EditorLogic.fetch`), and
  `TankContentSwitcher.OnStart` still throws a `NullReferenceException` at its line 63 there (the source is not in the install), so the editor-start chain
  does not reach the resource step. The module's `ProceduralPart` fields list has no `diameter`, `length` or `volume` entries (the shape modules carry the
  sizes): the stand-in's field list is built from `KSPField` attributes on the module's own members, and the module's `Fields["volume"]`-style lookups
  return nothing. Not resolved.
- Not committed: the work in progress (the editor scene in `WithEditorPart`, the `SetResource`/`RemoveResource`/`UIPartActionResourceEditor` stand-ins,
  `ExternalPartScale.ResourceAmounts`, a provider amount reader, and a new install test `Default_tank_holds_its_fuel_and_its_dry_mass_is_the_tank_switchers`
  that fails at the fuel assertion) is kept as a patch, not on the branch. It changes behaviour of every editor-started mod part and was not run against the
  other install tests.

## Step 3: the editor resize (not done)

Not started. It needs step 2's resource path (the resize calls `UpdateResourceAmounts` in the editor, which reads `UIPartActionResourceEditor.resourceMax`)
and the shape module's `diameter`/`length` fields (see step 2).

## Step 4: pictures (not done)

Not run. The default tank's pictures on the pad are not taken here: the tank's ends are drawn now (step 1), but no harness run was made.
The Godot editor was not launched.

## Outcome

- Step 1 done and pushed: `ad2f2ac2` on `experimental-native-modssupport` (squashed as `1774: Procedural Parts' sides and ends are drawn as the mod's meshes`).
  Its numbers are in the step 1 section above. The 1772 claim that the render channel drew the tank's sides and ends was wrong, measured here.
- Steps 2 to 4 not done. Their blocker and the work in progress are in step 2. Quick tier on step 1 (before the rebase onto plan 1773's push): 1313 + 94 +
  6186 passed, 0 failed (the Sim line 1 skipped). The rebased branch's targeted modhost tests: 13 passed, 3 skipped (the KPBS corpus is not in the copy).
- Install copy `C:\tmp\pp3-install` used (the reference install with ProceduralParts 2.8.0.0, ROUtils 1.2.0.0, ModuleManager 4.2.3, KSPCommunityFixes
  1.41.1; zip hashes match this plan's table). Removed at the end of the session with the worktree.
