# Known bugs and deferred issues

Collected during implementation. Each entry names the plan/feature, the symptom, and any
diagnosis so far. Fix or triage when the relevant area is next touched.

Entries are marked with how much confidence to place in them:

- **[verified]** — read in the code, or observed in a log/profile during the session that recorded it.
- **[reported]** — carried from a plan doc or a sweep; plausible and cited, but not independently
  re-confirmed here. Verify before acting.
- **[blocked]** — diagnosed, but the fix needs information nobody has measured yet.

---

## Open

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

### Stock rocket loses radial batteries to ascent heating — [measured 2026-10-10, plan 128]

`AscentToOrbitReport(80000, 80, 15)` with the stock `Kerbal X`: at t = 110.6 s, 38.4 km and 1,093 m/s, both radial
"Z-400 Rechargeable Battery" parts (`maxTemp` 1200 K) overheated and were destroyed. The ascent was ordinary: a 15°
kick at 80 m/s, prograde hold, max Q 36 kPa, apoapsis 80 km reached at 40.9 km. With a 10° kick (steeper, slower low
down) the hottest part peaked at 66 % and nothing was lost.

A stock rocket flown a common way losing parts on the way up points at plan 070's [H] convective scale, or at how
exposed radial parts are, being too hot for ascent speeds. Plan 070 tuned against re-entry cases and one 13-part ascent
(64 %). Re-tune against this case with `ReentryRun`-style tracing of the battery's exposure and heat flux before
changing a scale.

*Plan 129 (budget measured, no defect found):* the Z-400 here is `ksp_r_largeBatteryPack` (20 kg, `maxTemp` 1200, no other thermal keys, so the 0.12 / 1.0 / 0.4 defaults). At 38.4 km, 1,093 m/s (Mach 3.31, density 0.0277 kg/m3) it has capacity 16,000 J/K, exposed 0.164 m2 of 1.366 m2, h = 4,535 W/m2K and a recovery temperature of 2,234 K against a flow total temperature of 865 K: about 1.46 MW in, 5 W radiated, conduction to its parent tank (Rockomax16, 240 W/K, link present) about -0.4 kW. Time constant C/(hA) is 21.5 s and it reaches 1200 K after 16.6 s at that flow. Mass, link, area and keys are as designed. The cause is the [H] recovery blend (070): over Mach 2..5 it moves toward the shock temperature, 2,234 K at Mach 3.3, which any light part with a limit under it and a small exposed area passes within seconds (also the ladder bay, tau 5 s). With the stagnation value (865 K) the battery would settle below its limit. Fixing it means changing the blend or the Mach band, which needs the `ReentryRun` cases re-checked live; `HeatBudget("battery")` in the harness reads the budget.

### A craft perched on a wall top is held there rigidly instead of tipping off — [measured 2026-10-10, plans 115/116]

To reproduce: stock `Crater Crawler`, then `PlaceOverFacility("Administration", 3)`. The craft lands balanced on the
building's raised parapet wall (`Administration/FacilityCollision/col_polySurface852`), belly on the wall top and
wheels hanging over both sides, 4.86 m above the building's ground collider:
- 0 of 10 wheels are loaded;
- the plan 044 rigid rest holds the CoM height on the support hit;
- the craft never tips or slides off as a real one balanced on a 0.5 m wall would.

**Correction.** Plan 115 recorded this as a stale resting surface. That was wrong. The facility census behind it cast
along the site transform's up, which is not local up there, so it missed the wall. Plan 116's probe diagnostics
(`VesselCollisionProbe.LastSupport`) show the support cast hitting the wall every frame.

The real gap is that the rigid rest has no tipping: it pins height and ignores the balance of the craft over the
contact.

The large "impacts" right after `PlaceOverFacility` (24–47 m/s, "nothing broke") from a 3 m drop are a teleport
artefact in the impact readout, not real falls.

### Shadow cost not measured outside the Editor — [measured 2026-10-10, plan 113]

Sun shadows (plan 113) cost 0.4–2.8 ms per frame in Editor play, in two on/off pairs on the pad; the Editor timing is
noisy. The plan's aim was ~1 ms. Measure in a player build (pad, runway, map view). If it is over, try a shorter
default distance or 2 cascades. The setting already turns shadows off.

### Quadtree terrain disk cache uses ~2× its byte cap on NTFS — [measured 2026-09-28, plan 058]

8,330 chunk files: 36.6 MB of data, 69 MB allocated (4,392-byte files take two 4 KiB clusters). The
500 MB cap counts data bytes. Fix if it matters: pack chunks into one file per coarse tile.

### Editor Mono heap reaches ~17–28 GB — Editor-side, not the game — [measured 2026-09-28]

Measured over MCP (`Profiler.GetMonoHeapSizeLong` / `GetMonoUsedSizeLong`, live = used after `GC.Collect`):

