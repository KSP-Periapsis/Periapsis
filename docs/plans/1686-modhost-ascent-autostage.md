# 1686: modhost, the autopilot mod's ascent, autostage and stage statistics

Branch `1686-modhost-ascent-autostage` from `origin/experimental-native-modssupport` (ADR-020, experimental branch only), squashed onto it.
Task doc: `1686-modhost-ascent-autostage-task.md`. Follows plan 1683 ("Not done"). Plan 1685 (SCANsat) ran in parallel; no SCANsat code touched.

## Goal
1. The autopilot mod's ascent guidance takes the Kerbal X to an 80 km orbit in `-mods-autopilot ascent`; then its landing guidance on the moon if time allows.
2. Find why the ascent turned flat early (apoapsis 16 km), why its autostage never asked for a stage, the `NullReferenceException` in `BuildModuleRCS`, and
   the attitude controller's `Math.Sign(NaN)`.

## Sources
The autopilot mod's published source (tag `2.15.4.0`, the installed version: staging controller, stage simulation builder, classic ascent, orbit
extensions), its DLL's metadata and IL constants (one enum's values, read from the compiled comparisons), the harness's dumps of its modules. No decompiled
game source.

## Findings and fixes
- **The vessel had one part [C].** A stand-in vessel held only the parts with a DLL module (the pod), so the mod saw no engines, tanks or decouplers: no stage
  statistics, and its autostage fired every stage in a row once it could. A loaded DLL that references the vessel's control chain (`OnFlyByWire`,
  `OnAutopilotUpdate`, read from its metadata: `NativeModLoader.FliesVessels`) now gets every part of a loaded vessel (stock modules as companions, a tank
  with none). Companions gain `LaunchClamp` and `ModuleParachute`.
- **Its autostage waited for an event [C, its source].** It does nothing on the pad until `onStageActivate`; a stage that fires now announces it.
- **The ascent turned flat at once [C].** Its surface velocity is the orbital velocity less `mainBody.getRFrmVel(CoM)`, and the body's spin was zero: the
  ground's 175 m/s read as airspeed, above its turn-start speed (99 m/s), so the gravity turn started on the pad and its turn ended at the turn-start
  altitude it had reached (pitch 1.4 degrees at 400 m). Bodies now spin (`NativeWorld.SpinInWorld`, the world map's determinant applied to the axial
  vector), `getRFrmVel` takes a world point, and a landed vessel's orbital velocity is the ground's.
- **The stage numbering was one off [C].** The original's `currentStage` is the stage last fired (one above the first before launch); the session's is the
  next to fire. The autopilot took the engines' stage as fired. `ExternalVesselState.CurrentStage` is now ours plus one.
- **A request was seen a step late [C].** Its call now moves the stand-in's stage at once and announces it, as the original's does; one stage at a time
  until ours catches up (it fired two to four stages per call before, judging the next stage by parts still on the stand-in).
- **Decouplers [C].** `ExplosiveNode` was null (our tree names nodes after the linked part): the staging controller threw on every decoupler (10,580 a run).
  A config id not found is the node towards the parent [H: same subtree either way]. Vessels whose parts came or went fire `onVesselWasModified` (it keeps
  engine and decoupler lists).
- **Crossfeed [P].** The whole vessel was one crossfeed set, so its stage simulation burned every tank in the first stage. Sets are now built from the tree
  (`Vessel.PeriapsisRebuildCrossfeed`): parent and child share one when both allow crossfeed; a fuel line's target reaches its source's set, not the other way.
- **Part states [C].** `PartStates` values were guessed (`ACTIVE = 2`); the mod's compiled comparisons give IDLE 0, ACTIVE 1, DEACTIVATED 2. Every staged
  engine read as deactivated and the autostage dropped it.
- **Circularisation node NaN [C].** `Orbit.meanMotion` and `ObTAtEpoch` were never set; its apoapsis time divided by zero. They (and `orbitalEnergy`) follow
  the elements; `UpdateFromStateVectors` maps world vectors through the host's map when one is set.
- **`BuildModuleRCS` [P].** An RCS stand-in with no PROPELLANT node had a propellant with id 0 (no density found); it now has its id. Its stage
  simulation ran in the later runs without that exception. Dry mass (`prefabMass`) is the config mass (it was 0).
- **`Math.Sign(NaN)` [C where, H why].** Only on the pad before lift-off (about 195 a run): its `OmegaTarget` and `_desired` are NaN while it awaits lift-off.

## Outcome (2026-11-15)
The ascent flies its path and its autostage stages through ours, one stage at a time: apoapsis 80,010 m (from 11.1 km at the branch start), 3 stage
requests, 195 mod exceptions (all the pre-lift-off `Math.Sign(NaN)`). No orbit: circularisation did not burn (Not done). Details: the task doc's Runs.

## Not done
- **Circularisation.** The last run's ascent reached an 80,010 m apoapsis with its autostage dropping the three booster pairs one at a time, then coasted
  without turning (attitude error 155 degrees, rates frozen [H: rails warp]) and fell back. Next: whether its warp helper puts us on rails before the node
  executor aligns, and the core stage's drop (our starved-engine set is built only on a powered step).
- Landing guidance: not tried (no orbit).
- The pre-lift-off `Math.Sign(NaN)` (cause not found; harmless once it flies).
- Roll sign: its ascent holds roll near zero; not measured separately.
