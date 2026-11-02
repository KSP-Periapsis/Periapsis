# Plan 1397: module behaviours in the part window and action groups; the curved panel's transform fan

**Branch:** `1397-module-behaviour-ui`
**Builds on:** plan 1395 (module-behaviour layer, "Open" items 1 to 3), plan 1387 (F4, F6).
**Provenance:** the panel rule is **[P]**, from the mod's published MIT source read as text on 2026-11-02 (owner permission): https://github.com/post-kerbin-mining-corporation/NearFutureSolar/blob/master/Source/ModuleCurvedSolarPanel.cs. It finds the panel transforms with `part.FindModelTransforms(PanelTransformName)`, takes for each the angle between the transform's **forward** (local +Z) and the direction to the sun, and adds `clamp01(cos) * TotalEnergyRate / count`, then scales by the inverse-square distance. No binary was opened.

## 1. What was done

1. **Part window.** Every registered behaviour's `Fields` are info rows ("Stored charge: 32000 / 32000") in the part window's Status block (`PartWindowModel`), and its `Actions` are buttons: `GetAvailableActions` adds `Module:<module>:<action>` rows (`ActionModulePrefix`), `ExecuteAction` routes them to `InvokeModuleAction` (controlled vessel only, as every command). Generic: no module name appears in the head or the window code.
2. **Action groups.** `ActionCatalogue.Build` gives a registered module with a stepped behaviour one `CatalogueAction` per behaviour action (`PartActionKind.ModuleBehaviour`, key = module, ordinal, action id, default group none or the module's `defaultActionGroup`). `ActionIdsFor` maps it to the part-window id, so the editor's assignment, the craft writer and a group press all use the existing paths.
3. **Curved panel fan.** `Data/Parts/CurvedSolarPanelFan` reads the part's `.mu` (`ModelExtractCache`, `LadderData.ModelPathOf`), collects every object named `PanelTransformName`, and carries local +Z through the chain of rotations from the model root: forwards in the model frame (`SolarPanelEntry.PanelForwards`). `EcPoolSnapshot.Build` maps them to the body frame by the fixed-panel rule (mirrored, as `NormalBodyFrame` is) and `ElectricalSystem.StepPool` gives the mean over them of the clamped sun cosine. Followed through `WithPartPoses` and through B9 subtypes (`SolarFor`). The session fills the fans when `PERIAPSIS_KSP_INSTALL` names the install (as RCS directions are).
4. **Harness.** `PERIAPSIS_PARTWINDOW_PART=<part name>` with `-harness partwindow -craft <craft>` opens one part's window, checks its rows and buttons against the model and writes `partwindow-module.png`.

## 2. Numbers (modded copy `ksp-nf`)

| Check | Result |
|---|---|
| curved panels with a fan | 4 of 4, 3 transforms each |
| deploying 25, rate 10, sun along the 6 body axes (+X, -X, +Y, -Y, +Z, -Z) | 0.884, 0.964, 0.000, 0.000, 0.000, **9.742** (face-on 9.742, edge-on 0.000) |
| deploying 375, rate 75 | 60.355, 0, 0, 0, 17.678, 17.678 |
| static 25, rate 30 / static 375, rate 45 | best side 20.183 / 30.275 (never the full rate: the fan averages three transforms) |
| capacitor window | fields Status, Stored charge, Charge rate, Discharge rate; 4 actions (Discharge, Enable, Disable, Toggle recharge); `Module:DischargeCapacitor:Discharge` through `ExecuteAction` drains 3200/s as before; the 4 are catalogued as assignable actions |
| tests | `ModuleBehaviourFlightTests` 5 passed (1 new: the fan; the capacitor test extended with window, catalogue and `ExecuteAction`) |

## 3. Not done (listed)

- **Capacitor discharge-rate slider** (`dischargeActual`, between `DischargeRateMinimumScalar` times the rate and the rate): needs a numeric field control in the module contract (`ModuleField` is text only); the part window has a thrust-slider row only. Config rate is used.
- **Load-time catch-up recharge:** the mod recharges on scene load from the time away; here the rails catch-up path steps behaviours with the same rule, so a recharge-enabled capacitor charges while away; the load-time shortcut itself is not built.
- Heat of a discharge (`DischargeGeneratesHeat`, set by none of the 5 parts), F5 (animation state hook, owner: not here).
- The ordinal of two modules of one name on a part is in the action key but not in the part-window id (the first module of that name takes the action).
