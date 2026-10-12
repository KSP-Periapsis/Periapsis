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

### Whole-craft aero residuals — [measured 2026-10-12, plans 175, 177, 206]

- **Subsonic drag:** `Aeris 4A`, 500 m, AoA 0, gear up, after plan 206's occlusion rule: 8.8 / 18.7 / 45.9 kN at
  100 / 160 / 256 m/s, against 19.2 / 42.8 / 108.2 kN in `OBS-2026-10-11` §4.2. That reference was taken while the
  reconstruction's cubes were flattened (§4.8), so it is not a fair target. **Needed:** whole-craft drag at 100 / 160 /
  256 m/s, AoA 0 and 7, with the shipped cubes restored (as round 3 did above Mach 1).
- **Body lift per shape:** one `BodyLiftFitScale` (2.47) fits lone tanks within 1.1 % but leaves `pointyNoseConeB` 18 %
  and `solidBooster1-1` 11 % low at AoA 7 (§4.9, 976 / 9,152 N); the ratio differs by shape, so the area-only model
  misses a term.

### Supersonic body drag: `RCSBlock` ~1.4× the reference — [measured 2026-10-12, plan 206]

`Aeris 4A`, 500 m, AoA 0, gear up, against `OBS-2026-10-12-round3-reconstruction` item 3 (`[P]`). After plan 206 every
other body part is within ~10 % of the reference (Mach 1.1: `advSasModule` 648 / 604 N, `MK1Fuselage` 558 / 576,
`turboFanEngine` 1,498 / 1,447, gear bays 34 / 33). Cube totals, ours / reference: 54.0 / 42.3, 80.2 / 65.3,
103.8 / 79.3, 156.0 / 117.5 kN at Mach 1.1 / 1.5 / 2.0 / 2.5. Almost all of the rest is the four RCS blocks:
9,866 / 9,253 N against 6,863 / 6,787 N at Mach 1.1, and 31,430 / 29,147 against 21,329 / 20,839 at Mach 2.5.
Our craft loads the part `RCSBlock` (one `Default` cube); the reference's breakdown names `RCSBlock.v2`, whose
cubes are labelled `0`–`4`. **Needed:** does the reference replace `RCSBlock` with `RCSBlock.v2` when it loads this
craft, and which cube (or weighted blend of `0`–`4`) does each block fly with?

### Plane top speed is set by intake air, unmeasured — [measured 2026-10-12, plan 191]

With the flow cap (plan 191) jet thrust matches the reference to 0.2 %. The reference's own forces still leave
+23 kN excess at 1,400 m/s at 500 m with intake supply ignored (`OBS-2026-10-12` §1). In flight our plane reaches
Mach 3.3 by 3.5 km at full throttle (`FlightPathClimbReport(150, 12, 8, 30)`) and tumbles at q ≈ 450 kPa. In the shipped
game the intake air supply presumably limits it; our intake gathering constant (`K = 120`, `docs/09`) was fitted to a
standing start only. Needs a flight reading: the `Aeris 4A`'s level top speed at 500 m and 5 km, and intake air
supply against demand at that speed.

### Chute full-opening profile — [measured 2026-10-12, plan 203; references disagree]

Live (`ChuteDescentReport` now reports peak deceleration above 20 m; felt g ≈ deceleration + 1). Linear blend (current):
- `Kerbal 1` pod + `parachuteSingle`: full deploy at ~1,000 m / 152 m/s, peak **8.87 g** deceleration ~1 s in (7.25 g
  before plan 204's 1.65 deployed-drag fit), ~5 s to settle. Reference (`[P]`, reconstruction, 10 Hz): 140 m/s, peak **6.9 g** felt 3.4 s in at 87 m/s, ~8 s to settle.
- `Kerbal X` Mk1-3 pod + `parachuteLarge` (shield dropped): peak **6.15 g** deceleration (~7.2 felt) at 85 m/s, ~3 s to
  settle. Shipped game: **~11.25 g** felt (needle, one run), ~4 s.

Sweep of the deploy-weight exponent (`SetChuteOpeningExponent`, `DragCubeBlend.FullOpeningExponent`, default 1):
- Exponent 3 (before plan 204's fit): single peaks 4.38 g at 4.0 s / 89.5 m/s, matching the reference's timing. The large chute drops to 3.31 g, away from 11.25.
- Exponent 4.5: single peaks 4.77 g at 5.3 s, later than the reference.

The single's trace wants a late-rising area; the large's shipped reading wants a harsher one. No single curve fits
both, so the blend stays linear. **Needed:** a logged (≥ 10 Hz) shipped-game opening of `parachuteLarge` on the Mk1-3
pod. The needle reading may be off, or `parachuteLarge` may open differently.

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
