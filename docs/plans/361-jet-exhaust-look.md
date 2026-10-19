# 361 - Continuous jet exhaust: heat shimmer and vapour trail

**Status:** DONE (2026-10-19). Godot head and shared `sim/Presentation` (Unity frozen, ADR-017). Branch `361-jet-exhaust-look`.

## Goal

A turbofan at any non-zero throttle shows a continuous, faint exhaust: a heat shimmer behind the nozzle and a thin, soft, translucent vapour trail whose strength, width and length follow the throttle and the airspeed, and a contrail above about 8 km. The turbofans (Juno, Wheesley, the Panther dry) cruise at low throttle, and before this plan they drew nothing continuous (plan 357 removed the rocket plume from jets, and the smoke puffs a jet still emitted were a few dots a second). The Whiplash and Panther afterburner flames of plan 357 are unchanged.

## Problem

- `EngineEffects.Resolve` (plan 357) gives the jets no flame, so `PlumeNodes` draws no tube for them. The smoke of plan 277 runs from visible plumes at `SmokeRules.RatePerSecond(AirBreathing)` = 2 puffs per second at full throttle; at 10 % throttle that is one puff every 5 s, puffs of a rocket's size (12 nozzle radii) that grow 2.5x over 6 to 10 s: the sparse dots the owner saw, only on the engines that also draw a flame (Whiplash, Panther wet).
- Nothing else was drawn for a jet. The original game's jet effects are smoke trails (the `EFFECTS` blocks, plan 357); the owner asked for something better than dots.

## Solution

Two effects per jet nozzle, one shared rule set.

1. **`sim/Presentation/JetTrailRules`** (new, pure, `[H]` throughout, nothing read from the install): `IsJet` (the engine's propellant style is air-breathing and the mode it runs in is not the dual-mode engine's closed cycle), and `Evaluate(throttle, airspeed, pressure, altitude)`: the shimmer length (8 radii at idle to 30 at full throttle, up to doubled by the airspeed) and strength; the trail's opacity (0.08 at idle to 0.24 at full throttle, times the air, times up to 1.9 in a contrail, capped 0.55), start and end width, and lifetime (2.2 to 4.5 s, longer with airspeed and contrail, at most 9 s). Every output is a smooth function of its inputs: the only switches are "some throttle and some air". Throttle under 0.5 % or air under 0.004 atm (`MinThrottle`, `MinPressureAtm`) turns it off; above them the opacity has a floor (0.08), so 10 % throttle is a thin line, never dots. `ContrailFactor` is a smoothstep from 8000 to 10500 m above sea level; `TrailColour` goes from grey vapour to near white with it. `ExhaustDriftSpeed` is the speed the gas leaves the nozzle at (6 to 28 m/s, falling with airspeed): a jet standing still lays a short plume.
2. **Godot `JetTrailNodes`** (new). Per nozzle: a **shimmer cone** (the plume's tube mesh with `EffectShaders.JetShimmer`: faint streaks, two octaves of scrolling noise, strongest on the axis, none at rim and tail) and a **ribbon** through the points the nozzle has passed (`EffectShaders.JetTrail`, a camera-facing strip with vertex colour, alpha by age, soft edges, a little noise). The ribbon's first vertex is the live nozzle position, so there is never a gap between the nozzle and the newest stored point at speed; stored points are 0.1 sim s apart, drift back with the exhaust speed, widen and fade with age (`AgeWidth`, `AgeFade`), and the ribbon is stretched along the velocity by construction (the length is the airspeed times the lifetime). Points live in the body's spin node (the air turns with the planet, the smoke's frame), relative to an anchor the ribbon node sits at, re-centred every 6 km, so float32 vertex data stays small. Time is sim time: warp ages it faster, pause freezes it (as `SmokeNodes`). When the engine stops its points age out; a restart begins a new ribbon (not joined across the gap).
3. `PlumeNodes` keeps `ExitWorld` and `ExhaustWorld` even when no flame is drawn and exposes `IsJet` for the mode of the last `Apply`; `SmokeNodes` skips the engine puffs of a jet (the launch cloud from any plume stays); `VesselNodes.AirspeedMetresPerSecond` carries the snapshot's surface speed to `Boot.UpdateEffects`, which steps the trails with the pressure and the altitude over sea level. `PERIAPSIS_JET_TRAIL=0` turns the new look off (the harness's "before" pictures).

**Shimmer: not a refraction.** The first version re-read the screen at an offset (a true heat-haze bend). It drew a dark cone: the sky and the atmosphere shells are drawn in the transparent pass, after the point where the engine's screen texture is copied, so the screen texture holds only terrain on a clear colour. The shimmer is therefore a cheap scrolling-noise translucent cone, one of the two forms the owner named, with no screen read and none of its cost.

## File Changes Summary

