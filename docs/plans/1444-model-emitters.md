# Plan 1444: draw the particle emitters inside modded engine and RCS effect models

**Branch:** `1444-model-emitters`. **Task doc:** `1444-model-emitters-task.md`. **Builds on:** 1389 (the emitter chunk is read), 1387 row F2. **Does not touch:** stock effects (prefab plumes and the RCS cone), the `.mu` reader beyond a field the emitter already had.

## 0. Provenance

`docs/02` section 8.8.4 (bytes of the shipped files, plan 1389). The mapping of emitter fields to GPU particles is our design `[H]`; field meanings are `[P]` as in 8.8.4. Nothing decompiled.

## 1. What was built

- `sim/Presentation/ModelEmitterEffects.cs`: reads an engine's (`powerEffectName`, `runningEffectName`, `spoolEffectName`, per mode) or an RCS block's `MODEL_MULTI_PARTICLE` entries that name a model outside `Squad/` and are not one-shots.
- `sim/Presentation/ParticleEmitterMapping.cs`: emitter fields to particle parameters (size, energy, emission capped, speed, damping, colour animation) and the power curves.
- `godot/Scripts/ModelEmitterNodes.cs`: builds `GPUParticles3D` under the transform an entry names (or the thrust transform), writes a node only when the quantised emission share or speed changed. Hooked into `PlumeNodes` (engines, per mode) and `RcsPuffNodes` (per thruster).
- `PERIAPSIS_MODEL_EMITTERS=off` builds none (baseline for frame-time comparison). `PERIAPSIS_SMOKE_LOOK=<m>` takes the smoke picture closer.

## 2. Acceptance

- Census (`ModelEmitterEffectsTests.Install_parts_with_model_emitters_resolve_to_a_model_that_holds_one`, on the patched real install): **70 of 928 parts** name an effect model of their own (38 engines, 32 RCS blocks), **77 of 77** distinct models hold a particle emitter. The first run read "0 of 516": `KspCorpus.InstallRoot` is the stock-only view of a modded install (plan 624) and the raw folder catalogue has no patched parts; the test now reads `RealInstallRoot` through `ConfigDatabase`. A stock install reports 0 and draws exactly what it did.
- Frame time, `-harness smoke`, 12 ar1 engines + pod + 2 tanks, `PERIAPSIS_FRAME_PROF=1`, quality 0, no fps cap, 15 parts: emitters off: wall mean 17.80 ms, p95 18.08, CPU frame mean 5.35 ms; on: wall mean 18.00 ms, p95 19.62, CPU 5.82 ms (+0.47 ms CPU, +0.2 ms wall); 24 more tree nodes. One run each; the machine is shared.
- Pictures: RCS pod lit (`-site orbit -sun-elevation -85`, sun high over the orbit's longitude) shows the pod; puffs did not appear in the lit rotation frame of two runs (the stock RCS puff counter also reads 0 for this one-part craft, as before this plan), the dark run showed them.

## 3. Follow-ups

Sub-emitters and collision of particles, per-emitter world-space flags beyond what the model sets, the one-shot ignition effects.
