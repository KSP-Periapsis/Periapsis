# Known bugs and deferred issues

Collected during implementation. Each entry names the plan/feature, the symptom, and any
diagnosis so far. Fix or triage when the relevant area is next touched.

Only game problems belong here. Editor-only resource use is not one: the Editor's Mono heap growing to tens of
GB before it collects is expected on the 64 GB development machine. Do not log it.

Entries are marked with how much confidence to place in them:

- **[verified]** — read in the code, or observed in a log/profile during the session that recorded it.
- **[reported]** — carried from a plan doc or a sweep; plausible and cited, but not independently
  re-confirmed here. Verify before acting.
- **[blocked]** — diagnosed, but the fix needs information nobody has measured yet.

---

## Open

### Body lift per shape off after the plan 174 refit — [measured 2026-10-12, plan 174]

One `BodyLiftFitScale` (2.47) fits the lone tanks within 1.1 % but leaves `pointyNoseConeB` lift 18 % low and
`solidBooster1-1` 11 % low at AoA 7 (its AoA 7 drag is also 8 % low), against `OBS-2026-10-11` section 4.9's shipped-cube
rows. The ratio reference/ours differs by shape (0.73 tanks, 0.82 booster, 0.89 nose cone before the refit), so body
lift likely depends on something the area-only model leaves out. Whole-craft body lift has no unflattened reference.
Also unchecked since plan 174: `Aeris 4A` take-off speed and ascent drag (whole-craft drag dropped about 2x).

### Body drag and body lift at the reference — [fixed in plan 172, 2026-10-11, `[P]`; live whole-craft check pending]

*⚠ 2026-10-12, `OBS-2026-10-11` §4.8:* the reference this entry was fitted to is itself a reconstruction defect for these
parts. The reconstruction regenerates its `PartDatabase.cfg` and flies **flat** face coefficients (every face = the
cube's `dragModifier`, usually 1) on 411 of 471 parts, including `MK1Fuselage`, `fuelTank`, the `Aeris 4A` body parts and
the `GDLV3` parts; areas match the shipped file, depths do not. The shipped game's own file has non-flat values for the
same parts, so "a stored coefficient of 1 or less contributes Cd 1" reproduces the reconstruction's defect, not the
shipped game `[P]`. The 60 parts whose cubes are identical in both files (e.g. `shockConeIntake`, `asasmodule1-2`) are
still a valid reference, and the stored-value shaping matched those within 8 %.
§4.9 runs the lone parts with the reference cube substituted: `MK1Fuselage` 11,567 N and `fuelTank` 10,739 N at
160 m/s nose-on (12,881 / 12,067 N at AoA 7) — the values this entry records as *before* plan 172. `pointyNoseConeB`
6,191 N, `solidBooster1-1` 9,583 N.

The `Aeris 4A`'s non-wing drag was 1.8-2.4x below the reference (`OBS-2026-10-11b`, corrected table), and body lift was off.
Plan 172, lone `MK1Fuselage`/`fuelTank`, 160 m/s, 500 m, nose-on: the one wrong term was the per-face Cd. A stored face
coefficient of 1 or less now contributes Cd 1 (no `DRAG_CD` / `DRAG_CD_POWER` shaping): drag 12,367 / 12,366 N at AoA 0
and 15,027 / 15,026 N at AoA 7 against 12,367 / 12,366 and 15,028 / 15,026 (was 11,567 / 10,739 and 12,914 / 12,067).
Body lift is on, scaled by 3.36 (`VesselAeroSampler.BodyLiftFitScale`, a fit with no identified source term): 2,450 /
2,448 N against 2,450 / 2,449. Still to do: the live `Aeris 4A` body drag and body lift at the four cases (do the
mounted occlusion values match; the lone part is exact but the mounted `MK1Fuselage` reference is 668 N at 100 m/s),
take-off speed, and whether the plane holds a climb with body lift on (plan 120 found it could not at the old scales).
Descent rate of canopies (`DescentRateTests`) is unchanged: faces above 1 keep the extrapolated curve.


### Wing drag about 3x low at angle of attack — [fixed in plan 171, 2026-10-11; live check pending]

Plan 170 left lone `deltaWing` drag at 1,111 N against 11,852 N (`OBS-2026-10-11`, `[P]`). Plan 171: the lifting term is
applied along the surface normal (flow-lift L cos a, drag L sin a + curve drag), giving 87,476 / 11,852 N. Still to do:
live `Aeris 4A` total drag at 256 m/s, 7° (reference 329 kN), take-off speed, and re-check `Mallard` (plan 126).

### Harness `ClimbReport` cannot fly the stock plane since plan 154 — [measured 2026-10-10, plan 155]

Not a game defect. Plan 155 measured the `Aeris 4A`: statically stable and controllable to ≥ 420 m/s with the gear
up; with the gear down a nose-down trim moment from the gear's transonic cube drag (−34 kN·m at 300 m/s → −180 kN·m
at 420 m/s) overpowers the elevators above ~Mach 1. `ClimbReport` holds nose attitude, so with plan 154's lower
drag the plane leaves the runway near 300 m/s at ~15° AoA and loops. Needs a flight-path autopilot with
dynamic-pressure gain scheduling and gear handling (plan 155 "Why `ClimbReport` still crashes"). *Plan 166:* `FlightPathClimbReport` added, not yet tuned: the plane stays on the runway to 367 m/s at 5–7° AoA and
q 40–67 kPa (lift-off speed is the open lift-scale question) and dives after lift-off. Until then plane
acceptance runs must use `PlaceOnReentry`/`PlaceAtAngleOfAttack` + `AxisResponseReport`, not `ClimbReport`.

