# 370 - RCS puffs and attitude resource use

**Status:** DONE (2026-10-19). Godot head and shared `sim/Presentation` and `sim/` (Unity frozen, ADR-017). Branch `370-rcs-puffs`.

## Goal

1. An RCS thruster draws a soft, translucent, whitish gas jet instead of the cyan streak: a narrow bright point at the nozzle that widens into a cone and fades with length, along the nozzle's exhaust, long and strong by the nozzle's current thrust fraction, lit by the sun (not glowing), cheap.
2. Attitude control costs electric charge on every path: a craft turned by its reaction wheels in orbit must draw its wheels' charge, and with none the wheels give no torque.

## Problem

1. `RcsPuffNodes` (plan 277) drew a 0.5 m cylinder per firing thruster, unshaded and cyan (`RcsPuffRules.Colour` = 0.5, 1.0, 1.0), through the vessel's geometry. The owner called these placeholders; the owner's reference (the original game) is a V-shaped soft cone, not round puffs.
2. Owner: in orbit the stock `Aeris 4A` turned under SAS and no charge was used; after a trip outside and back on board, SAS drew charge. Measured (`AttitudeEc370Tests`): on **physics** the wheels draw (about 0.83 EC/s at full demand, the cfg's 0.6 + 0.375) and with the pool at zero the torque and the rate stay 0 (so no free torque, and no control-surface torque in vacuum). **On rails** (a coasting craft above the air) two things were missing: `WheelDemandFraction` read the wheel torque from the flight session, which is null on rails, and `StepElectricalOnRails` called `ElectricalSystem.StepPool` without the wheel demand at all (its default 0). The craft turned (`AdvanceAttitudeOnly` applies the wheel torque) at no cost. A switch to a person and back puts the craft on physics for a while, which is why the draw came back.

## Solution

1. **Rules** (`RcsPuffRules`, shared, `[H]`): `JetFullLengthMetres` 1.4, `JetFullOpacity` 0.55, `JetLengthMetres(duty, thrust)` (35 % of full at the firing threshold up to full, times `ThrustScale`), `JetOpacity(duty)` (a quarter of full up to full), `ThrustScale(thrust)` (`(N / 250)^0.35` within 0.3 to 1.8, 250 N being one RV-105 nozzle, so the Vernor draws a longer jet and a small port a shorter one). Colour is whitish grey. The firing set, the exhaust direction and the 0.3 s fade are unchanged.
2. **`RcsPuffNodes`** keeps its per-thruster pool and its harness surface (`ActiveThrusters`, `FiringThrusters`, `StreakOf`) but each thruster now owns one soft cone (`CylinderMesh`, open both ends, point at the nozzle, tip radius a sixth of the length) scaled each frame to length and width, with its opacity as an instance shader parameter. `EffectShaders.RcsJet` (alpha blend, unshaded, depth write off): bright at the nozzle, a tail fading as `(1 - along)^1.5`, soft silhouette from the facing, whitish colour times the sun's light (`SetLight`, called next to the smoke's and the jet trails' from `Boot`). Depth test is on, so a jet inside a part is hidden by it; the jet starts 3 cm out from the nozzle. One shared material and mesh. The EVA pack's six nozzles run through the same node: same style.
3. **Resource use.** `DemoFreePlaySession`: the attitude-only (rails) step records the wheel torque it applied; `WheelDemandFraction` uses the flight session's torque or that one, and `StepElectricalOnRails` passes the demand. RCS already burns its propellant (attitude-only and powered paths; `Rcs_translation_burns_propellant`).
4. Harness: `PERIAPSIS_RCS_LOOK=<metres>` (with `-harness rcs`) takes the pictures from that distance and adds a yaw and roll picture (`effects-rcs-turn.png`); `PERIAPSIS_RCS_YAW=<deg>` sets the camera yaw.

## File Changes Summary

| File | Change | Rationale |
|------|--------|-----------|
| `sim/Presentation/RcsPuffRules.cs` | Modify | Jet length, opacity, thrust scale, colour |
| `godot/Scripts/RcsPuffNodes.cs` | Modify | Cone per thruster, sun light |
| `godot/Scripts/EffectShaders.cs` | Modify | `RcsJet` shader |
| `godot/Scripts/Boot.cs` | Modify | One line: the jets' light |
| `godot/Scripts/EffectsCheck.cs` | Modify | Look mode for the rcs scenario |
| `sim/Presentation/DemoFreePlaySession.cs` | Modify | Wheel draw on rails |
| `tests/Periapsis.Sim.Tests/AttitudeEc370Tests.cs` | New | Draw, no charge no torque, rails, RCS propellant, jet rules |
| `docs/plans/370-rcs-puffs*.md`, `docs/00-project-plan.md` | New, Modify | Plan, task, standing plan |

## Verification

- Tests (`AttitudeEc370Tests`, 7): the wheels draw 0.3+ EC in a second of full stick and under 0.1 EC/s idle; the assist damping a spin draws; an idle craft with charge does not turn (no free torque); with the pool at 0 the stick and assist produce no rate (below 1e-4 rad/s) and the charge stays 0; **a craft on rails draws (0.825 EC in a second; 0 before the fix)**; RCS translation burns monopropellant; the jet rules (monotone in duty, thrust scale bounds). With RCS on, the stick is flown by the thrusters and the wheels only damp, so the rails test turns RCS off.
- Harness `-harness rcs -site orbit` (temp saves, settings and content settings): `fails` empty on the Orbiter 1A (44 thrusters, all directional, none stray before RCS on, no direction mismatch, the puffed set equal to the session's firing set). Pictures are in the run folders (not committed: game content): before (cyan streaks), after translation and rotation (whitish V cones, brightest at the nozzle), and a small craft with the linear port, the Vernor and an RV-105 block.
- The EVA harness (`-harness eva`) passes and the pack uses the same node; its pictures are the map view, so the pack's cones were not photographed.
- Full `dotnet test Periapsis.sln`: see the report.

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---------|--------|-----------|
| A cone seen end-on is a soft disc | Low | Bright point and fade keep it small |
| Jets follow the vessel root, not the world | Low | They live 0.3 s |
| Sizes and opacity are `[H]` | Low | Constants in `RcsPuffRules` |

## Future Enhancements

1. A few particles on top of the cone; a ground splash near terrain.
2. Wheel torque scaled continuously by the charge left (today binary at zero).
