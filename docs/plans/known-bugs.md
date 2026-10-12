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

### Chute full-opening profile — [measured 2026-10-12, plan 203; references disagree]

Live (`ChuteDescentReport` now reports peak deceleration above 20 m; felt g ≈ deceleration + 1). Linear blend (current):
- `Kerbal 1` pod + `parachuteSingle`: full deploy at ~1,000 m / 152 m/s, peak **7.25 g** deceleration 1 s in, ~5 s to
  settle. Reference (`[P]`, reconstruction, 10 Hz): 140 m/s, peak **6.9 g** felt 3.4 s in at 87 m/s, ~8 s to settle.
- `Kerbal X` Mk1-3 pod + `parachuteLarge` (shield dropped): peak **6.15 g** deceleration (~7.2 felt) at 85 m/s, ~3 s to
  settle. Shipped game: **~11.25 g** felt (needle, one run), ~4 s.

Sweep of the deploy-weight exponent (`SetChuteOpeningExponent`, `DragCubeBlend.FullOpeningExponent`, default 1):
- Exponent 3: single peaks 4.38 g at 4.0 s / 89.5 m/s, matching the reference's timing; its lower peak is the area gap
  (`parachuteSingle` entry). The large chute drops to 3.31 g, away from 11.25.
- Exponent 4.5: single peaks 4.77 g at 5.3 s, later than the reference.

The single's trace wants a late-rising area; the large's shipped reading wants a harsher one. No single curve fits
both, so the blend stays linear. **Needed:** a logged (≥ 10 Hz) shipped-game opening of `parachuteLarge` on the Mk1-3
pod. The needle reading may be off, or `parachuteLarge` may open differently.

### Re-entry attitude drifts off retrograde under stability assist — [open; plan 202 measured, reference mode unclear]

Reference (`OBS-2026-10-12-unshielded-reentry-reconstruction`, `[P]`): Mk1 pod + FL-T400 + LV-T30, engine-first from 70 km,
3,008 m/s surface, −10.65°, "plain stability assist": within 0.6° of retrograde from 5 s on, while the path turns ~21°.

Ours, the same three parts with no legs or panels (plan 202, `PlaceOnReentry(70000, 3008, -10.65)`, `ReentryRun`):
- **Assist on:** 1° at 10 s, 10° at 70 s, 20° at 150 s, spin 0.000 rad/s throughout. The assist holds a fixed inertial
  attitude, and the drift is exactly the path's own turn.
- **Assist off:** tumbles; 9° at 20 s, 81° at 30 s, spin up to 0.27 rad/s. Engine-first is aerodynamically unstable
  for us: at 55 km, AoA 13° off engine-first, the moment is −303 N·m away from it (engine cube −428, tank +82, pod +73).
  At hypersonic Mach only the windward faces carry drag (`DRAG_TIP` 4, `DRAG_TAIL` 0.15, `DRAG_SURFACE` ≈ 0.003), and the
  leading engine sits ahead of the CoM.

Why it can't be closed yet: the reference tracked retrograde within 0.6° from 5 s at q ≈ 0.1 kPa, when the path
turns ~0.14°/s. An inertial hold cannot do that, and neither can aero at that pressure (and if our aero is right, the
stack is unstable anyway). So either its assist steers onto the flow (a retrograde-hold mode, not a plain hold) or our
moment is wrong. **Needed from the researcher:** (a) which SAS mode was engaged; (b) the same pass with SAS **off**,
angle off retrograde at 1 Hz (does the stack weathervane engine-first, or tumble like ours?).

### `parachuteSingle` landing speed too high — [open; narrowed by plan 201 to this one chute]

Mk1 pod + one `parachuteSingle` (940 kg) lands at **6.70 m/s** in flight (`ChuteDescentReport`, plan 107). References:
**5.58 m/s** at ρ 1.085 (`OBS-2026-10-12-single-chute-descent-reconstruction`, `[P]`, reconstruction; 5.26 m/s scaled
to 1.22) and a recalled 5.2 m/s from the shipped game. The craft needs drag/q ≈ 546 m²; ours flies 317 m² in flight and
the lone `DEPLOYED` cube with the flow along Y gives 336 m², which the reconstruction's own lone evaluation matches.

What it is not (plan 201): the drag pipeline at descent speeds. At ρ·v ≈ 6–7 and Mach ≈ 0.02 `DRAG_PSEUDOREYNOLDS` is
exactly 1 (flat from 1 to 100), `DRAG_MULTIPLIER` is 0.5 (flat to Mach 0.85), `DRAG_TIP`/`DRAG_TAIL` are 1, `DRAG_CD_POWER`
is 1.0002: nothing low-speed-specific. And the **large chute is right**: Kerbal X capsule (Mk1-3 pod + `parachuteLarge`,
heat shield dropped) lands at **4.86 m/s** live against the shipped game's 4.8 (`OBS-2026-10-12-main-chute-opening`).
The shortfall is not shared by every chute.

What is particular to `parachuteSingle`: its `DEPLOYED` cube is the only stock canopy whose side faces (X 72.79 m²,
Z 73.50 m², Cd ≈ 7.5) are larger than its axial faces (Y 52.78 m², Cd 8.568 / 6.533). `parachuteLarge` (Y 115),
`parachuteRadial` (Y 32.2) and `parachuteDrogue` (Y 12.2) all have Y largest. Plan 200 turned every canopy 90° and broke
`parachuteLarge`; turning only this cube (flow along X) gives drag/q 456 m², ≈ 5.75 m/s at sea level, still ~9 % fast,
so it is not a fit either. **Needed:** a shipped-game landing reading for `mk1pod.v2` + `parachuteSingle` (reference
request item 3a) before any rule is chosen; the only shipped chute reading we have agrees with us.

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