### Main chute full-open jolt — [measured 2026-10-10, observation]

`Kerbal X` capsule (`mk1-3pod` + `parachuteLarge`), `DeorbitAndLandReport(30000)`: the canopy goes Deploying at
1.4 km and 140 m/s and reaches 6 m/s about 8 s later; the run's peak is **29.7 g**. The cube blend is linear in the
deploy fraction (`deploymentSpeed` 0.12 /s), so most of the DEPLOYED area arrives in the first second. No reference
reading; check the original's full-open deceleration before changing anything.

### Planes lift off only at ~200 m/s and pitch up into a stall near 10 km — [measured 2026-10-09, plan 091 review]

Stock `Aeris 4A`, full throttle, `ClimbReport` (SAS on, pitch held 15-25°): lift-off at ~200 m/s, a very fast take-off
for a light plane, and above ~10 km it pitched up past the hold to 75° and stalled into a nose-high descent. Thrust and
air were ample at the time (270 kN, air supply ~18× demand). Both point at lift magnitude and the centre of lift (see
"Lifting-surface lift scale" below, plan 049), not the engines.

*Plan 112 (2026-10-10):* control surfaces had no lift and never deflected. With both fixed, the `Aeris 4A` rotates at
~60 m/s, lifts off at ~143 m/s (before: no rotation, ~343 m/s) and holds a 15° climb to 8.4 km (fuel ran out there).
What remains is the lift-off speed, i.e. lift magnitude (see "Lifting-surface lift scale" below).

*Plan 126 (2026-10-10), a drag data point:* stock `Mallard`, placed level at 3 km and 120 m/s with stability assist
off and every surface neutral, reads **136 kN of drag against 50 kN of lift** (drag/v² 9.7; an effective drag area of
~22 m² at q ≈ 6.3 kPa). Lift-to-drag of ~0.4 for a plane in level flight means drag is too high as well as lift too
low, at least for this craft. Coasting with no thrust, it slows 150 → 94 m/s in 10 s. Both scales belong to the 049
question; the measurement is here so a fix can be checked against it. *Plan 127:* the per-part breakdown (`DragBreakdown`) found no defect. The main wings' leading and
trailing edges and the skin of their broad faces, plus deployed gear, are what the shipped cubes give.

### Re-entry: an unshielded stack turns broadside and burns — [re-measured 2026-10-10, plan 135; likely physical]

Plan 070: Pod + FL-T400 + LV-T30, engine first, at 3200 m/s and −10° (also 2600 m/s, −5°). It held engine-first
for 15–40 s, then turned broadside with stability assist on, and the pod, engine and tank all overheated. 070 expected
the pod to survive.

