# Plan 1513: ReStock launch clamp, end caps, and clamps outside the limits

**Status:** done. **Branch:** 1513-restock-modules-clamps.

## Problem
1. With ReStock the launch clamp was inert (no hold, no release on staging, no stretch to the ground).
2. The caps of the modded fuel duct and strut point the wrong way.
3. Launch clamps counted as parts, mass and size against the editor and launch limits.

## Cause
1. ReStock deletes `LaunchClamp` from `launchClamp1` and adds `ModuleRestockLaunchClamp` (same keys, plus `trf_towerGirder_name`, `trf_towerYoke_name`). Every clamp check matched the literal `LaunchClamp`.
2. The line is stretched and aimed and the main cap is moved onto the part origin, but the caps were never turned. The stock caps are round; ReStock's are not.

## Replaced modules (ReStock and ReStockPlus patches: `!MODULE`/`-MODULE` replaced by a `ModuleRestock*` module)
| Deleted | Replaced by | Same job in our code |
|---|---|---|
| `LaunchClamp` (launchClamp1) | `ModuleRestockLaunchClamp` | yes, this plan |
| `CModuleLinkedMesh` (fuelLine, strutConnector) | `ModuleRestockLinkedMesh` | yes, plan 1496 |
| `FXModuleAnimateThrottle`, `FXModuleLookAtConstraint`, `FXModuleAnimateRCS`, `ModuleAnimateHeat`, `ModuleAnimateGeneric` (pods, ISRU, science) | `ModuleRestockHeatEffects`, `ModuleRestockConstraints`, `ModuleRestockRCSGlow`, `ModuleRestockISRUAnimation`, `ModuleRestockEnhancedLight`, `ModuleRestockDepthMask`, `ModuleRestockModify*Materials` | visual only: nothing to map |
| `ModuleJettison` (MH engine plates), `ModuleAnimationGroup` (ISRU), `ModulePartVariants` | none or the same name again | nothing to map |

Only the first two replace a gameplay module with a Restock one.

## Change
- `LaunchClampData.IsClampModule`/`HasClamp` accept both names; `TryParse`, `CraftCostRules.IsLaunchClamp`, the craft writer's clamp and stage-action classification and `PartStagingEligibility`'s lists use them.
- `FacilityLimitRules.OfDraft`/`OfCraftText` and the editor status line leave clamps out of the part count and mass; the editor size box already skips clamp pieces (now found for the modded module too). Cost is unchanged.
- `LinkedMeshNodes`: each cap is turned about its own origin by the turn the line took from its rest pose (the caps are authored along the line). Not photographed; the owner checks in game.

## Tests
`LaunchClampLimitsTests` (both module names, limits exclusion, cost stays). Quick tier green (Data 1297, Sim 5729), 0 new warnings.
