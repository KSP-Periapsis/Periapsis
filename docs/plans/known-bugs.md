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

### Whole-craft aero residuals — [measured 2026-10-12, plans 175, 177]

`Aeris 4A` at 500 m against
`OBS-2026-10-11` §4.2 (`AeroNetCases`, stability assist off):
- **Drag (plan 177 re-measure):** AoA 0 is now **−31 to −34 %** (13.2 / 28.4 / 72.2 against 19.2 / 42.8 / 108.2 kN). AoA
  7 is −15 / −18 / −24 % at 100 / 160 / 256 m/s. The gap is the cube (body) drag: 11.5 / 24.4 / 59.8 against
  17.7 / 39.2 / 97.3 kN. The reference's body drag is the flat-coefficient defect for most parts (§4.8), so drag gaps
  are `[P]` at best.
- **Body lift per shape:** one `BodyLiftFitScale` (2.47) fits lone tanks within 1.1 % but leaves `pointyNoseConeB` 18 %
  and `solidBooster1-1` 11 % low at AoA 7 (§4.9); the ratio differs by shape, so the area-only model misses a term.
- Still unchecked: the mounted `MK1Fuselage` (668 N at 100 m/s in the reference).

### Body (cube) drag about 2× the reference above Mach 1 — [measured 2026-10-12, plan 191]

`Aeris 4A`, 500 m, AoA 0, gear up (`AeroNetAt` against `OBS-2026-10-12` §1, which uses the shipped cubes; `[P]`). Wing-
surface drag agrees to 5–6 % from Mach 0.9 to 2.5. Cube drag, ours / reference body drag (reference total minus wing
drag), N:

| Mach | 0.47 | 0.9 | 1.1 | 1.5 | 2.0 | 2.5 |
|---|---|---|---|---|---|---|
| Cube drag | 16,499 / 14,308 | 55,800 / 42,745 | 87,065 / 42,301 | 132,211 / 65,330 | 173,693 / 79,261 | 264,192 / 117,503 |

The ratio jumps from 1.3 to 2.1 across Mach 1, so the Mach-indexed cube terms (`DRAG_TIP`/`SURFACE`/`TAIL`,
`DRAG_CD_POWER`, `DRAG_MULTIPLIER` in `DragCubeSampler`) are the first suspects, not the cube areas. Per-part
supersonic readings from the reference would localise it.

### Plane top speed is set by intake air, unmeasured — [measured 2026-10-12, plan 191]

With the flow cap (plan 191) jet thrust matches the reference to 0.2 %. The reference's own forces still leave
+23 kN excess at 1,400 m/s at 500 m with intake supply ignored (`OBS-2026-10-12` §1). In flight our plane reaches
Mach 3.3 by 3.5 km at full throttle (`FlightPathClimbReport(150, 12, 8, 30)`) and tumbles at q ≈ 450 kPa. In the shipped
game the intake air supply presumably limits it; our intake gathering constant (`K = 120`, `docs/09`) was fitted to a
standing start only. Needs a flight reading: the `Aeris 4A`'s level top speed at 500 m and 5 km, and intake air
supply against demand at that speed.

### Main chute full-open jolt — [measured 2026-10-12, plan 200; references in hand]

Ours: `Kerbal X` capsule (`parachuteLarge`) peaks at **29.7 g** (plan 175 era). Pod + `parachuteSingle` full opening
from 152 m/s: 152 → 109 → 52 → 27 → 17 → 12.7 m/s in 1 s steps, near terminal in ~5 s. References:
- `parachuteSingle` (`[P]`, reconstruction): full deploy at 140 m/s, 140 → 117 → 87 → 62 → 43 → 21 → 12 → 7.5 → 5.8 m/s
  over ~9 s, **peak 6.9 g** 3.4 s in.
- `parachuteLarge` + Mk1-3 pod, **shipped game**: full deploy 863 m / 130 m/s, **peak ~11.25 g**, ~4 s to stop falling.

From the 1 Hz single-chute trace the reference's drag area grows roughly as the cube of the opening fraction (≈3, 7,
11, 18, 53, 119, 253, 450 m² over 8 s), where ours blends area linearly in the fraction. **Needed:** the 10 Hz trace
of that opening (time, altitude, speed, density), to fit the curve instead of guessing it.

### Re-entry attitude drifts off retrograde under stability assist — [measured 2026-10-12, plan 200]