| State | Live | Heap |
|---|---|---|
| Fresh Editor, never entered Play, t = 348 s (444 collections so far) | 348 MB | 20.9 GB |
| Another fresh Editor, idle, t = 46 s | 993 MB (9.3 GB before the collect) | 16.5 GB |
| Same, LoadingScene done | 1.39 GB | 17.1 GB |
| Same, flight on the pad, 189 terrain chunks | 1.50 GB (native 3.5 GB, ≈ all GPU driver) | 18.7 GB |

So the game itself is ~1.5 GB live and a launch adds ~1.7 GB of heap; the peak is built **before Play**. Mono's
Boehm GC never returns heap to the OS, so the process keeps whatever peak garbage reached.

CORRECTION: earlier versions blamed first the 058 sampler garbage, then "a transient allocation during load".
The never-played Editor reading refutes both.

Likely cause (not yet proven per event): **domain reloads driven by the AI Assistant MCP bridge**
(`com.unity.ai.assistant` 2.19.0-pre.2). Editor.log for the 20.9 GB session shows 4 forced
"Reloading assemblies due to reload request … after forced synchronous recompile" (9–15 s each), each after an
MCP relay client connected (two client ids in one session), and 74 `AssetDatabase.Refresh()` calls — the
package's `GetConsoleLogs` tool refreshes on every call (`GetConsoleLogsTool.cs:67`), which turns into a
recompile + reload whenever synced DLLs or scripts changed. Forcing a reload from MCP kills the bridge (it lives
in the domain), so the per-reload heap cost has to be measured with a user-triggered reload: read the heap,
recompile once by hand, read it again.

Mitigations to try: fewer console reads from agents between edits; batch script/DLL changes so one reload
covers them; Editor restart when the heap is high. None of this affects a player build.

### Ascent drag — altitude residual — [open]

**Resolved (plan 048):** drag occlusion from attachment graph; cube label fallback; frame fix to
`VesselAeroSampler` (B⁻¹ to part velocity, B to cube force/torque).

**Residual:** a flameout altitude about 4.6 km low at nearly the right speed. The reference
figures are approximate (~), so this may be within their own uncertainty. Candidates, none measured:
drag area in the first 20 s (0.4–0.6 m² below Mach 0.8, where the stack is slow and drag matters
most for altitude), the reference's exact launch conditions, or gravity/thrust detail. Get an exact
reference altitude/speed-vs-time trace before tuning anything.

### Lifting-surface lift scale — [open after 049, still measuring]

*Plan 120 (2026-10-10):* body lift is built but ships off (`VesselAeroSampler.BodyLiftEnabled = false`). At either
scale tried, the stock plane could not hold a 15° climb (plan 120 Outcome). Its scale relative to wings depends on
this entry; turn it on once it is settled.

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

### Atmospheric density profile is too fat at altitude — [blocked]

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

Blocked on `Q-16-pressure-model`, which needs the hydrostatic relation integrated against the
install's real temperature curve. That needs `docs/observations/QUEUE.md` **run**, which needs a
human at the reference install. No plan currently owns this — it is orphaned between 027 (closed)
and the observation queue (unrun). Also flagged at `docs/plans/019-atmosphere-and-drag.md:342` and
`docs/16-atmosphere-data.md` §6.1.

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

### Editor: cannot attach a chute to the pod top on a loaded craft — [reported 2026-09-26], needs repro

The user could not add a parachute to the top of the pod in `orbit.craft` (a file written by the 051
writer). Ruled out:
- the file: `EditorAssemblyDraftCraftLoader` loads it with the real catalogue, and the pod's
  `node_stack_top` is not occupied in the draft;
- attach rules: the pod is `1,0,1,1,0`, the chute `1,0,0,1,0`, and both nodes are size 0.

So the block is in `PlacementController`'s snap path (`EvaluateCandidate`: 0.5 m snap radius, the
raycast target part, `IsNodeOccupied`, `AttachmentCompatibility`). A later session in the same
Editor did attach a chute to a pod top. Needs the exact steps: fresh load versus in-session, and
whether the ghost snaps at all. The per-click `[Periapsis.Move]` traces in `PlacementController`
stay until this is diagnosed; the per-frame snap logs were removed.

### Plan acceptance boxes left unchecked — [reported; narrowed by plan 109]

`docs/plans/029-rcs-translation-and-torque.md` still has four live-only boxes unticked: rotation thrusters leave a
measurable residual translation (no test found), smoke puffs at the firing thrusters, and the two flight-feel checks.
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

### Landing-leg visual compression exceeds the strut's stroke — [verified, plan 074 live check]

On the pad, Kerbal X's `landingLeg1-2` legs report 0.53 m compression of a 0.95 m suspension, but the deploy
clip's piston stroke is 0.49 m. The visual is capped at the stroke (piston fully home), so the sim's
suspension distance and the model's stroke disagree. Check the leg's suspension spec against the model.

---

This list holds open defects only; missing features and design gaps are plan stubs in `docs/plans/backlog/`. A
plan that fixes an entry deletes it here and names it on the plan's `**Fixes:**` line; the plan's Problem and Outcome
are the record. Entries fixed before 2026-10-09 are in git history
(`git log -S "<title>" -- docs/plans/known-bugs.md`).
