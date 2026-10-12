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

### Jet thrust ~2.2x at Mach 1 near sea level — [measured 2026-10-12, plan 175; no reference]

`Aeris 4A`, 2 × `turboFanEngine`, at 0.6 km: each 284 kN = 129.7 kN × jet scale 2.19 (velCurve 2.40 at Mach 1.00 ×
atmCurve 0.92); 1,149 kN total at Mach 2.55, 1.8 km. The curves are read as `[H]` (`sim/Resources/JetThrust.cs`: Mach on
the velCurve axis, plain product). A stock plane at Mach 2.5 at 1.8 km looks wrong; check the velCurve axis and
the product against a reference top speed before changing anything.

*Plan 177:* thrust cannot be judged alone. At 256 m/s, 500 m, the plane has 441 kN of thrust and 72 kN of drag
(reference drag 108 kN, `OBS-2026-10-11` §4.2). With the same thrust model the reference plane would accelerate hard
too, unless its drag rises steeply above Mach 0.73, where no reference reading exists. **Observation needed:** the
reference's whole-vessel drag and the per-engine thrust of the `Aeris 4A` at 500 m, AoA 0, at Mach 0.9 / 1.1 / 1.5 /
2.0 / 2.5. That separates "thrust too high" from "transonic drag too low".

### Main chute full-open jolt — [measured 2026-10-10, observation]

`Kerbal X` capsule (`mk1-3pod` + `parachuteLarge`), `DeorbitAndLandReport(30000)`: the canopy goes Deploying at
1.4 km and 140 m/s and reaches 6 m/s about 8 s later; the run's peak is **29.7 g**. The cube blend is linear in the
deploy fraction (`deploymentSpeed` 0.12 /s), so most of the DEPLOYED area arrives in the first second. No reference
reading; check the original's full-open deceleration before changing anything.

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

### Lift stall angle — [observation, 049]

The user reports lift peaking and falling off between 15° and 20° in the reference game. The shipped
`Default` lift curve peaks at sin α = 0.5 (30°, Cl 0.90), and the sampler evaluates it directly. If
the stall is earlier in the game, some step between AoA and the curve differs from this reading.
Needs a measurement, not a curve edit.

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

### Stored pressure curve not confirmed against the reference — [observation pending, plan 146]

`StockAtmosphere` samples the install's pressure-against-altitude curve (`docs/16` §5.5; plan 146 fixed the old
scale-height profile and re-tuned plan 070's heating). Still open: confirm in the reference install that the original
reads this curve (`Q-16-pressure-model`, three readings, P1).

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

### Smaller code-level wrongness — [reported]

| Location | Issue |
|---|---|
| `docs/02-mu-model-container.md` §10 item 5 | **182 of 680** non-uniformly-scaled `.mu` objects can be silently scaled along a permuted axis — two readings of the 11th transform float fit every byte and agree only where scale is uniform. No error is raised. |

### Windows-only code paths (ADR-015) — [audit, plan 188; none fixed]

Found by grepping `unity/Assets/Periapsis`, `sim/`, `data/`, `tools/` for P/Invoke, `UNITY_STANDALONE_WIN`, registry,
`%LOCALAPPDATA%`, hardcoded `\`/drive paths and `.ps1`. Code that already has all three branches (`UnityCachePathProvider`,
`ContentRootService.cs:141`) is not listed. `sim/`, `data/` and `tools/` have no Windows-only code.

| Location | Issue |
|---|---|
| `docs/analysis-tools/census.ps1`, `mudump.ps1`, `muskel.ps1`, `muvocab.ps1` | PowerShell only, no `.sh` counterpart (PowerShell 7 runs on macOS/Linux, but ADR-015 asks for a pair). |
| `README.md:43`, `docs/TESTING.md:122-123` | Document only the `powershell -File unity/sync-plugins.ps1` invocation; the `.sh` twin exists but TESTING.md does not name it. |
| `unity/…/GameSaveService.cs:13,26,35` | Docs and name `%LOCALAPPDATA%/Periapsis/Saves/`; code uses `SpecialFolder.LocalApplicationData`, which resolves to `~/.local/share` on Linux and macOS (Unity), so saves land somewhere the docs do not say. Not checked live there. |
| `unity/…/ContentRootService.cs:158-162` | The `#else` fallback of `UnityCachePathProvider` uses `LocalApplicationData`; harmless, but the cache dir differs from the save dir convention on macOS/Linux (`~/Library/Caches`, `XDG_CACHE_HOME` vs `~/.local/share` for saves). |
| `unity/…/BootArguments.cs:10`, `docs/TESTING.md:73` | Documented as `Periapsis.exe -craft ...`; macOS/Linux executables have no `.exe` (doc wording only). |
| `unity/…/DemoFreePlayHost.cs:1653` | Flight log in `persistentDataPath`; the path differs per OS, and TESTING.md names no per-OS location. |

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

### Facility prewarm covers only the default tier — [verified]

Plan 037's prewarm (`LoadingSceneManager.RunFacilityPrewarmPhase`) builds templates for **tier-3** facilities and
every connector piece only. A hub entered with `facilityTier` other than 3, or a session that never ran the
LoadingScene (an in-Editor direct launch into a scene), builds those nodes through the cold path, which parses
`sharedassets9` on demand. Measure with `PeriapsisHarness.DescribeSiteBuild()` (warm/cold counts).

---

This list holds open defects only; missing features and design gaps are plan stubs in `docs/plans/backlog/`. A
plan that fixes an entry deletes it here and names it on the plan's `**Fixes:**` line; the plan's Problem and Outcome
are the record. Entries fixed before 2026-10-09 are in git history
(`git log -S "<title>" -- docs/plans/known-bugs.md`).
