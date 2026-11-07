# Plan 1559: a stowed magnetometer boom draws no electric charge

**Branch:** `1559-magnetometer-ec-drain`. Task doc: `1559-magnetometer-ec-drain-task.md`. Owner report 2026-11-07: an electric-charge drain traced to the DMagic magnetometer boom (`dmmagBoom`) from launch; it stopped when the owner clicked stop.

## Problem

Measured on the modded copy (a pod with the boom on the pad, boom stowed): 0.50 EC/s. Two sources, neither tied to the boom's deploy state:

- The mod's own patch (`DMagicSCANsatScanner.cfg`) adds SCANsat's `ModuleSCANresourceScanner` (ore scan, `RESOURCE ElectricCharge rate = 0.5`) to the boom. Plan 1402's scanner draws its rate whenever it is not stopped, so it ran from launch; the "stop" the owner clicked was its `Stop scan`. (The owner read 0.05; that number is the boom module's.)
- `DMMagBoomModule` (`runMagnetometer = True`, `RESOURCE ElectricCharge rate = 0.05`) was registered as "no behaviour here", so it drew nothing. It must draw 0.05 when deployed.

## Source of the rule (the mod's published code, read as text 2026-11-07, no binary)

- `DMMagBoomModule.FixedUpdate` requests its input resources only when the module is deployed (`primaryModule.IsDeployed`, the boom's `DMModuleScienceAnimate`) and `runMagnetometer` is true; `runMagnetometer` defaults to false in the code and the part file sets it. The module has no start or stop event of its own.
- `DMModuleScienceAnimate.retractEvent` calls `disableIAnimators` (every `IAnimatedModule` of the part, in flight) and `deployEvent` calls `enableIAnimators`; `OnStart` does the same from the saved `IsDeployed` (false by default, so a boom starts stowed). **[H]** that SCANsat's scanner is such an animated module (the code of the SCANsat side was not read); the owner's recollection is the same: the scanner cannot be started unless the boom is out.

## Change

- Core: `ModuleBehaviourDefinition.FollowsPartAnimation` and `DrivesPartAnimation(module)` (both false by default); `ModuleBehaviourRegistry.DeployGatedModules(part)` names the part's modules that follow, when the part also has a module that drives (read once per definition).
- Session: a gated module of a stowed part (deploy phase not Extending/Extended) is not stepped (no EC), is left out of the scan driver's active scanners (no coverage), has no readout or Start/Stop actions in the part window, and refuses `InvokeModuleAction`. Retracting therefore stops it; deploying lets it run (its own Stopped switch keeps its value). **[H]** the original re-enables on deploy even after a manual stop; here a manual Stop survives a retract.
- DMagic mod: `DMModuleScienceAnimate` and its subclasses drive when they name a clip; new `DMagicMagBoomModuleDefinition` (replaces the readout-only registration) draws the module's EC `RESOURCE` rate while deployed and `runMagnetometer` is true. SCANsat's scanner modules (`SCANsat`, `ModuleSCANresourceScanner`) follow.
- `docs/42-modding-surface.md` row of `DMMagBoomModule` updated.

## Outcome

`DMagicScienceTests.Install_the_magnetometer_boom_draws_charge_only_while_deployed` (modded copy): stowed draw 0.001 EC/s (the pod's own) with no scanner action offered; deployed 0.55 above that (0.5 + 0.05); after Stop scan 0.05; after retract 0. The boom on the pad before this plan: 0.50 stowed.
