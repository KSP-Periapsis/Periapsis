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