*Plan 135 re-measure, after plans 130 and 132.* Harness test craft: pod, FL-T400, LV-T30, plus 2 legs and 2 OX-4L
panels. `PlaceOnReentry(70000, 3200, −10, "retrograde")`, then `ReentryRun`:
- **Full tank.** Off retrograde: 3° at 10 s, 12° at 20 s, 89° at 30 s; the spin reaches 5.8 rad/s. Everything
  overheats; crashed at 85 s.
- **Empty tank.** Off retrograde: 3° at 10 s, 10° at 20 s, 31° at 30 s. The tank overheats at 36.8 s; the bare pod
  then flies straight (0–1°) and overheats at 69 s, having no heat shield.
- **`DragBreakdown` at 15 s (full tank).** 70 % of the drag (CdA 1.55 of 2.24 m²) is on the leading engine face; the
  trailing pod (0.03 m²) is in the wake. With the centre of mass mid-tank, the drag acts ahead of it: a dart flown
  backwards, unstable. Emptying the tank moves the centre of mass toward the engine and slows the turn, as expected.

Reading: the turn is the expected aerodynamics of this stack, and a shieldless pod at 3.2 km/s burning is expected too.
070's "the pod survives" expectation is the questionable part. Kept open only to check against a reference flight of
the same stack.

### RCS nozzle geometry approximations — [verified in code, plan 144; narrowed by 145, 148, 151]

- *Plan 152:* the `Super-Heavy Lander`'s ~0.13 rad/s turn during a 5 s lateral translate (assist off) is the real
  coupled torque of its port layout about the CoM (`TranslationForce` sums r × F; nothing balances it, as with
  unbalanced RCS in the reference game). With stability assist on, the same translate keeps the nose within 1.25 deg.
  Not a defect; a torque-balancing translation law would be a feature.
- *Plan 148:* push axis is local -Y of each nozzle node (31/31 decidable nozzles on 6 parts push away from their
  side). One part is still undecided [H]: `vernierEngine` (single nozzle along its own axis, test ill-posed). *Plan 151:* nozzle arms now drop the model root's own position like the drawn model; with that, `linearRcs` fits -Y
  too, the vernier's arm is 0.23 m (was 2.58) and its axis is still undecided. Table in plan 148 "Found on the way".
  *Plan 157:* `mk1-3pod` is settled for -Y. Its 8 nozzles sit in corner pairs whose members are perpendicular (at
  (+0.9, +0.75) and (+0.75, +0.9): pushes −Y and −X), so each corner pushes inward on both axes and exhausts outward;
  the pair-centroid test was ill-posed for perpendicular pairs. Live, pod alone in orbit: translate up/right →
  +0.276 m/s in the commanded direction in 3 s (0.058 rad/s coupled turn: the ring sits 0.18 m behind the CoM);
  forward → 0.0007 m/s — every nozzle lies in the ring plane, so the model gives this pod no fore/aft RCS.
