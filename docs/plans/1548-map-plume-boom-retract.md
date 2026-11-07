# 1548: a modded magnetometer boom can be retracted; the flame after closing the map, measured

## Problem

Owner, 2026-11-07, two reports:

1. Stop a burn with the map open and close it: the engine flame is drawn for about half a second. Suspected cause (`[H]`): plan 1487 poses the craft behind the open map five times a second, so the plume nodes keep their last burning state.
2. DMagic's magnetometer boom (`dmmagBoom`, `DMModuleScienceAnimate`) deploys with its experiment but the part window and the action groups offer no way to retract it.

## Diagnosis

### 1. Plume after the map closes: not the plume nodes (measured)

`-harness map-plume` (`MapPlumeCheck`, Kerbal X on the pad, four cycles: map opens, throttle cut 0.2 s later, map closes 0.07 s after the cut, relight 0.63 s later; low quality, 30 fps cap):

| Frames | Count |
|---|---|
| behind the open map after the cut | 16 |
| of them still showing a plume tube (the 1487 gap, the case is exercised) | 10 |
| after the map closed (before the relight) | 68 |
| of them with a plume tube shown | 0 |
| of them with an engine running in the snapshot | 0 |

`Boot.PoseNodes` poses the craft on every frame the map is not active (plan 1487's own rule), and the plume is drawn from the snapshot's engine state in that pose, so the first frame after the close already has no flame. The hypothesis is refuted for the nodes; nothing in the pose path was changed. What remains is not a node: the picture-level change when the map closes (FSR 2.2 returns, plan 473, with a history of the last flight frame) is the one unmeasured candidate; it is recorded in `known-bugs.md` as blocked until a run with FSR 2.2 can be read in pixels.

### 2. The boom's retract: the part had no toggle

The part's stock equivalent is a `ModuleScienceExperiment` plus a `ModuleAnimateGeneric` with the boom's clip (plan 1476). `AnimateGenericDeploy.IsToggleable` offers the button only for a part with `A` and `B` drag cubes; a mod part has none, so the experiment opened the boom (plan 412) and nothing closed it. The mod's published code (`DMModuleScienceAnimate`, read as text 2026-11-07): `showStartEvent = true`, `showEndEvent = true`, `showToggleEvent = false` by default; the deploy, retract and toggle events and actions exist; the retract event returns at once when `oneWayAnimation` is set, and is hidden for `oneShot`; `keepDeployedMode` only decides an automatic retract after the experiment or its reset. The boom's config sets `showStartEvent = false`, `showEndEvent = false`, `showToggleEvent = true`, `endEventGUIName = Retract Magnetometer`, `startEventGUIName = Deploy Magnetometer`, `toggleEventGUIName = Toggle Magnetometer`, `keepDeployedMode = 2`.

## Change

- `DMagicScienceModuleDefinition.StockEquivalents` writes `periapsisManualToggle = true` into the animate block when the mod's rule offers a retract (not `oneWayAnimation`, not `oneShot`, and `showEndEvent` (default true) or `showToggleEvent` (default false) on), and the module's `toggleEventGUIName` as `actionGUIName`.
- `AnimateGenericDeploy.IsToggleable` accepts that key in place of the cube pair (`IsManualToggle`). The part window's one button then reads `Retract Magnetometer` while the boom is out and `Deploy Magnetometer` while it is in (plan 477's labels, from `endEventGUIName` and `startEventGUIName`); the action group lists `Toggle Magnetometer`. No new strings, so nothing to translate.
- The animation timing keys stay unread (`[H]`, as plan 1476 recorded).

## Outcome

`DMagicScienceTests`: `An_animate_module_that_shows_a_toggle_or_end_event_can_be_retracted_by_hand` (the key rule for the boom's config, the mod's defaults, `oneWayAnimation`, `oneShot`, `showEndEvent = false`) and `Install_the_magnetometer_boom_can_be_retracted_after_it_deployed` (modded copy: the experiment deploys the boom, the button reads `Retract Magnetometer`, the toggle retracts it, the button reads `Deploy Magnetometer`). With `PERIAPSIS_KSP_INSTALL` and `PERIAPSIS_MOD_CORPUS` set: 8 of 8 DMagic tests passed, 38 of 38 animate-generic, bay, grapple, registry and experiment-animation tests; the quick tier 1302 (Data) and 5802 (Sim) passed. `godot/` builds with 0 warnings. `-harness map-plume` is kept as the regression check for item 1.
