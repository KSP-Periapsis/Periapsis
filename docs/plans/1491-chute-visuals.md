# Plan 1491: parachute visuals (night lighting of the canopy, deploy puffs)

**Owner report (2026-11-05, screenshot: night, ocean, low altitude, a Mk16 chute on a two-pod stack, still opening):**
1. Deploy smoke puffs: one hangs in the middle of the lines where they converge, one beside the pod; both hard-edged half-discs. Expected: both stages emit from the housing, soft and round, trailing and fading in the effect config's lifetime.
2. The striped canopy is fully bright at night while the pod is dark.

Descent speed is not a bug (owner): drag untouched.

**Provenance:** [P]/[H]. Measured in the `chute` harness; no decompiled source.

## Findings

### 2. The canopy was lit, by a flat ambient that never went down

The canopy's dome is a `StandardMaterial3D` (per-pixel shading, alpha scissor, no emission); the shroud lines are the plan 766 ribbon shader, also lit. Neither ignores light. The scene's ambient light, though, was one constant colour (0.30, 0.33, 0.40) at energy 1.0 whatever the sun did (`Boot.cs`; only the sun lamp followed `SunLevel`). A pale or saturated part under that ambient reads as bright at night and a dark-textured one (the pod) as dark. Measured (mean luminance of an 11 x 11 patch of the saved picture over the dome centre, full stage, side view, sun 80 degrees against -30 degrees): canopy day 0.48, night 0.28; pod day 0.19, night 0.083. The night canopy kept 59 % of its daylight value.

**Fix:** the flight scene's ambient energy follows the sun: `AtmosphereRules.AmbientEnergy(sunLevel)` = `NightAmbientShare` (0.18 `[H]`, chosen: dark enough for a pale part, still legible) + 0.82 x sun level; `AtmosphereNodes.Update` writes it only when it moves more than 0.004, and keeps 1.0 while the map view is open. It applies to everything in the flight scene (a body's night side, a craft in a planet's shadow), which is what "dark at night" means; the sky and terrain have their own shaders and are unchanged. After: canopy day 0.42, night 0.11 (stock, same view), the ReStock canopy day 0.26 to 0.30, night 0.075; pod 0.18 day, 0.016 night.

### 1. The puffs: not reproduced, no source found

- The five stock chute configs (`parachuteMk1`, `Mk12-R`, `Mk16-XL`, `Mk2-R`, `Mk25`) carry no `EFFECTS` node, no effect names and no particle model; no `.mu` of theirs holds an emitter (tag 31). The install has no chute effect config, so there is no lifetime, size or colour to cite.
- The head has no deploy effect: `ChuteNodes` poses the canopy and cap only; `ModelEmitterNodes` draws the `MODEL_MULTI_PARTICLE` entries of an engine or RCS block's effects, never a parachute's; `SmokeNodes` burns from engines (and a launch cloud under them).
- Real descents (below) on the stock install and on the owner's modded copy (ReStock chute model: canopy, wire, base and cap meshes, no particle meshes): a census of every emitting `GpuParticles3D` and every `MultiMesh` with instances at the full stage found none, and none of the pictures (8 a run) shows a puff.

So the objects in the screenshot are not produced by any code path this harness reaches. Left open in `known-bugs.md` with what is needed (the craft file and the mods of that flight; or the save).

## Harness

`-harness chute` with `PERIAPSIS_CHUTE_LOOK` (`AnimationCheck.ChuteLook.cs`):

- `=1`: the plain scenario's forced phases, slowly, the air from straight above.
- `=descent`: a real descent. The craft is put `PERIAPSIS_CHUTE_DESCENT=height:speed` (default 3000 m, 100 m/s down) over the ground, the chute is deployed by the part action, and the sim's own phases open it.
- Pictures from the side and from the other horizontal side, 1 s and 5 s after the first frame each stage (semi, full) shows: `chute-<tag>-<semi|full>-<side|behind>-<1|5>s.png`, tag from `PERIAPSIS_CHUTE_TAG`; `PERIAPSIS_CHUTE_SHOT=distance:rise:aimUp` frames them, `-sun-elevation` sets night (-30) or day (80, sun high).
- Each picture records the canopy dome's and the pod's mean luminance (`harness-chute.json` `photos`), the chute part's meshes with their blend and shading (`chutePartMeshes`) and every emitting particle system or visible multimesh at the full stage (`particleSystemsAtFullStage`).

CPU: the ambient write is two comparisons a frame and a write only when the sun level moved; the harness code runs only in the scenario.

## Tests

`AmbientEnergyTests` (full in daylight, the night share with no sun, monotonic, clamped).

## Outcome

See `docs/00-project-plan.md`. Quick tier: 1,240 Data and 5,536 Sim passed (1 skipped), 0 new warnings. Night lighting fixed and measured; the puffs are not reproduced (above).