- The force sign (along the nozzle model's forward axis) is self-consistent with the stock ring layouts but not
  checked against a reference.

### Shadow cost not measured outside the Editor — [measured 2026-10-10, plan 113]

Sun shadows (plan 113) cost 0.4–2.8 ms per frame in Editor play, in two on/off pairs on the pad; the Editor timing is
noisy. The plan's aim was ~1 ms. Measure in a player build (pad, runway, map view). If it is over, try a shorter
default distance or 2 cascades. The setting already turns shadows off.

### Quadtree terrain disk cache uses ~2× its byte cap on NTFS — [measured 2026-09-28, plan 058]

8,330 chunk files: 36.6 MB of data, 69 MB allocated (4,392-byte files take two 4 KiB clusters). The
500 MB cap counts data bytes. Fix if it matters: pack chunks into one file per coarse tile.

### Lifting-surface lift scale — [plan 170 corrected lift and surface drag, [P]; whole-craft live check and the normal-tilt drag open]

*Plan 120 (2026-10-10):* body lift was built off. *Plan 172 (2026-10-11):* it is on, scaled to the lone-part reference
(see "Body drag and body lift at the reference"); the 15° climb with body lift on has not been re-checked live.


*Plan 168 data point (2026-10-11, after plans 146 and 154):* `Aeris 4A`, `PlaceAtAngleOfAttack(500, v, 7)`, one step,
`DragBreakdown`: wing lift **23.1 kN at 100 m/s, 41.6 kN at 160 m/s, 54.1 kN at 256 m/s** — growing roughly with v, not
v², because `liftMach` falls 1.0 → 0.5 (Mach 0.3) → 0.125 (Mach 1). On the runway the plane rolled to 367 m/s at
5–7° AoA before leaving the ground. Implied lifting area ≈ 31 m² (Cl ≈ 0.24 at 7°). A reference lift-off speed
for the `Aeris 4A` (or a stock-UI lift readout at a stated speed and AoA) is what settles the scale.

*Reference (2026-10-11, `observations/OBS-2026-10-11-wing-lift-reconstruction.md`, reconstruction-sourced, `[P]`
ceiling):* same craft and cases, wing lift **222 / 405 / 546 kN** at 100 / 160 / 256 m/s, AoA 7°, 500 m: our values
are **9.6× / 9.7× / 10.1×** too low, nearly constant across speed, so the speed shape already matches and the gap is
one scale factor. Lift-off **92.7 m/s** at 9.5° pitch (ours 367 m/s). Lone `deltaWing` at 160 m/s, AoA 7°: 87.5 kN
lift, 11.9 kN drag. Whole-vessel drag at 100 m/s, AoA 0: 19.2 kN (corrected from 31.1, see the record). Full 12-case table (AoA 0–10°) in the record.

*Plan 170 (2026-10-11), the correction, `[P]` (reconstruction-sourced reference).* The gap was two linked errors of
plan 049, not one tuning constant. For the lone `deltaWing` (`deflectionLiftCoeff` 2.0, q 13,553 Pa, Cl x liftMach =
0.2401 x 0.3762 = 0.0903): reference 87,479 N = Cl x q x 2 x 0.036 x 1000 (88,123 N, +0.7 %). Plan 049 used area =
coefficient x 3.51 and dropped `liftMultiplier` (net factor 3.51 against 36, i.e. 10.3x low, as measured). Now lift
carries `liftMultiplier` and the area per rating is 1000 (`LiftingSurfaceData.AreaPerLiftRating`). The same 1000 on
`liftDragMultiplier` gives surface drag 1,111 N, which is exactly the reference's 11,852 N minus L tan 7° (10,741 N): the
reference's lift acts along the wing normal, so a tilt of 7° adds drag; ours acts perpendicular to the flow and has no
such term. That tilt (about 12 % of lift at 7°) was not modelled by plan 170; plan 171 models it (lone-wing drag now 11.85 kN). Why the earlier reasoning failed: it tested lift with and without `liftMultiplier` at a fixed area and
judged by "looks like a flat plate", which cannot separate area from multiplier; only a reference with known q, AoA and
curve values could. Still to do: live `Aeris 4A` whole-craft check (222 / 405 / 546 kN, lift-off under ~130 m/s),
re-measure the plan 126 `Mallard` drag/lift data point, and the normal-tilt drag.
### Lifting-surface lift magnitude looked one to two orders too small — [measured; changed in 049 as [H]]

Finned `launch.craft` (4 × `basicFin`), headless, q = 18.0 kPa, AoA ≈ 31°: vessel lift **105 N**
against 34.4 kN drag. A flat plate of 0.12 m² at that angle would make roughly 2 kN per fin. Fin
stability in flight comes entirely from the fins' drag cubes (lift on vs off: AoA 1.0° vs 0.9° at
16 s).

The code follows `Physics.cfg`'s own description (Cl × liftMach × q × wing area × `liftMultiplier`
= 0.036), and the result does not depend on kPa/kN units. Two readings of the data are unsettled:
- **Area.** `deflectionLiftCoeff` is used as area, but the part files' comments pair it with an
  area 3.3–3.5× larger (0.12 ↔ 0.42 m², 7.8 ↔ 27.41 m², 5.0 ↔ 16.5 m²; docs/09 records both
  without reconciling them).
- **Scale.** Even ×3.5 leaves a fin at a few hundred newtons. `bodyLiftMultiplier = 18` against
  `liftMultiplier = 0.036` (×500) suggests the two are applied to differently scaled inputs.

