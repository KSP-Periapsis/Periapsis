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

### Stock craft vessel names show as `#autoLOC_…` keys — [seen 2026-10-09, plan 094 review]

Stock `.craft` files name the ship with a localisation key (`ship = #autoLOC_501252` for the Two-Stage Lander), and the
vessel takes it verbatim: `DescribeVessels` and the staging readout show `#autoLOC_501252`. Needs the install's
localisation table (or the file name as a fallback).

### A rocket on the pad rests by AftClearance, its pieces by their spheres — [measured 2026-10-09, plan 087 review]

Stock `Kerbal X` on the pad: the primary is held at `PadRestBodyFixedPosition` = deck + `AftClearance` (11.45 m),
set once at spawn from part origins and aft extents, clamps included. Its own collision-sphere clearance
(`LowestPointBelowComMetres`) is 10.09 m while clamped, 8.69 m after the clamps release and 9.12 m after the first
booster pair drops. The rocket therefore stands about 2.3 m higher than its geometry needs, and never settles after a
zero-throttle release. A piece split from it rests on the deck by its own spheres (plan 087), so a booster dropped on
the pad still moves 4.57 m down on screen (`PartJumpReport`). The fix is one rest rule for both. Either the primary
re-measures its sphere clearance when its parts change, or pieces inherit the primary's offset. Check plan 080's
display residual (`PartVesselRenderer`) before choosing, because it compensates `AftClearance` on screen. Readout:
`PeriapsisHarness.DescribeVesselRest`.

*Plan 093 (2026-10-09):* `AftClearance` read raw config nodes, so an LV-T45 reached 5.74 m below its origin instead of
0.72 m. With nodes in metres Kerbal X's `AftClearance` is 7.85 m (sphere clearance 10.09 clamped, 8.69 released), and
the dropped booster pair moves 1.01 m down instead of 4.57 m. The one-rest-rule fix is still open.

### Release leaves a few centimetres of tilt — [measured 2026-10-08, plan 080 review]

At clamp release (zero throttle) the parts of the rocket move up to 0.08 m: the pod one way, the booster
engines the other, so a small attitude change, not a placement error. Not investigated.

### Large radial decoupler draws magenta and without its plate — [verified 2026-10-08, plan 079 review]

`radialDecoupler1-2` (`decouplerRadialHDM/model.mu`) renders only its rod assembly, in the magenta
missing-shader colour, before and after plan 079 (captures `unity/Temp/captures/079/sheets/radialDecoupler1-2.png`).
The plate `base` is missing. Its mesh follows the 28 unexplained bytes after `base`'s transform (`02` §8.9),
so it is likely not extracted. Six of these are on stock `Kerbal X`. `OBS-2026-10-08` describes what it should
look like.

### Skinned meshes get the whole material array — [verified 2026-10-08, plan 079 review]

The launch clamp's `hose` is a tag-9 skinned mesh with no tag-8 renderer, so `MaterialIndices` is null and
`PartLoader.SelectRendererMaterials` gives it every material in the file (`launchclamp, truss`). Unity draws its
single submesh once per extra material, so the hose is drawn a second time with the truss's cutout texture.
Whether tag 9 carries its own material index is not decoded (`02` §8.12). Check the other tag-9 models before
choosing a fallback such as "material 0 only".

### Relaunching several craft in one play session leaves later craft as placeholder cubes — [observed 2026-10-08, plan 079 review]

In one play session the harness launched in turn: `Kerbal X` ×3 (`LaunchStock`), `unity/clamp-test.craft`
(`Launch`), and `ComSat Lx`. The last two came up with every part as a `PartPlaceholder_N` cube and no part
presenters. The engine was not recognised either: `Craft diag ... thrust=0.0N`. `PartRegistry.LoadPart` loaded
each of those parts fine when called directly, and no "Failed to load part" warning was logged. A fresh play
mode launched both craft normally. *2026-10-09 (plan 089 review):* two launches in one play session (`Kerbal X`, then
`ComSat Lx`) both came up with real parts (0 placeholders, 18 clones). Not reproduced with two; needs the full five. Not investigated; suspect `PartVesselRenderer`'s registry reference across
the in-flight relaunch. A harness-only path, or reachable from the UI's revert/relaunch, is unknown.

