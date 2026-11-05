# Plan 1496: fuel duct and strut place as static parts with a part-replacement mod

**Status:** done. **Branch:** 1496-modded-fuel-duct.

## Problem
With the ReStock mod loaded the fuel duct (and strut) could not be given a second end in the editor. The stock duct works.

## Cause
ReStock's patches delete the stock `CModuleLinkedMesh` from `fuelLine` and `strutConnector` and add `ModuleRestockLinkedMesh` instead (same keys for the line, anchor and cap transform names, new transform names `line`, `pipe_target_anchor`, ...). Compound-part recognition (`LinkedMeshData.HasLinkedMesh`/`TryParse`, `PartStagingEligibility.IsCompoundPart`) matched only the stock module name, so the patched part was not compound: no two-ended placement, no line pose, no link read from the craft. The transform names were never the problem (they come from the module's own keys); plans 1472 and 1484 did not touch this.

## Change
- `LinkedMeshData.IsLinkedMeshModule` accepts both module names; `TryParse` and `PartStagingEligibility` use it.
- Part tile tooltip (`VesselEditor.PartCostLine`): the entry cost is listed only while the part is locked in R&D.

## Tests
`ModdedCompoundPartTests` (stock and patched definition). `-harness funds` check updated for the tooltip. Owner tests the placement in the game (no harness photos, owner's call).

## Outcome
See the commit.

## Outcome
Fixed as above; quick tier green, 0 new warnings; placement not photographed (owner tests in game).