Pod + FL-T400 + LV-T30 (+ 2 legs, 2 panels, the harness test craft), engine first, from the reference start
(`OBS-2026-10-12-unshielded-reentry-reconstruction`: 70 km, 3,008 m/s surface, −10.65°), `ReentryRun`: the path matches
(bottom 49.2 km at ~70 s, out at ~150 s, nothing overheats). But the nose leaves retrograde steadily: 1° at 10 s,
10° at 70 s, 25° at 190 s, about the path's own turn. The reference holds within 0.6° from 5 s on. Our assist seems
to hold an inertial attitude while the reference's follows the flow (or its aero restores it). Peak deceleration
0.2 g against the reference's 0.03 g; our craft carries legs and panels the reference's does not.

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

*Plan 200 (2026-10-12), two reference flights:*
- `parachuteSingle` + Mk1 pod (`OBS-2026-10-12-single-chute-descent-reconstruction`, `[P]`): steady **5.58 m/s** at
  ρ 1.085 (5.26 m/s at 1.22). Ours, same two parts (940 kg): **6.70 m/s**, chute drag/q ≈ 317 m² in flight. The
  reference's lone deployed cube gives 336 m² (flow along Y), but its craft needs ≈ 546 m² to fall at 5.58 m/s:
  **a 1.6× in-flight term the lone evaluation does not show.**
- `parachuteLarge` + Mk1-3 pod, **shipped game** (`OBS-2026-10-12-main-chute-opening`): lands at **4.8 m/s**; ours ~6.
- Refuted: "the canopy flies its cube's X face" (plan 200). It matches the single chute's 546 m² (X faces 72.79 × 7.57 =
  551), but on `parachuteLarge`, `parachuteRadial` and `parachuteDrogue` the Y faces carry the most drag, and the turn
  cut `parachuteLarge` to ~27 % (debris-booster test failed). A shortfall of the same size on chutes of different
  shapes points at a term every chute shares in flight (low-speed `DRAG_PSEUDOREYNOLDS` / `DRAG_MULTIPLIER`, or
  a per-chute multiplier), not the face order.

**Residual:** a drag gap of ~1.57x (6.52² / 5.2²). Open until a landing reading from the shipped game (reference request item 3a: `mk1pod` + one `parachuteSingle`, steady
descent near sea level). Candidates left:

1. Low-Mach `DRAG_MULTIPLIER` 0.5.
2. Leeward face handling.
3. The altitude of the reference reading.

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

### Terrain elevation scale is short by roughly 2× — [blocked]

`elevation = texel/255 × A + B` gives the home body a 3,500 m peak against a publicly known
>6,700 m (`docs/plans/006-body-elevation-maps.md:242`, `:510`; `docs/14-planetary-scene-data.md` §8
item 12 calls it *"the single highest-value open item for close-range terrain"*). The shipped
scale/exaggeration values are placeholders — `docs/00-project-plan.md` §4.1 says so outright:
*"a placeholder pending that task, not a final answer."* Downstream: a character near the real peak
stands on ground that reads lower and smoother than it should
(`docs/plans/007-surface-character-and-gravity.md:266`).

*Plan 192 (2026-10-12):* the reference's seven altitudes (`OBS-2026-10-12` item 6) against our raw map bytes
(`TerrainScaleMeasureTests`): sea floor byte 21.5 → −846.7 m; near sea level 70.3 → 3.5 m; summits 205.8 → 6,583 m and
209.8 → 6,438 m; the two highest summits sit on saturated bytes (255) at 6,768 / 6,603 m. No linear map fits: the low
pair gives 17.4 m/byte, the summits need ~47 m/byte, and the higher byte reads lower. The summits were refined to
local maxima, so they include procedural detail the map does not hold. **Needed:** unrefined altitudes on a regular
grid (e.g. every 5° of lat/lon, or a meridian at 0.5° steps), with the map-only height if the reference can
separate it.

Blocked on a texel-to-metres behavioural observation. **Never cite the current formula as
reverse-engineered** — it is known to be short.

### Smaller code-level wrongness — [reported]

| Location | Issue |
|---|---|
| `docs/02-mu-model-container.md` §10 item 5 | **182 of 680** non-uniformly-scaled `.mu` objects can be silently scaled along a permuted axis — two readings of the 11th transform float fit every byte and agree only where scale is uniform. No error is raised. |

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

---

This list holds open defects only; missing features and design gaps are plan stubs in `docs/plans/backlog/`. A
plan that fixes an entry deletes it here and names it on the plan's `**Fixes:**` line; the plan's Problem and Outcome
are the record. Entries fixed before 2026-10-09 are in git history
(`git log -S "<title>" -- docs/plans/known-bugs.md`).
