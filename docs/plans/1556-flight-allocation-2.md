# Plan 1556: allocation leftovers of the launch as played (path walk, debris step, bodies, other vessels)

**Branch:** `1556-flight-allocation-2`. **Status:** implemented. **Follows:** plan 1538 (its "Not done" list).

## Goal

Owner: performance that keeps fidelity is a go. Plan 1538 left five costs in the flight as played (`-harness launch`, `tools/bench/CPU Test 600 v23_5.craft`,
`PERIAPSIS_LAUNCH_STAGE_EVERY=2`, `PERIAPSIS_QUALITY=0`, `PERIAPSIS_FRAME_PROF=alloc`): `hud.landing-aids`, the debris step (`nb.step-debris`, `db.integrate`,
`aero.sample`), `capture-frame` and `pose-nodes`. Results must be bit-identical.

## 1. Fixes

1. **Landing aids (the 256-sample path walk).** `ForwardOrbitPath.Sample` and `TryBuildPatch` called `PositionsAt` for every sample, which made two dictionaries
   (`BodyPropagator.ComputeAll`) and `SphereOfInfluence.SelectDominant` a third. `BodyPropagator.ComputeAllInto` fills two dictionaries the caller owns
   (the shared `ComputeAll` is unchanged); the walks keep one pair for all their samples. `SelectDominant` finds a body's parent by a loop over the list
   (no `byId` dictionary, no enumerators): same selection, same exceptions.
2. **Debris step.** `VesselAeroSampler.SampleCore` walks the parts by index (the interface enumerator of a part list was an object for every sample, and a 128-part piece made one per
   chunk); `PoweredPhysics` asks "any group with propellant" with a loop (a closure and an enumerator for every step); `ActiveEngines.LiveGroups` gives back the list it was
   handed when every group is live (every step of a burn; it made a list and an enumerator, several times a step); `LiveDebrisEngineIds` keeps its set per live-group list;
   `StepParachutes` walks by index and does not write an unchanged "no chute states" into the vessel record.
3. **Capture.** `SimPresentationAdapter.FindBody` and `CameraLocalSunDirection` loop by index (an enumerator for every vessel, several times).
4. **Pose (godot head).** `BodyNodes.UpdateEclipses` kept a list, a material array and a closure for every body every frame: a kept list for the one-occluder case and for the
   "others" set, no array, no `FindAll` lambda. `OtherVesselNodes.Update` kept its scratch lists and key dictionary, sorts with static comparisons and no `Take`/`OrderBy`/`Where`/`ToList`, and
   keeps the vessel keys (name, first part, count, occurrence) per memoised part list (`ConditionalWeakTable`) instead of three string concatenations per vessel per frame. The module-scalar hook read
   `DemoFreePlaySession.ModuleScalars` twice (each read refreshes the RCS and spin scalars with dictionaries): once.
5. Test: `BodyPropagatorTests.ComputeAllInto_gives_the_same_entries_as_ComputeAll_into_reused_dictionaries` (three times through one pair of dictionaries).

## 2. Not done, with the number

`capture-frame` 287 KiB: 19 of the 48 vessels of a frame rebuild their render parts every frame because the **chute states differ** (measured with a temporary reason probe,
19.3 of 20.2 misses a frame; the rest are deflections and first builds). In this stress run every stage, chutes included, is staged every 2 s, so about 19 pieces have a canopy
opening or open and its `DeployFraction` really changes. A part snapshot is a large struct, so a copy with one changed part costs the same array; only sharing blocks would save it (a design change, not done).
`db.chutes` 38 KiB is the same cause (a new state dictionary per piece with a chute, 39 calls a frame). `db.store-attitude` copies the vessel record per piece per step. The remaining
`aero.sample` 34 KiB (195 calls) is the piece closures of `PhysicsIntegrator.StepWithAttitude`; `others-update` 66 KiB and `vessel-update` 24 KiB are mostly inside `VesselNodes.Update`'s per-part work.

## Outcome

Baseline is a worktree of `origin/main`, branch is this one, one run each after the other (`-harness launch`, 900 frames of 1/30 s, `--max-fps 30`, fresh temp saves and settings).

| Measure (KiB a frame, whole run) | Baseline | Branch |
|---|---|---|
| Allocated | 1863 (1821 on the first run) | **1494** (-20 %) |
| `hud.landing-aids` | 206 (163 on the first run) | **1.4** |
| `nb.step-debris` | 228 | **119** |
| `db.integrate` | 144 | **63** |
| `aero.sample` (195 calls) | 111 | **34** |
| `db.chutes` | 53 | **38** |
| `pose-nodes` | 164 | **123** |
| `pn.bodies` | 50 | **26** |
| `others-update` | 73 | **67** |
| `capture-frame` | 298 | 287 |
| Collections gen0 / gen1 / gen2 in 900 frames | 614 / 162 / 10 | **561 / 140 / 10** |

Physics unchanged: CPU Test 600 launch (stage every 2 s) 2525.2172 m, 111.4847 m/s on both; Kerbal X launch at 30 Hz 3887.1957 m, 264.7869 m/s on the branch.

Tests: quick tier Data 1311 passed, Sim 5815 passed (1 skipped); 502 install-backed tests of the debris, aero, landing, forward-orbit, sphere-of-influence, parachute, engine, powered-physics,
presentation, staging, burn, body-propagator, transfer and manoeuvre classes passed. `godot/` and the solution build with 0 warnings.