| File | Change | Rationale |
|------|--------|-----------|
| `sim/Presentation/JetTrailRules.cs` | New | Shared rules: which engines, shimmer, trail, contrail |
| `godot/Scripts/JetTrailNodes.cs` | New | Shimmer cones and ribbon trails per jet nozzle |
| `godot/Scripts/EffectShaders.cs` | Modify | `JetTrail` and `JetShimmer` shaders |
| `godot/Scripts/PlumeNodes.cs` | Modify | Exit and exhaust kept without a flame; `IsJet`; `SharedTube` shared |
| `godot/Scripts/SmokeNodes.cs` | Modify | A jet's engine puffs are the trail's job now |
| `godot/Scripts/VesselNodes.cs` | Modify | `AirspeedMetresPerSecond` of the last pose |
| `godot/Scripts/Boot.cs`, `Boot.Debug.cs`, `Boot.Vessels.cs` | Modify | Own, light, clear and step the trails (about nine lines) |
| `godot/Scripts/PlumeCensus.cs`, `PlumeCensus.JetLook.cs` | Modify, New | Harness gallery and cost measurement (`PERIAPSIS_JET_LOOK=1` with `plumes`) |
| `tests/Periapsis.Sim.Tests/JetTrail361Tests.cs` | New | Rules, hand values, smoothness, contrail, stock engines |
| `docs/plans/361-jet-exhaust-look*.md`, `docs/00-project-plan.md` | New, Modify | Plan, task, standing plan |

## Implementation Order

1. `JetTrailRules` and its tests.
2. Shaders, `JetTrailNodes`, the `PlumeNodes`/`SmokeNodes`/`VesselNodes` seams.
3. `Boot` wiring.
4. Harness gallery and cost blocks; pictures before (`PERIAPSIS_JET_TRAIL=0`) and after; tune.
5. Full `dotnet test` once.

## Verification

- Tests: `JetTrail361Tests` (9): which engines are jets (the stock Juno, Wheesley, Panther both modes, Whiplash, Goliath and the dual-mode engine's air mode: yes; its closed cycle and a rocket: no), nothing without throttle or air, hand values at sea level (throttle 0.4: shimmer 16.8 radii, lifetime 3.12 s; at 300 m/s the shimmer doubles and the lifetime is 1.5x), the idle floor and faintness, monotone and cliff-free growth over a 1 % throttle sweep, the contrail (factor 0, 0.5, 1 at 8000, 9250, 10500 m; lifetime 1.9x at 11 km against 2 km, whiter, wider, at most 9 s), age fade and width, the standing jet's drift.
- Harness `-harness plumes` with `PERIAPSIS_JET_LOOK=1` (`PlumeCensus.JetLook.cs`): each of 12 scenes (Juno and Wheesley, 10, 40, 100 % throttle, 1500 m at 110 m/s and 11000 m at 220 m/s) flies nine simulated seconds, then two pictures, `jet-look-<engine>-<low|high>-<010|040|100>-<close|wide>.png`. `fails` empty: every scene has an active jet, at least 20 trail points and one shimmer cone per nozzle (the Wheesley has two). `PERIAPSIS_JET_TRAIL=0` gives the "before" set (plan 357's jets: nothing). Pictures are in the run's `-out` folder (not committed: they hold game content).
- Scenes (points / ribbon vertices / opacity / lifetime): Juno low 10 %: 28 / 58 / 0.13 / 2.9 s; low 100 %: 53 / 108 / 0.24 / 5.3 s; high 10 %: 63 / 128 / 0.25 / 6.3 s; high 100 %: 90 / 182 / 0.46 / 9 s (the contrail, factor 1). The Wheesley's two nozzles double the counts.
- **Cost** (four jets, Juno, Wheesley, Whiplash, Panther, 5 nozzles, full throttle at 11 km, the camera close behind them so the trails fill the view; 77 % render scale with FSR, the Medium preset; 140 frames per block, shown and hidden alternating twice, same scene): the step on the CPU 0.40 ms mean (p95 0.51), 910 ribbon vertices at most, 5 shimmer cones; the GPU frame 5.31 ms shown against 5.41 ms hidden (no measurable difference: the machine is shared and the integrated GPU's readings move by 0.2 ms between runs), the renderer's CPU 0.53 ms against 0.48 ms. About 0.08 ms CPU per nozzle, so a one- or two-jet plane costs 0.1 to 0.2 ms.
- `dotnet test Periapsis.sln` with `PERIAPSIS_KSP_INSTALL` set: Data 1206, Sim 3246 passed, 0 failed (both `Passed!` lines; the Sim run took 17 min).
- Not done: Unity (frozen); a flight with a real plane through a real contrail altitude (the scenes give the rules the pressure and altitude directly, the picture behind them is the pad's); the sound.

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---------|--------|-----------|
| Ribbon vertices built per frame through the immediate mesh | Low | Measured below; 0.1 s point spacing, at most 96 points per nozzle |
| Shimmer is streaks, not a true refraction | Low | Owner named both; a refraction needs the sky drawn in the opaque pass |
| Trail drawn in the transparent pass without depth write | Low | Sorted against the plume tube as the smoke is; very close objects can overdraw it |
| Altitude effect keyed on altitude only (no temperature model) | Low | The 8 km threshold is the owner's; `[H]` |
| The sampled trail is straight between points | Low | 0.1 s spacing is 22 m at 220 m/s, a gentle turn stays smooth |

## Future Enhancements

1. A depth-faded (soft) ribbon edge against terrain.
2. Wingtip vortex trails at high load factor.
3. A true refraction once the sky is drawn before the screen copy.