**Changed in 049 (user-supplied public description of the game's lift, plus the part-file area
comments):** area = 3.51 × `deflectionLiftCoeff` (`[P]`) and no `liftMultiplier` on lift (`[H]`).
The fins now make flat-plate-scale lift and damp a pitch disturbance clearly faster than their drag
alone (task doc, Block 3). **Still open:** confirm the scale against a stock-UI lift readout for
one surface at a stated speed and AoA; `liftDragMultiplier` on induced drag is the same question.

### Lift stall angle — [observation, 049]

The user reports lift peaking and falling off between 15° and 20° in the reference game. The shipped
`Default` lift curve peaks at sin α = 0.5 (30°, Cl 0.90), and the sampler evaluates it directly. If
the stall is earlier in the game, some step between AoA and the curve differs from this reading.
Needs a measurement, not a curve edit.

### Normal maps show no visible surface detail — [open, reported 2026-09-27 after plan 055]

Radiator panels (and presumably every bumped part) look flat. The data side checks out: the radiator
material (old-format index 3) names `radPanel_N_NRM.dds`; that texture passes the per-pixel unit-normal
test (65/65 bump textures, docs/02 §7.2); `MaterialBuilder` repacks it to (A, G, B, 1) and enables
`_NORMALMAP`; part meshes now get `RecalculateTangents`. The live material was never inspected. Next step:
in a running scene, read a bumped renderer's material (keywords, `_BumpMap` bound, `_BumpScale`) and
the mesh's tangent count, and read back the repacked texture. The suspects, in order: (1) the repack
(Blit/ReadPixels orientation or the channel swap), (2) tangents, (3) Standard material setup, e.g. a
missing keyword refresh on runtime materials. Swap in a known test normal map to separate (1) from (2–3).

*Plan 101 (2026-10-09):* measured on the decoupler: `_NORMALMAP` on, `_BumpMap` the repacked 2048×1024 RGBA32 with
mips, tangents 1116/1116, repacked values centred on 128 with real detail (sd 6.2 / 3.5). Collision hulls were being
drawn over every part with the same material (plan 101 removed them), which flattens any surface. Recheck the radiator
panels by eye before investigating further.

### Chute landing speed too high — [open; plan 054 narrowed it from ~20 to 6.52 m/s]

User reference from the original: Mk1 pod + one Mk16 lands at **5.2 m/s**. Before plan 054 we
landed at ~20 m/s. Plan 054 made `DRAG_CD` extrapolate past its last key (tangent 1, so identity for
Cd > 1) instead of clamping; below the first key it still clamps. `DescentRateTests` now measures
**6.52 m/s at sea level, 25.3 % above the reference** (pinned within 1 %). The plan closes this item
only within 10 %, so it stays open.

**In flight (user, 2026-09-27):** pod + one Mk16 lands at **7.2 m/s surface speed**, against 6.52 m/s
in `DescentRateTests` and 5.2 m/s in the original. Readings at KSC, ~100 m above ground/sea level, in
a stable descent with no swinging, so attitude and altitude are ruled out. The flight atmosphere
gives 1.2129 kg/m³ at 100 m (1.2250 at 0 m), only 1 % below the test's fixed value, worth ~0.5 %
in speed, so density is ruled out too. The test-to-flight gap (a further ~1.22x drag) is therefore in
the flight drag path itself. Lead: the test passes **empty occlusion maps**, while flight occludes
the stacked pod and chute against each other. Also check that the chute's cube is fully `DEPLOYED`
(not mid-blend) at the reading. Rebuild the instrument on the real flight step, then chase the
original 5.2 m/s.

*Plan 107 (2026-10-10):* re-measured in flight with `PeriapsisHarness.ChuteDescentReport`: **6.70 m/s at 10 m**,
6.72 m/s at 100 m. The flight-vs-test gap above is gone (6.70 against 6.52, the rest is density and pod/chute
occlusion). What remains is the gap to 5.2 m/s.