### The sun disc disappears when the camera zooms close to the craft — [reported 2026-10-08, owner]

In flight, zooming the camera in on the vessel makes the drawn sun vanish; it is back when zoomed out. Not
investigated. First suspects: the close-up camera's far clip (the sun's display position is far beyond it
when the camera hugs the craft), or `BodyRenderer`'s LOD/visibility culling of the star at close tiers.
Lighting itself is unaffected (the directional light is aimed from inertial positions, not from the sun's
mesh).

### The panel tracking angle is never wrapped — [seen 2026-10-08, plan 077]

`PanelTrackingState` keeps `CurrentAngleRadians` unwrapped (read 630° for an effective −90°). Harmless
now (the renderer uses the facing direction, not the angle), but it grows without bound.

### UPCOMING FEATURE: shadows on the ground (and craft on craft) — [requested 2026-10-08, owner]

Nothing casts a shadow yet. The sun light has shadows switched off on purpose (`BodyRenderer`:
planet-scale meshes self-shadowed as crawling cascade acne on 7 km facets). Ground shadows need their own
plan: shadows only for craft and close-range terrain and facility meshes (shadow distance in metres around
the camera, or a separate shadow-casting light, or culling layers), never the planet-scale meshes; check
the near/far clip and the floating-origin scale so cascades are stable; settings toggle under plan 032c's
graphics quality.

### Planes lift off only at ~200 m/s and pitch up into a stall near 10 km — [measured 2026-10-09, plan 091 review]

Stock `Aeris 4A`, full throttle, `ClimbReport` (SAS on, pitch held 15-25°): lift-off at ~200 m/s, a very fast take-off
for a light plane, and above ~10 km it pitched up past the hold to 75° and stalled into a nose-high descent. Thrust and
air were ample at the time (270 kN, air supply ~18× demand). Both point at lift magnitude and the centre of lift (see
"Lifting-surface lift scale" below, plan 049), not the engines.

### Two quick stage presses can leave the primary as a dropped stage — [reported 2026-10-07, plan 077 review]

A stage press queued before the session was ready, then a second press, gave two decouples in quick
succession (49 → 42 → 30 tanks). Afterwards the primary vessel had no EC pool and only LiquidFuel/Oxidizer,
which looks like a booster, not the command pod. A single press decoupled cleanly and kept the pod as primary.
Seen twice through `PressStage`; not reproduced deliberately.

*Plan 083 (2026-10-09):* measured on stock `Kerbal X`. Presses are not lost or merged: two presses one frame apart
fired stage 7 and then stage 6, the pod stayed on vessel 0, and its EC stayed. Before 083 the stage press deleted every
tank whose `istg` was above the new counter, attached or not. That is the only mechanism found that empties tanks on a
vessel that keeps their part, and 083 removed it. The 49 → 42 → 30 counts do not match Kerbal X's stage groups, so the
report itself is still unexplained. Close this entry if it does not recur.

### One unexplained `Periapsis.Data.Tests` failure — [reported 2026-10-07, plan 077 review]

The first data-test run of the 077 review reported 1 failure of 675; the next five runs, before and after
the review's changes, all passed and the failing test's name was not captured. The new 077 settings tests use
unique temp files, so they are unlikely causes. If it recurs, capture the test name
(`dotnet test --logger "console;verbosity=normal"`) before re-running.

### Plan 076 deferred — electric charge items not built — [recorded 2026-10-07, plan 076]

Plan 076 closed with these open (task doc has the detail): HUD EC readout; part-window generation/draw lines;
`DeployAnimationPresenter` rendering the sim's tracking angle (visual and generation can disagree); tracking
angles not saved in flight saves; light on/off action and draw (lights currently draw nothing); ~~ion engines
on EC~~ (done 2026-10-09, plan 082); ~~rover motor draw~~ (done 2026-10-08 on the 077
branch, with the empty-pool cutoff for wheels and rover drive); the unmanned-unpowered control-loss rule
(ticked in 076 but never enforced); fuel cells, drills/ISRU, lab and
probe hibernation toggles; the per-step EC benchmark (the step still allocates, because the inventory is
immutable); live checks of unfocused catch-up, EC save/load and empty-probe control loss.

