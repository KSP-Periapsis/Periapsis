# 120-body-lift.md — Fuselages, tanks and nose cones make lift

**Status:** DONE (2026-10-10), shipped **off**. Body lift is built and tested; `VesselAeroSampler.BodyLiftEnabled` is
false because the stock plane cannot hold a climb with it at either scale tried. It is blocked on the wing lift scale
(known-bugs "Lifting-surface lift scale", 049).
**Branch:** `120-body-lift`
**Picks up:** backlog `body-lift.md`.

## Goal

A part that is not a wing or a control surface makes lift when the flow meets its side, from the shipped `BodyLift`
curve set and `bodyLiftMultiplier`. A spaceplane's fuselage helps it fly; a rocket at a high angle of attack feels a
side force. A craft flying straight along its axes is unchanged.

## Problem

`DragCubeSampler` produces drag only. `Physics.cfg` ships:
- `bodyLiftMultiplier = 18`, commented "Multiplier to lift from non-lifting/control-surface parts";
- a `LIFTING_SURFACE` curve set named `BodyLift`, the same shape as the others. Its `lift` curve is in sin(AoA): 0 at
  0, peaking at 1 at 0.707 (45°), 0 at 1. Its `liftMach` runs 0.167 to Mach 0.8, 0.125 at Mach 1 and 0.0625 at Mach 5.
  Its `drag` and `dragMach` are zero.

The curve's own comment gives the pipeline: Cl from sin(AoA) × the Mach multiplier × dynamic pressure × the area ×
the global multiplier. Tanks, fuselages and nose cones make no lift today. Plan 112 measured the stock `Aeris 4A`
lifting off at ~143 m/s, which the known-bugs plane entry still calls fast.

## Solution ([H] throughout: how a body's "area" and "normal" come from its cube is designed, not read)

1. **Which parts.** Every part with a drag cube that has no lifting-surface or control-surface entry. That excludes
   wings, fins and elevons, which lift already, and compound parts (struts, fuel lines: plan 114's
   `IsCompoundPart`).
2. **Surfaces per part.** Three synthetic flat surfaces, one per cube axis (X, Y, Z of the part). Each surface's normal
   is that axis, and its area is that axis's face area (the mean of the face pair's areas, field 0 of each triple),
   with the same per-face occlusion the drag uses.

   For each, sin(AoA) is the component of the flow along the normal, exactly as for a wing. So a tank flying along
   its Y axis has sin = 1 on the Y surface (lift 0 at the curve's end) and sin ≈ 0 on X and Z. At an angle of attack
   α, the side surfaces see sin α and lift.
3. **Force.** Each surface lifts as a wing does in `VesselAeroSampler`: Cl from `BodyLift.lift`, × `liftMach`, × q,
   × area, × `bodyLiftMultiplier` in place of the wing path's own multiplier. The lift is perpendicular to the flow, in
   the plane of the flow and the normal. It acts at the part's cube centre. There is no induced drag: the curve's
   drag is zero.
4. **Switch.** A named constant enables it, so it can be zeroed if tuning fails; the outcome is recorded.

## Verification

- Sim tests:
  - a tank flying along its axis makes no body lift;
  - at 10° it lifts perpendicular to the flow, toward the side the flow pushes;
  - lift peaks at 45° and is zero at 90°;
  - a wing part gets no body-lift surfaces;
  - a strut gets none;
  - the Mach multiplier applies;
  - force and torque sum at the cube centre.
- Live:
  - stock `Aeris 4A`, `TakeoffReport(30, 1, 50, −0.6)` and `ClimbReport(15)`: record lift-off speed and climb
    against plan 112 (143 m/s; pitch held at 16.9–17.7°);
  - stock `Kerbal X` ascent with stability assist: unchanged (89–90° to 14 km);
  - a rocket pitched 20° off the flow at 300 m/s feels a side force (`DescribeAero`).

## Outcome

- **Built.** `VesselAeroSampler.SampleBodyLift` gives three surfaces per eligible part. Wings, control surfaces,
  compound parts (`VesselDragOcclusion.NoBodyLift`) and parts with no cube get none. `Sample` takes an optional
  `bodyLift` override that tests use.
  - 9 tests in `BodyLift120Tests`; corpus test of the `BodyLift` curve and multiplier.
  - `dotnet test`: Data 711, Sim 1912.
- **Scale ×18** (as first planned):
  - per m², a body surface lifted ~5.9× a wing (1,085 N against 6,392 N at 10° and 100 m/s);
  - stock `Aeris 4A`: lift-off at ~71 m/s (plan 112: ~143 m/s);
  - `ClimbReport(15°)` could not hold: pitch swung 14–90° and airspeed 30–79 m/s for the whole climb.
- **Scale ×18 × `liftMultiplier`** (0.648), read as "lift from non-lifting parts" alongside the global multiplier:
  - lift-off ~160 m/s;
  - the climb held 18.4–19.0° to 731 m and Mach 0.77;
  - then it pitched up from 21° to 45° in 4 s against a nose-down command (elevator authority 92 kN·m), decelerated
    from 259 to 127 m/s, and departed controlled flight.
- **Why off, not tuned.** The body-to-wing ratio is set by two `Physics.cfg` multipliers whose units are not
  established. The wing path itself dropped `liftMultiplier` in 049 as [H]. Fitting a third factor against one craft
  would launder a guess into the aero model.
- **To turn it on:** settle the wing lift scale, set `BodyLiftEnabled`, and re-run `Aeris 4A` `TakeoffReport` /
  `ClimbReport` and a `Kerbal X` ascent.
- `AeroMomentScaleTests`: the bound was split into drag-only (< 1,500 N·m) and net (< 6,923 N·m control authority).
  With body lift off, both hold at the old values.
