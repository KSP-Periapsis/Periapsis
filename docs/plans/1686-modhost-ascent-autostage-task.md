# 1686 task: modhost, the autopilot mod's ascent, autostage and stage statistics

Plan: `1686-modhost-ascent-autostage.md`. Branch `1686-modhost-ascent-autostage` from `origin/experimental-native-modssupport`, squashed onto it.

## Blocks
- [x] Whole vessels for a mod that flies them (`NativeModLoader.FliesVessels`, `CreatePart`); companions `LaunchClamp`, `ModuleParachute`.
- [x] `onStageActivate` on a fired stage; `onVesselWasModified` when a vessel's stand-in parts change.
- [x] Body spin (`NativeWorld.SpinInWorld`), `getRFrmVel` on a world point, a landed vessel's ground velocity.
- [x] `ExternalVesselState.CurrentStage` in the original's numbering (ours + 1); a mod's stage call moves the stand-in's stage at once, one at a time.
- [x] `ModuleDecouplerBase.ExplosiveNode` fallback; crossfeed sets from the tree (`Vessel.PeriapsisRebuildCrossfeed`); `prefabMass`.
- [x] `PartStates` values from the mod's IL (IDLE 0, ACTIVE 1, DEACTIVATED 2).
- [x] `Orbit.meanMotion`, `ObTAtEpoch`, `orbitalEnergy`; `UpdateFromStateVectors` through the host map.
- [x] RCS fallback propellant id.
- [x] Starved engines (`ExternalVesselState.StarvedParts`, session's `_starvedEnginePartIds`) read as flamed out.
- [x] Harness: samples every 2 s for 20 s then 10 s, stops when the flight's clock stops; dumps of the mod's stage statistics against our stage stack,
  its vessel parts, ascent and vessel state, and a log of each stage request with its caller (`DumpActiveVesselParts`, `DumpModuleItemList`,
  `DumpModuleField`, `StageRequestLog`); the delta-v window is opened so its stage simulation runs.
- [ ] Circularisation, landing guidance (plan Not done).

## Runs (harness `editor-part-mods -mods-parts 0 -mods-flight-computers 1 -mods-autopilot ascent`; install copy under `C:\tmp` with the autopilot, flight
engineer, alarm clock and helpers; `--max-fps 30`, `--audio-driver Dummy`, `PERIAPSIS_QUALITY=0`, temp saves/settings)
- Baseline (branch start): apoapsis 11.1 km, crashed; 0 stage requests; 195 `Math.Sign(NaN)`.
- Whole vessels + stage event: the autopilot staged everything at lift-off (no engines had been visible before; then the off-by-one stage).
- Body spin: the ascent followed its path; apoapsis 80,052 m with only the first booster pair dropped by its autostage (staging controller threw 10,580
  `NullReferenceException` on the decoupler node; circularisation node NaN, 3,872).
- Stage numbering, one stage per call, `PartStates`, crossfeed: autostage dropped every stage in turn (each engine read as deactivated) until the enum fix.
- **Final run:** three stage requests, all from its staging controller, each one stage (outer, middle, inner booster pairs at t+13, +29, +48 s); its ascent
  cut the engines at **apoapsis 80,010 m** (periapsis -354 km), then it coasted to apoapsis but did not circularise: its attitude error stayed at 155
  degrees and the body rates constant through the coast [H: on rails warp, which turns nothing; its node executor waits for alignment], and the craft fell
  back. Mod exceptions: 195, all the pre-lift-off `Math.Sign(NaN)` (no `BuildModuleRCS`, staging, node or orbit exceptions). Its vacuum stage statistics
  after the fixes give per-stage Δv/TWR from real stages (four stages with thrust; masses from config dry mass).
- Tests: `ModAutopilotTests` 7/7 (new: stage announced and stand-in stage held until ours catches up, landed ground velocity, crossfeed sets),
  `StandInOrbitTests` (mean motion), ModHost project 49 passed (89 corpus tests skipped without `PERIAPSIS_MOD_CORPUS`). Quick tier (install set): Data 1,349/1,349, ModHost 47/47, Sim
  6,138/6,139 (1 skipped). Builds: `Periapsis.sln` (`--no-incremental`) and `godot/` 0 warnings.