### Crew and EVA: deferred limits — [design gaps, plan 071]

- Control can only move to vessels inside the physics bubble (2.5 km); no tracking-view switching.
- No interiors, portraits, experience or traits; roles only colour the suit.
- The person outside and flags are primitive stand-ins (never the install's models); a proper model is an art task.
- No EVA chute, ladders or grabbing; a person cannot hold on to a moving vessel.
- The part catalogue's `kerbalEVA` entry declares no seats, so `DescribeCrew` shows "1/0 seats" for a person outside (cosmetic).
- Flight has no part right-click menu; EVA buttons live in the crew panel.

### Re-entry: an unshielded stack tumbles broadside and burns whole — [measured 2026-10-04, plan 070]

Pod + FL-T400 + LV-T30, engine first: at 3200 m/s, -10 deg and at 2600 m/s, -5 deg the stack holds
engine-first for 15-40 s, then turns broadside (89 deg off retrograde, stability assist on), and the pod,
whose limit is lowest (1200 K), overheats first, then the engine, then the tank: a total loss in both
cases (070 Outcome). Plan 070 expected the engine/tank to go and the pod to survive. The overheat path
itself works (one batch per step, survivors keep flying between losses); the gap is aerodynamic — no
part of this stack is a heat shield, and nothing holds it engine-first. Revisit with ablation (070
Future 1) and once the atmosphere profile above is settled.

### No belly landing: gear can only retract while unloaded — [verified 2026-10-05, plan 072c]

With every contact element retracted, a landed craft falls back to the legacy surface hold, which assumes
a nose-up rocket: an upright plane retracting its gear on the runway ended 7.8 m up, standing on its tail,
and stayed there after re-extending ("out of probe range"). 072c therefore refuses to retract gear or legs
that carry load ("carrying load"; G reports "gear is carrying load"). A real fix is hull contact for a
landed craft without gear.

### Rigid-part graze recorded as an impact on every frame for an SPH rover — [verified 2026-10-03, plan 069]

Driving the owner's `rover.craft` (fuel-tank body on four `roverWheel1`) the contact path's rigid-touch
check fires on every frame (11,694 of 11,694 frames of a 2,400 m drive), each recorded as a
`LastImpact` that breaks nothing (peak 0.73 m/s while riding the runway slab, 0.01-0.05 m/s on terrain).
The fuel tank's bounding sphere reaches below the wheels' contact plane, and the rigid clearance is taken
against the terrain contact radius, not the slab the wheels ride. Harmless so far (nothing approaches a
part's tolerance) but it runs the impact cascade every step and makes `LastImpact` useless as a
"did it hit something" signal; `DriveRunwayReport` counts these separately as grazes. The Prospector
Rover records none.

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

### Body lift from drag cubes not implemented — [design gap, 049]

`Physics.cfg` ships a `BodyLift` curve set and `bodyLiftMultiplier = 18` ("lift from
non-lifting/control-surface parts"), and the user reports that bodies do lift in the reference game.
`DragCubeSampler` produces pure drag. Tanks, fuselages and nose cones therefore make no lift.
Needed for spaceplanes and for realistic high-AoA rocket behaviour. Own plan.

### Lift stall angle — [observation, 049]

The user reports lift peaking and falling off between 15° and 20° in the reference game. The shipped
`Default` lift curve peaks at sin α = 0.5 (30°, Cl 0.90), and the sampler evaluates it directly. If
the stall is earlier in the game, some step between AoA and the curve differs from this reading.
Needs a measurement, not a curve edit.

### Rotor/propeller blades make no lift — [design gap, 049]

6 stock blades name `liftingSurfaceCurve = Custom` with inline curves. The reader keeps the name and
the sampler skips surfaces whose curve set `Physics.cfg` does not define, so these make no lift.

**Follow-up (not in 049):** no mid-air spawn for a glider lift-vs-weight test. File for when an
air-spawn point exists.

### Drag-cube label ignores deployment state — [design gap, 048]

Parts whose cubes are deployment states (`RETRACTED;EXTENDED_A;…`, `A;B`, `0;1`, …) always use one
fixed label: the retracted/packed one if there is one, otherwise the first stored label. That applies
to 89 of 491 resolved part entries. Deployed solar panels, antennas, gear and similar keep their
stowed drag. `Fairing;Clean` is handled: `Fairing` when a part hangs off the fairing node, else
`Clean`. Fix when parts have animation/deploy state in the sim.

**Narrowed by plan 050:** the five `ModuleParachute` parts now fly the cube of their deployment state
(`PACKED` / `SEMIDEPLOYED` / `DEPLOYED`, blended across transitions) through
`VesselDragOcclusion.CubeOverrides`. Everything else in the 89 is still open.

### Normal maps show no visible surface detail — [open, reported 2026-09-27 after plan 055]

Radiator panels (and presumably every bumped part) look flat. The data side checks out: the radiator
material (old-format index 3) names `radPanel_N_NRM.dds`; that texture passes the per-pixel unit-normal
test (65/65 bump textures, docs/02 §7.2); `MaterialBuilder` repacks it to (A, G, B, 1) and enables
`_NORMALMAP`; part meshes now get `RecalculateTangents`. The live material was never inspected. Next step:
in a running scene, read a bumped renderer's material (keywords, `_BumpMap` bound, `_BumpScale`) and
the mesh's tangent count, and read back the repacked texture. The suspects, in order: (1) the repack
(Blit/ReadPixels orientation or the channel swap), (2) tangents, (3) Standard material setup, e.g. a
missing keyword refresh on runtime materials. Swap in a known test normal map to separate (1) from (2–3).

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

**Residual:** a drag gap of ~1.57x (6.52² / 5.2²). Ranked candidates:
1. **Face/axis mapping (`docs/09` Q5a) — lead.** Sampled exactly as flight samples it (body-frame
   parts, identity orientation), the pod + deployed Mk16 at terminal speed gives **8,771 N along the
   stack axis and 11,874 N / 11,868 N sideways**. A canopy should present its largest area to axial
   flow, so this is backwards. If the axial reading took the sideways value, drag would rise ~1.35x
   and the descent would land near 5.6 m/s. Not patched: it touches every part's drag, including
   the 048 ascent reference.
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

### Chute canopy not drawn — [plan 054 built; open until the user confirms in flight]

The sim deploys chutes; Unity draws the part's packed model throughout. No canopy mesh or animation.
The user wants it soon: the canopy is information, not decoration. It is how the player sees that the
chute is out and working (semi-deployed vs fully deployed vs cut).

**Plan 054:** `ChuteCanopyPresenter` hides the cap and shows the canopy from semi-deploy until cut,
scales it with the model's own `semiDeploy*`/`fullyDeploy*` clips sampled at `DeployFraction`, and
turns it to trail along the surface-relative airflow (canopy local +Z, from the chute dump: the axis
the clips stretch). Open points: the airflow sign and `invertCanopy` (unapplied, meaning unknown)
are unconfirmed until seen in flight.

**Rigging lines drew solid (user, 2026-09-27):** every part material was built opaque. The Mk1's
material is old-format shader index 9, now decoded as main texture + normal map + cutoff 0.5
(`docs/02` §7.2) and rendered alpha-tested. Named `KSP/Alpha/Cutoff*` materials (23 refs) take the
same path. The other four chutes' canopy textures carry no alpha under their UVs, so they stay opaque.

Scope (moved to plan 054 when 053 became mass units):
- identify the canopy transform and the deploy animation clips in the chute `.mu` files, by dumping
  the candidates and asking the user, not by inference (memory: dump assets for visual ID);
- drive visibility and scale/animation from `ParachuteState` (phase + `DeployFraction`) already on
  the vessel record;
- orient the canopy into the airflow;
- hide it on cut.

052's HUD tint (armed yellow / open green / cut red) is the stopgap.

### Chute heating and destruction not modelled — [deferred, 050]

`chuteMaxTemp`, `machHeatMultBase` and the other heat keys are not read. A chute opened at any speed
survives.

**Plan 070 update:** the chute *part* now heats like any other part, against its own `maxTemp`
(`parachuteSingle`: 2500 K), and can overheat and be destroyed. The canopy-specific keys are still unread,
so a deployed canopy has no separate limit; this entry stays open for that (070 Future 5).

### Space-centre buildings and ground have no collision — [verified], expected for 036d

`docs/plans/036d-space-center-site-build.md` §"Not built": the 425 `MeshCollider`, 173 `BoxCollider`,
and 73 `CapsuleCollider` components on the 33 tier prefabs (`docs/17` §8.3) are not instantiated.
A vessel can fly through the assembly building. The plan is explicit that this is a known limitation
of the first iteration: *"Adding them is new reverse-engineering, not implementation."* Recorded here
so it is not diagnosed as a regression.

**Additional symptom (plan 041):** a wheeled rover parked on the KSC runway/surrounding terrain
does not sit — wheels slip and vehicle drifts freely as if in a bathtub, because the runway surface
beneath it has no collider. This affects rover behaviour identically to the buildings: the entire
site geometry (paved connectors, launchpad, runway, terrain splat meshes) is rendered but carries
zero colliders. Ground-level physics contacts land only on the terrain clipmap generated by
`BodyRenderer` (which *does* have collision via `FlightGroundCollider`), but that clipmap only covers
the immediate vicinity of the primary vessel's CoM and stops outside the space-centre footprint.
Until the 33 site prefabs get colliders, any craft within ~50 m of the hub will exhibit floaty/slidy
behaviour rather than firm grip. Not fixable without either decoding collider data from the
reference install or hand-authoring approximations. Deferred per the original plan scope.

**Plan 068 update:** wheels and legs no longer depend on any Unity collider. Each element probes the
ground in the sim (`GroundProbe`: terrain heightfield plus the pad deck plane), so the runway, the pad
deck and open terrain hold a rover with real grip. `FlightGroundCollider` is now unused (plan 068
Future 1). Building roofs and other facility geometry are still uncollided: a wheel on a roof is held
only by the rigid collision spheres (plan 062).

**Plan 069 update:** the runway is drivable ground end to end. Its six slabs
(`End09/End27/Section1-4_Mesh`), the 0.5 m runway box slab (`col_box_Plane`) and the ground fillers are
ground-tagged, so the rigid sweep no longer hits their edges as walls; each wheel/leg is raycast against
ground-tagged colliders and rides the slab (preferred over the terrain within 0.15 m). Measured along the
whole strip: the slab tops are **0.03-0.05 m under the terrain heightfield** on every frame, and every
section joint is crossed at 19-28 m/s with peak pitch 0.5 deg (plan 069 Outcome). The 0.43 m step and
1.7 m section spread quoted in the plan's Problem were readings against the pre-066 site placement; with
066's decal they no longer reproduce. Roofs remain uncollided for wheels (plan 069 Future 1).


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

### Space-centre buildings rendered in bind pose — [reported], expected for 036d

12 facility prefabs carry `SkinnedMeshRenderer` components with `m_BindPose` element order undetermined
(`docs/14` §7.19.9, `docs/20` §12 item 7). They render in their rest pose rather than animated.
This is expected until skeletal animation is implemented.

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

### Surface-mode slope grip does not hold — [reported], undiagnosed

`docs/plans/007-surface-character-and-gravity.md:272`. `SurfaceCharacter` cancels the tangential
component of `_fallVelocity` against the collision normal within `grippedSlopeLimitDegrees` (45°),
but confirmed-in-Editor testing still shows creep on shallow inclines. **Root cause never found.**
Candidates listed: `OnControllerColliderHit` reporting a normal from a different collision than the
grip check assumes; the two-`Move()`-call split reintroducing a small uncancelled slide; or the
per-step correction simply being too weak. Accepted for Milestone 1 and explicitly deprioritised by
the user. Future Enhancement 8 in the same file carries an unexecuted redesign.

### Vessel–vessel collision is a bounding sphere, not part geometry — [reported]

`docs/plans/023c-docking-and-translation-rcs.md:138` and `sim/Physics/VesselActivationRanges.cs:8`
(*"collision used while more than one vessel is unpacked. **Not part colliders.**"*). Orbit
unpack/pack (200 m / 350 m) resolves sphere collisions, so two long docks can pass through each
other, or a small probe can bounce off a sphere far larger than the target's visible hull. Part mesh
colliders are Future Enhancement 1.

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

### Plan acceptance boxes left unchecked — [reported]

051 corrected the stale status lines (see the plans' own headers). Three items are not status-line
edits and need someone to check the behaviour first:

- `docs/plans/029-rcs-translation-and-torque.md` — marked COMPLETE with acceptance boxes unchecked.
- `docs/plans/028-orbit-line-visibility.md` — marked FIXED with 3 of 4 acceptance boxes unchecked.
- `docs/14-planetary-scene-data.md` §8 item 0 — still states a withdrawn premise;
  `docs/07-architecture-decisions.md:234` carries the correction.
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

### Craft resting on its hull plus one wheel explodes on the pad (100–240 m/s impacts) — [verified 2026-10-06]

The owner's `sandbox-23/Ships/VAB/test.craft` (pod, tank, four panels, `miniLandingLeg`, `landingLeg1-2`,
`landingLeg1`, a side-mounted `SmallGearBay`) launched on the pad with its legs retracted. These are the new
launch defaults: legs retracted, gear extended. It tips over (161°) and is destroyed by UT 1.6–2.8 s with
reported part impact speeds of 79–242 m/s, from rest. The same craft with its legs saved deployed also tips
(98°, the legs are mounted at odd angles) but survives. So the trigger is ground contact carried by the hull
spheres plus a single wheel, and the impact speeds are solver output, not real motion. Repro: launch that craft
on the pad and call `PeriapsisHarness.DescribeImpact()`. Not caused by the deploy-state change, which only
exposed it.

### Gear spotlight flare quads render as opaque planes — [verified, plan 074 live check]

`GearMedium` and `SmallGearBay` carry a `Flare` child of `Lamp` whose material (`Flare`) loads with the
standard opaque shader, so a large brown/black quad shows beside the gear whether the light is on or not
(visible in plan 074's `part-gearM-*` / `part-bay-1` captures). Not an animation defect; the lights are
`ModuleLight` (out of 074's scope). Needs an asset dump and an owner decision on how flare materials load.

### Engine gimbal rest rotations are cached per vessel by transform name — [verified, plan 074 review]

Same pattern plan 074 fixed for wheels (`WheelRestKey`): `_gimbalRestRotations` is keyed by
`GimbalTransformName` alone, so two engine types on one vessel that share a gimbal transform name with
different authored rest rotations both use the first one captured. Key it by part type + name.

### Landing-leg visual compression exceeds the strut's stroke — [verified, plan 074 live check]

On the pad, Kerbal X's `landingLeg1-2` legs report 0.53 m compression of a 0.95 m suspension, but the deploy
clip's piston stroke is 0.49 m. The visual is capped at the stroke (piston fully home), so the sim's
suspension distance and the model's stroke disagree. Check the leg's suspension spec against the model.

### Visible sun tracking disagrees with generation's body +Y approximation — [reported, plan 074 Block D]

Deploy animation presenters track the sun visually (radiators rotate their `pivotName` toward the
snapshot's sun direction; panels once the owner picks their pivot, docs/21 §6.1), but the
electrical generation estimate still uses the body +Y approximation (plan 072c). A panel that
visually faces the sun may not generate at its tracked-normal maximum. Future 2: generation from
each panel's tracked normal instead of body +Y.

---

This list holds open entries only. A plan that fixes one deletes it here and names it on the plan's
`**Fixes:**` line; the plan's Problem and Outcome are the record. Entries fixed before 2026-10-09 are in git history
(`git log -S "<title>" -- docs/plans/known-bugs.md`).
