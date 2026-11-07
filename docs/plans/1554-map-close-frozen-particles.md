# 1554: particles that stopped behind the map play out their life when it closes

**Fixes:** the cause found for the known-bugs entry "An engine flame shows for about half a second after the map closes" (the entry stays, narrowed to a craft with only stock engines, whose cause is still unknown).

## Problem

Owner, 2026-11-07: the map was closed "a good while" after the engine stopped (so not a spool-down tail), in orbit, at native resolution with no FSR, and a flame still showed for about half a second. Plan 1548 measured the plume tubes on the pad at the high rate: none after the close.

## Diagnosis

`-harness map-plume -site orbit` (`MapPlumeCheck`): Kerbal X in a 100 km orbit, staged at 1 s, throttle cut at 4 s, the map open from 2.5 s, rails warp x50 from 6 s to 12 s (the vessel is on rails behind the map: 269 frames), the map closed at 15 s, 120 frames read after it. Per frame it reads the plume tubes shown, engines running in the snapshot, model-emitter nodes emitting, the brightest glow channel of every part, the pose path and the physics rate.

| After the close (120 frames) | Count |
|---|---|
| plume tube shown | 0 |
| engine running in the snapshot | 0 |
| model-emitter node emitting | 0 |
| on rails / in physics | 120 / 0 |
| heat glow above its pre-burn value | 120 (0.049 falling by 0.0004 per frame: a slow cool-down, not a flame; not part of the check) |

So the stock plume, the snapshot and the glow are right on the first frame, on rails and in physics. What is left is a node that is not refreshed at all while the map is open: a `GpuParticles3D`. Godot simulates a particle system only while a camera draws it, and the map's camera draws only the map layer (`MapView.MapLayerMask`), so the flight scene's particle systems are frozen. An emitter that stops (or is stopped) behind the map keeps its live particles where they were and plays out their remaining life, up to the effect's lifetime, on the first frames after the map closes. The only `GpuParticles3D` of the flight are the mod engines' own effect emitters (`ModelEmitterNodes`, plan 1444, lifetimes around half a second); the stock smoke and RCS puffs are a CPU pool, and the reference install has none.

Measured with a stand-in emitter of the same class (a `GpuParticles3D`, lifetime 1 s, in the emitter group, burning with the engines, stopped by the cut at 4 s, drawn if shown in the tree and `RenderingServer.ParticlesIsInactive` is false): before the change 38 frames (1.27 s, the lifetime and Godot's 20 % inactivity margin) were still drawn after the close, 11 s after the particles should have died.

## Change

- `ModelEmitterNodes.ClearStopped(tree)`: every node of the `model-emitter` group (all emitters of every vessel and thruster are added to it) that is not emitting is restarted (its particles are cleared), stops, and is hidden until `Apply` starts it again (`Apply` shows it). `Boot` calls it when the map closes (`_map.ActiveChanged`, !shown), before the frame's pose. A running emitter is untouched; cost is one group walk on a close.
- plan 1487's saving is untouched (the craft is still posed five times a second behind the map).

## Outcome

`-harness map-plume -site orbit --max-fps 30`, low quality, native resolution: before the change `framesStoppedEmitterDrawnAfterClose` 38 (last at 1.267 s) and exit 1; after: 0 and exit 0. The stock-engine counts above are 0 in both. The pad run is unchanged. `godot/` builds with 0 warnings. Limits: the harness uses a stand-in emitter (the install has no stock engine with model emitters), so it proves Godot's behaviour and the clearing, not a particular mod's engine; a stock-only craft that still shows the flame is not explained by this (known-bugs).