**Residual:** a drag gap of ~1.57x (6.52² / 5.2²). Ranked candidates:
1. **Face/axis mapping (`docs/09` Q5a) — lead.** Sampled exactly as flight samples it (body-frame
   parts, identity orientation), the pod + deployed Mk16 at terminal speed gives **8,771 N along the
   stack axis and 11,874 N / 11,868 N sideways**. A canopy should present its largest area to axial
   flow, so this is backwards. If the axial reading took the sideways value, drag would rise ~1.35x
   and the descent would land near 5.6 m/s. Not patched: it touches every part's drag, including
   the 048 ascent reference.
   *Plan 117 (2026-10-10): the axis half of this lead is refuted by the cube itself.* `PartDatabase.cfg`,
   `parachuteSingle` `DEPLOYED`:
   - Face pairs (area m², coefficient, depth): 72.79/7.57/4.94 ×2, then 52.78/8.568/4.172 and 52.78/6.533/14.99,
     then 73.5/7.51/4.55 ×2. Box size (8.26, 17.83, 8.21).
   - The middle pair fills 52.78 / (8.26 × 8.21) = **0.78** of its face of the box, which is a disk (π/4 = 0.785):
     that is the canopy seen along its axis. So the middle pair is Y, the stack axis, and the X, X, Y, Y, Z, Z
     order holds.
   - The outer pairs fill 0.49–0.50 of 17.83 × 8.2 m: the canopy plus its lines, seen side-on.
   - So the cube **itself** gives more area × coefficient sideways (72.79 × 7.57 = 551) than along the axis
     (52.78 × 8.568 = 452, or × 6.533 = 345). The sideways > axial reading above follows the data; it is not a
     mapping error.

   What remains of the lead is `docs/09` Q5a, the sign within the Y pair. The two Y faces differ in coefficient
   (8.568 at depth 4.17 against 6.533 at depth 14.99), so which one meets the rising flow under a falling pod is a
   factor of 1.31 in canopy drag: about 6.52 → 5.7 m/s if the 8.568 face is the right one. That stays an observation
   question (Q5a's own test).
2. Low-Mach `DRAG_MULTIPLIER` 0.5.
3. Leeward face handling.
4. The altitude of the reference reading.

**Every cube with a face Cd > 1** (26 of 787). Drag area in m², max / min over the six axis flows,
Mach 0.02, sea level, identity part pose. Before is the clamp, after is plan 054:

| Cube | Before | After |
|---|---|---|
| `parachuteSingle` DEPLOYED | 60.8 / 44.6 | 456.1 / 336.6 |
| `parachuteSingle` SEMIDEPLOYED | 0.57 / 0.44 | 0.57 / 0.52 |
| `parachuteLarge` DEPLOYED | 93.7 / 44.8 | 2063.9 / 606.4 |
| `parachuteRadial` DEPLOYED | 26.3 / 12.7 | 1342.1 / 399.1 |
| `parachuteDrogue` DEPLOYED | 10.0 / 5.2 | 30.8 / 9.9 |
| `radialDrogue` DEPLOYED | 6.56 / 3.16 | 46.3 / 13.8 |
| `radialDrogue` SEMIDEPLOYED | 0.82 / 0.55 | 1.30 / 0.65 |
| `GearLarge` Deployed | 3.96 / 1.55 | 6.92 / 1.77 |
| `GearMedium` Deployed | 2.50 / 1.18 | 4.33 / 1.34 |
| `GearSmall` Deployed | 1.04 / 0.52 | 1.82 / 0.58 |
| `SmallGearBay` Deployed | 0.51 / 0.19 | 0.90 / 0.22 |
| `kv1Pod`–`kv3Pod` Default | 2.19 / 2.02 | 2.28 / 2.11 |
| Asteroid/comet TypeD → TypeI (12 cubes) | 3.76 → 48.4 | 5.06 → 836 |

The asteroid/comet shapes change most outside the chutes (TypeI: 17x). No reference exists for
them; that is expected from the reading, not verified.

### Launchpad ground size/user tweak reads asphalt as grass — [reported], cosmetic, diagnose with the
per-vertex mask probe

`036f` maps the launchpad ground's splat blend onto `Periapsis/GroundSplat`. Site size is now correct
("Size is perfect now. Grass looks fine") but the concrete/asphalt (runway + launchpad) also renders
as grass — the split mask says "grass" where it should say "tarmac". Flipping `_MaskChannel` on the
material default (R→G) produced **zero visual change**, which rules out a simple channel/polarity swap:
the two-blend split is stuck on grass regardless of which mask channel drives it.

Viable next diagnosis: sample the *raw* decompressed `_BlendMaskTexture` RGBA exactly at pad-region vs
grass-region UV1 coordinates (the GPU-decompress→ReadPixels probe path that produced the coherent
aerial plan). If every channel reads ~identically at both, the mask content itself does not encode
asphalt at the tarmac band and the fix moves off the shader onto mask authoring. Not a priority
tonight ("not a big deal right now"); deferred.

### Atmospheric density profile is too fat at altitude — [fixed in plan 146; only the reference-install reading is pending]

**Update 2026-10-10 (plan 146).** The "blocked on `Q-16-pressure-model`" paragraph below is superseded: the
install stores a pressure-against-altitude curve (`docs/16` §5.5), and `StockAtmosphere` now samples it, so the
profile is no longer the 10,134 m scale-height placeholder. The stored curve is ~4x thinner than the placeholder at
20 km and ~15x thinner at 34 km. Still to do: (1) confirm in the reference install that the original reads this
curve (`Q-16-pressure-model`, three readings, now P1); (2) **re-tune plan 070's `ConvectiveScale`** with the same
harness runs, as the paragraph below says; (3) re-check plan 027's ascent numbers. The text below is kept as the
record of the symptom.

**Update 2026-10-10 (plan 146 live re-check).** (2) and (3) done: shield-first re-entry 62.5 % (was 65 %), ascent to
orbit `Kerbal X` peak 29 % (was 64 %); `ConvectiveScale` stays 150 (plan 146 "Live re-check"). Only (1) is open.

**Plan 070 consequence:** re-entry heating starts at the top of the atmosphere. A capsule placed at 70 km
and 2300 m/s decelerates 0.5 g in its first 10 s, where the real profile would give almost nothing, and
the convective scale was tuned against this profile (070 Outcome). When the profile is fixed, 070's
`ConvectiveScale` must be re-tuned with the same harness runs.

`sim/Aero/StockAtmosphere.cs:65` — `TopDensityFraction = 1.0 / 1000.0`. The code comment is candid
that this is *"a design choice, not a decoded stock value"*. Scale height is derived from it as
`H = atmosphereDepth / ln(1/TopDensityFraction)` = **10,134 m** for a 70 km atmosphere.

`docs/plans/027-ascent-controllability.md:268-296` measured the consequence: *"at 300+ m/s the craft
fights drag comparable to its own weight, which is why it reached only 367 m/s by 17 km."* Implied Cd
from the real drag cubes is 0.66–0.74 — sensible — so the fault is the density it multiplies, not the
cube data.

*(Superseded — was:)* Blocked on `Q-16-pressure-model`, which needs the hydrostatic relation integrated against
the install's real temperature curve. That needs `docs/observations/QUEUE.md` **run**, which needs a
human at the reference install. No plan currently owns this — it is orphaned between 027 (closed)
and the observation queue (unrun). Also flagged at `docs/plans/019-atmosphere-and-drag.md:342` and
`docs/16-atmosphere-data.md` §6.1. *(The hydrostatic integral was in fact tested against the stored curve and
does not reproduce it for 4 of 5 bodies, `docs/16` §5.5 — the curve is read, not computed.)*

### Terrain elevation scale is short by roughly 2× — [blocked]

`elevation = texel/255 × A + B` gives the home body a 3,500 m peak against a publicly known
>6,700 m (`docs/plans/006-body-elevation-maps.md:242`, `:510`; `docs/14-planetary-scene-data.md` §8
item 12 calls it *"the single highest-value open item for close-range terrain"*). The shipped
scale/exaggeration values are placeholders — `docs/00-project-plan.md` §4.1 says so outright:
*"a placeholder pending that task, not a final answer."* Downstream: a character near the real peak
stands on ground that reads lower and smoother than it should
(`docs/plans/007-surface-character-and-gravity.md:266`).

Blocked on a texel-to-metres behavioural observation. **Never cite the current formula as
reverse-engineered** — it is known to be short.

### Stability assist drifts under load — [reported], knowingly accepted

`docs/plans/027-ascent-controllability.md:262-265`: between ut 76 and 81.5 with **zero stick input**,
pitch fell 88.4° → 74.1° and omega X grew to −0.194 rad/s while using only 226–1,748 N·m of the
available 6,923. Called *"a real defect"* in the doc.

**Block 3b was declined on 2026-09-04** (`:298-302`): the player judged the 14° walk already fixed by
the aero-frame correction, so shortening `AttitudeHoldTimeConstantSeconds` was dropped. It stays
**1.0 s** (`sim/Physics/FlightControls.cs:252`). Drift under load is recorded as acceptable; stick
authority is unchanged. Re-open only if the drift becomes player-visible again — note the plan's
header still says "Status: DONE".

### Smaller code-level wrongness — [reported]

| Location | Issue |
|---|---|
| `sim/Craft/EditorAssemblyDraftCraftWriter.cs` | `missionFlag` and `vesselType` are stubs (`size` is real since 051). |
| `unity/…/FolderPicker.cs:84` | Install-path browse silently fails on non-Windows platforms. |
| `docs/02-mu-model-container.md` §10 item 5 | **182 of 680** non-uniformly-scaled `.mu` objects can be silently scaled along a permuted axis — two readings of the 11th transform float fit every byte and agree only where scale is uniform. No error is raised. |

### Plan acceptance boxes left unchecked — [reported; narrowed by plans 109, 142, 150]

`docs/plans/029-rcs-translation-and-torque.md` still has one live-only box unticked: the translation flight-feel check
(needs a person flying). Plan 150 closed the smoke-puff boxes. Plan 142 closed the residual-translation and rotation-drift
boxes.
Plan 028 and `docs/14` §8 item 0 were closed by plan 109.

### Space-centre buildings appear slowly — [reported 2026-09-26], suspected cache miss

In the 051 Editor test the hub's buildings streamed in slowly again. The facility prewarm (037) should
have them as templates. Check first:
- whether the hub ran with `facilityTier` = 3 (the only prewarmed tier);
- whether the session skipped the LoadingScene;
- whether `TakeStructureTemplate` misses (entry above, "Facility prewarm covers only the default tier").

051 also removed the per-node facility log, so look at the prewarm phase's own warnings rather than
expecting that log.

### Unrun observation queue blocks several items above — [verified as a dependency]

`docs/observations/QUEUE.md` is entirely unrun — `docs/00-project-plan.md` §8 carries it as a live
risk row (*"Behavioural observations not yet **run** … blocks attachRules / flowMode / stock aero
claims"*) and §6 records *"procedures not yet run"*. Note the queue has since **grown** (four `.craft`
questions added: `Q-01-craft-root`, `Q-01-staging-cache`, `Q-01-stage-order`,
`Q-01-staging-enabled`), not shrunk. This single
gap is the upstream blocker for the atmosphere density profile, the terrain elevation scale, and the
`attachRules` gate — `docs/00-project-plan.md` §10 item 32 records `attachRules` as *"narrowed by
structural correlation, not closed"*, so the editor's attach gate is a guess and
`docs/plans/017-editor-catalogue-and-attach.md:344` concedes it *"lets you build a craft the real
game would reject (or vice versa)."*

### Facility prewarm covers only the default tier; templates are single-use — [verified]

Plan 037's fold-in prewarms **tier-3** facilities plus all connector pieces during the LoadingScene
(`LoadingSceneManager.RunFacilityPrewarmPhase` → `FacilityDataLoader._structureTemplates` →
`SpaceCenterController.TryBuildFromTemplate`). Consequences:

- A hub entered with `facilityTier` ≠ 3, or a session that never ran the LoadingScene (e.g. an
  in-Editor direct launch into a scene), builds the site through the unchanged progressive cold
  path — those entries still parse sharedassets9 on demand. Bounded, and the intended fallback —
  but it is also the path every development session that skips the loader will exercise.
- `TakeStructureTemplate` consumes a template when the hub attaches it and the site builds once per
  session, so templates are single-use by design. A template whose node fell back to cold is never
  consumed and stays (GameObject trees included) in the static store for the session; there is no
  release hook if the hub is never entered. Minor memory, no functional effect.

---

This list holds open defects only; missing features and design gaps are plan stubs in `docs/plans/backlog/`. A
plan that fixes an entry deletes it here and names it on the plan's `**Fixes:**` line; the plan's Problem and Outcome
are the record. Entries fixed before 2026-10-09 are in git history
(`git log -S "<title>" -- docs/plans/known-bugs.md`).
