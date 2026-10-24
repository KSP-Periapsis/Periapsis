# 628-collider-attach-tanks.md — only propellant tanks mount parts against their collision mesh

**Status:** DONE (2026-10-24). Godot head, vessel editor.
**Branch:** `628-collider-attach-tanks`
**Fixes:** owner report 2026-10-24: "The collider for tanks was supposed to only be for tanks, placing research items on pod now makes them skewed." Plus a small extra: after the re-root tool is used the editor goes back to place mode.

## Problem and cause

Plan 593 took the collision mesh for the surface mount of every part that has one. A pod's collider is a coarse cylinder under a cone, so a science part on a pod lay skewed.

## Solution

- `EditorPartModels.IsTank(definition)`: a part is a propellant tank when it has at least one `RESOURCE`, every resource is a propellant (`LiquidFuel`, `Oxidizer`, `MonoPropellant`, `XenonGas`), and its only `MODULE`s are `ModuleFuelTanks`, `ModulePartVariants`, `ModuleCargoPart`, `ModuleInventoryPart`. Pods (command module, battery), engines and solid boosters (`SolidFuel`, engine module), science parts and bays fail it.
- `EditorPlacementController.EvaluateSurface` looks for collision meshes only when the part under the cursor is a tank; every other part, wings and pods included, attaches against the drawn mesh as before plan 593.
- `VesselEditor.ReRootOn` ends with `_toolStrip.Choose(EditorHangarTool.Place)` after a successful re-root.

## Outcome

`-harness editor-fixes` (`EditorCheck.Collider.cs`, `AddPodMountScript`): a `sensorThermometer` on `mk1pod_v2`, `landerCabinSmall`, `mk2LanderCabin_v2` and `mk1-3pod`, a `GooExperiment` on `mk1-3pod` and `science_module` on `mk1pod_v2` mount on the surface, the mount point on the drawn surface (within 5 mm) and the normal equal to the drawn normal after the rule's own squaring to the axis (dot above 0.9999; before, the mount normal and the drawn one differed on the cone). The tank-top check of plan 593 still gives a flat mount. `editor-tools`: after re-rooting the tool is Place (a check added; the following click on the root re-selects the Re-root tool first). Screenshot: `<scratchpad>/o628c/editor-pod-sensor-628.png`.

## File changes

| File | Change |
|---|---|
| `godot/Scripts/Editor/EditorPartModels.cs` | `IsTank` |
| `godot/Scripts/Editor/EditorPlacementController.cs` | colliders only for tanks |
| `godot/Scripts/Editor/VesselEditor.cs` | re-root returns to the Place tool |
| `godot/Scripts/Editor/EditorCheck.Collider.cs`, `EditorCheck.Fixes.cs`, `EditorCheck.Tools.cs` | the checks above |
