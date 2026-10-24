# 610 Mach and re-entry air effects

**Requested:** owner, 2026-10-24 (missing feature; was backlog stub `mach-effects`). Godot head only, cosmetic only.

## Goal

The condensation streaks and shock sheath round a craft flying fast in the atmosphere: pale streaks from about Mach 1 in thick air, turning into an orange sheath
as the Mach number climbs, drawn from the craft's nose along the flow and fading with the air's density.

## What was built

- **Data (`data/Physics/PhysicsConfig.cs`):** the install's `aeroFX*` keys are read (`AeroFxStartThermalMach` 2.5, `AeroFxFullThermalMach` 3.75,
  `AeroFxVelocityExponent` 3.5, the density term `s1 d^e1 + s2 d^e2` with 0.0091, 0.5, 0.09, 2, the condensation fade from density 0.25 to 0.0875, the
  whole-effect fade below 0.0015). Documented in `docs/09` next to the heating keys.
- **Rule (`sim/Presentation/AeroFxRules.cs`):** `Levels(config, density, speed, mach)` gives condensation, plasma and the white-to-orange mix, 0..1.
  `[H]` (not in data): the gain on the strength (4, speed in km/s), the transonic burst (a Gaussian round Mach 1, width 0.22) and the supersonic white share.
  Plasma is the strength times the orange mix, so it is the thermal Mach band the config names that turns white into the sheath, and it is not faded by thin
  air (only by the edge-of-atmosphere term). The session reads it through `DemoFreePlaySession.PrimaryAeroFx` (one atmosphere sample).
- **Head (`godot/Scripts/MachFxNodes.cs`):** one open cone per vessel (apex at the nose, opening along the flow), one additive shader with scrolling ring-noise
  streaks, sized by the farthest part from the pivot (refreshed on a part-count change and every 120 frames). Per frame: one transform and shader writes only
  when a value moved more than 0.004; hidden (no draw) when both levels are about 0. Levels ease at 6 per second. `VesselNodes.AirflowWorld` carries the flow
  direction. Wired in `Boot.UpdateEffects`; cleared on a vessel switch. `PERIAPSIS_MACH_FX=0` turns it off, `PERIAPSIS_MACH_FX_FORCE="cond:plasma:orange"`
  draws given levels (harness pictures).

## Against the heat tint (plans 265, 295, 578)

The part tint (`PartHeatNodes`) and engine glow are a part's own temperature over its limit, drawn on its meshes. The sheath is the air's: it follows
density and speed, not any part's temperature, and it is drawn outside the craft, so a part that glows adds to the sheath rather than the sheath standing in for
the glow. The white streaks disappear as the orange comes in (condensation is scaled by one minus the orange mix), so a hot capsule is not painted white and orange at once.
Part glow from the skin temperature (named in the stub) already exists (plan 578 feeds the tint's ratio); nothing was added for it.

## Measured

Tests: `AeroFx610Tests` (6): nothing below Mach 0.7 or without air, the transonic burst peaks at Mach 1 and is white, the condensation fades with the two
config densities, re-entry is fully orange plasma not faded by thin air, the orange mix runs from Mach 2.5 to 3.75, the strength grows with speed and density.

Cost, `-harness launch` (Kerbal X, 30 s) with `PERIAPSIS_FRAME_PROF=1`, default quality, the cone forced on for the whole run (the worst case, `PERIAPSIS_MACH_FX_FORCE=0.95:0:0`)
against `PERIAPSIS_MACH_FX=0`: frame mean 6.854 ms against 6.887 ms (noise), p95 13.28 against 13.60 ms, worst frame after warm-up 28.2 against 25.2 ms (one run each).
The step itself (`fx.mach` scope) is 22.1 ms over 1800 frames, 0.012 ms a frame.

## Outcome

Built as above. The picture (`harness-launch.png`, 1152 x 648, not committed) shows Kerbal X at 3.9 km, 265 m/s (Mach 0.8, so the real levels give a thin
white cone: the picture forces the Mach 1 level 0.95 to show what the transonic burst looks like). Real flight: the launch scenario never passes Mach 1 in
30 s, so the orange sheath was checked only forced (`PERIAPSIS_MACH_FX_FORCE=0:0.9:1`) in the rules tests, not in a picture. `[H]` items: the gain, the burst, the cone shape
(project-chosen; the original's look is a particle sheath), the 6 per second easing.
