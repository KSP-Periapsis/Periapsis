# Task 1559: a stowed magnetometer boom draws no electric charge

Plan: `1559-magnetometer-ec-drain.md`.

## Done

- [x] Find the draw: SCANsat ore scanner patched onto `dmmagBoom` (0.5 EC/s, never gated by the boom); `DMMagBoomModule` (0.05) had no behaviour.
- [x] Core: `FollowsPartAnimation`, `DrivesPartAnimation`, `ModuleBehaviourRegistry.DeployGatedModules`.
- [x] Session: gate the module step, the scan driver, the part window's module list and `InvokeModuleAction`.
- [x] DMagic: `DMagicMagBoomModuleDefinition`, drive flag on the animate module; SCANsat scanner follows.
- [x] Test on the modded copy (`PERIAPSIS_KSP_INSTALL`, `PERIAPSIS_MOD_CORPUS`): EC 0 stowed, 0.55 deployed and running, 0.05 after Stop scan, 0 after retract.
- [x] `docs/42-modding-surface.md` row.

## Check

`dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"` plus `--filter FullyQualifiedName~DMagicScienceTests` with the two environment variables set.
