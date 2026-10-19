# 361 task - Continuous jet exhaust: heat shimmer and vapour trail

Read `docs/plans/361-jet-exhaust-look.md` first. Branch `361-jet-exhaust-look`. Done in one pass, no delegation (owner's brief: one agent, worktree). Godot head; Unity is frozen.

- [x] `sim/Presentation/JetTrailRules`: `IsJet`, `Evaluate`, `ContrailFactor`, `AirFactor`, `ExhaustDriftSpeed`, `TrailColour`, `AgeFade`, `AgeWidth`
- [x] `godot/Scripts/JetTrailNodes`: a shimmer cone and a ribbon per jet nozzle, in the body's spin node, sim-time ageing, anchor re-centring, new ribbon after a gap
- [x] `EffectShaders.JetTrail` and `JetShimmer` (no screen read)
- [x] `PlumeNodes`: `ExitWorld`/`ExhaustWorld` kept without a flame, `IsJet`; `SmokeNodes` skips jet engine puffs; `VesselNodes.AirspeedMetresPerSecond`
- [x] `Boot` wiring: own, light, step (pressure, altitude over sea level, airspeed), clear
- [x] Harness: `PERIAPSIS_JET_LOOK=1` with `-harness plumes`: Juno and Wheesley at 10, 40, 100 % at a low and a high altitude, close and wide pictures, then the cost of four jets shown and hidden alternating at 77 % render scale
- [x] `JetTrail361Tests` (rules, hand values, smoothness, contrail, stock engines)
- [x] Whiplash and Panther afterburner flames unchanged (plan 357 tests pass)
- [x] Targeted tests while working; `dotnet test Periapsis.sln` once at the end with `PERIAPSIS_KSP_INSTALL` set
