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

### "Orbit pair" spawns one craft and sets no target — [verified 2026-10-07, found reviewing plan 077]

`DemoFreePlayHost.SpawnOrbitalDockingPair` is documented as "two copies of dock.craft … second already
targeted", but it calls `TrySpawnSingleCraftOrbital` and, with no `dock.craft` in the active game, falls back
to the selected craft. Live: after "orbit pair" the Docking tool read "no target" until "place target" was
pressed, then "vessel 1, 30 m". Not changed by plan 077 (the tool calls the same method the old HUD button
did); the doc comment or the fixture needs to be made true.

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

### An undocked piece is named "-debris" — [verified 2026-10-05, plan 072b]

"Undock here" reuses `World.DecouplerSplit`, which names every split-off piece `<name>-debris`. A real
undock should keep the other vessel's own name; the dock merge does not keep it today.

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

## Resolved

### Parts without `rescaleFactor` drew at 80% size and mated off their nodes in the editor — [fixed 2026-10-09, plan 093]

Attach nodes are config × `scale` × `rescaleFactor` (absent 1.25), 1,028/1,037 stock craft joints; models are drawn at
`rescaleFactor`. LV-T30/T45, RAPIER, RV-105, Mk16 chute and the rest are full size and mate on their nodes.

### Jet engines had no spool-up; multi-mode engines used their first mode only — [fixed 2026-10-09, plan 092]

Engines with `engineAccelerationSpeed`/`engineDecelerationSpeed` now follow the throttle as a first-order lag ([H]), and
two-mode engines (`MultiModeEngine`: afterburning turbojet, RAPIER) switch by hand and automatically. Live: Ravenspear
spool and afterburner, RAPIER closed cycle in vacuum (plan 092 Outcome).

### Jet engines starved within seconds: intake air was never produced — [fixed 2026-10-09, plan 091]

Intakes gather `K · area · ρ · (airspeed + intakeSpeed) · machCurve(Mach)` units/s `[H]` (K = 120), jets burn fuel at
their own Isp (`ignoreForIsp`) and follow `velCurve`/`atmCurve`. Live: `Aeris 4A` takes off and climbs to 10 km.

### The two boosters of a pair were pushed apart unevenly — [fixed 2026-10-09, plan 090]

Bounding-sphere push-out teleported just-split pieces, resolved one by one against a primary the previous piece had
moved; pieces broken on landing were stamped with the world clock and slid ~3.4 m. Live, `Kerbal X`'s first pair now
lands as mirror images (every piece pair 0.00 m apart in pad distance).

### SPH planes thrust along their roof, not their nose — [fixed 2026-10-09, plan 089]

Thrust now follows the active engines' own +Y (`ActiveEngines.ThrustAxisBody`), and pitch/yaw/roll, SAS holds and the
navball use a control frame from the command part (`ControlFrames`). Live: `Aeris 4A` accelerates at 13 m/s² along the
strip on 3/3 gear; navball heading 90.0, pitch 0.4.

### SPH planes flipped onto their backs a few seconds after a runway launch — [fixed 2026-10-09, plan 089]

Present on `main` after 088: level at spawn, tilt 179° 16 s later in the live loop (088's synchronous `SettleReport`
never showed it). The host stepped the sim through the long scene-load frames before the site's colliders existed; the
plane settled on the terrain under the runway, then was pushed out of the slab when its collider appeared. Site launches
now wait for `FacilityCollisionReady` (capped at 20 s).

### Facility sweep placed collision spheres in the wrong frame — [fixed 2026-10-09, plan 089]

`VesselCollisionProbe` now converts `CentreBodyMetres` (assembly frame) with `CraftAssembly.AssemblyToBodyPosition`
before the attitude, at all three sites. Re-run: rover drive on the runway (45.3 m straight, 4/4 wheels) and a 10 m drop
onto the VAB roof (rests 0.24 m clear, nothing broken). The field is still misnamed.

### Craft launched on the runway spawned tumbled or on their side — [fixed 2026-10-09, plan 088]

The runway seed pointed assembly +Y down the strip. That axis is a VAB craft's nose and an SPH craft's roof. A
runway spawn now puts the craft's own up (assembly +Y, or its wheels' consensus down when that is more than 30° off)
radial and its rolling direction along the strip, with the same aft clearance as the pad. Live: `Aeris 4A` 0.71°
on 3/3 gear, `Prospector Rover` 0.11°, `Two-Stage Lander` 0.00° on 4/4 legs, `M2X Stork` 0.17° on its tail.

### Boosters dropped on the pad fell through the deck, about 9 m — [fixed 2026-10-09, plan 087]

Debris touchdown and the surface hold read the terrain only. They now read the pad deck inside its 10 m footprint, as
the primary does. Live on `Kerbal X`, a booster inside the footprint rests on the deck (CoM above the deck = its own
clearance, 4.18 m) instead of 9.43 m lower. The remaining 4.57 m on-screen drop is the rest-rule mismatch in Open.

### Same-stage tanks drained one after another, not evenly — [fixed 2026-10-09, plan 086]

Within a feed set, tanks of one stage now drain together, each in proportion to what it holds. Live on `Kerbal X`:
the six stage-6 tanks read 0.3970 full each after 8 s and all emptied on the same step; stage 5 was untouched until
then. Nose drift with SAS off over that burn was 0.07°.

### The HUD stage fuel bar summed every tank, not the current stage's — [fixed 2026-10-09, plan 085]

The bar beside the lit row now reads the tank group that drops next (highest istg in the engines' feed set). It
falls to 0 when that group is dry and jumps to the next group's level after staging. Live on `Kerbal X`: 0.271 at
10 s against stage-6 LF 0.270.

### Fuel lines did nothing; asparagus boosters burned out together — [fixed 2026-10-09, plan 084]

Feed sections were cut at decouplers and never rejoined, and the fuel-line target (`PARTDATA tgt`) was dropped by the
editor draft. Live on `Kerbal X` after 084, the outer pair empties first and the core stays full.

### Staging deleted the fuel of dropped pieces and of mis-staged attached tanks — [fixed 2026-10-09, plan 083]

`Staging.ActivateStage` jettisoned tanks by stage number before the decoupler split ran. Every dropped booster
arrived with `tanks=0`, and fuel vanished from the game. The stage press now drops only unowned tanks by number;
owned tanks leave with their part. Live on `Kerbal X`: LF/Ox summed over all vessels is unchanged across four
presses, and each booster carries its 6 tanks.

### The stock ion probe did not spawn; ion engines had no EC path — [fixed 2026-10-09, plan 082]

`BuildPropellantMix` gave EC (density 0) a zero mass fraction and `SimpleThruster` threw. Zero-density propellants
now leave the mass mix. The thruster carries EC per kg (`ratio_EC / Σ ratio·density`, 180 for `ionEngine`), and
`StepPool` bills burning electric engines. A group burns only when the pool holds the step's cost. Live: 4.856
xenon and 8.76 EC/s over 10 s at 1998.6 N. On RTG power alone with the battery flat, it fires 8 of 50 steps (17%).

### "EC readout halves overnight" was the sweep's own reset — [settled 2026-10-09, plan 082]

`EcSunSweep` reset the pool to half whenever a chunk ended full, and printed the reset value as the next reading.
On `Kerbal X` in orbit every chunk is now marked `[RESET: pool hit full, set to 475.00]`, and no charge is lost in
shadow. Not a sim bug. (That run also showed 3.0 EC/s in shadow: the three attached launch clamps, which generate
by design. The harness put a clamped craft in orbit.)

### Most stock craft did not load into the editor; old engines gave no thrust — [fixed 2026-10-09, plan 081]

Stock `attN`/`srfN` ids carry a geometry tail the editor loader kept, and the catalogue skipped `zDeprecated`, which
old stock craft still name (`RCSBlock`, `liquidEngine1-2`, `engineLargeSkipper`, …). Parents now come from `link`
in parent-first order, and deprecated parts resolve but are never listed. 12 → 43 of 59 stock craft load. The other
16 name M2X/M3X parts that are not in the install. `Kerbal X` launch TWR 0.72 → 2.09; `GDLV3`'s Skipper 650 kN.

### Released launch clamps stand 5.4 m too high and mirrored across the craft — [fixed 2026-10-08, plan 080]

Two causes. The sim placed split pieces with an unmirrored body offset while the vessel root draws the body frame
with X negated (`docs/23` §1.2), and the renderer re-measured the ground residual for every rebuilt vessel, so the
rocket dropped 2.0 m and each clamp rose 3.8 m at release. Split placement now uses
`CraftAssembly.AssemblyOffsetToDrawnBody`, the residual follows the parts, and a released clamp unfolds every
frame against the ground with every vessel ignored by its probe. Max on-screen jump at release 6.77 m → 0.08 m.

### Launch clamp head and arm loaded on the wrong side of the hull — [fixed 2026-10-08, plan 079]

**Cause:** the model loader, not a frame conversion. `MuMeshExtractor` read tag-8 `N == 0` renderers as
16 bytes and the tag-2 trailer as 5 bytes. `02` §8.8.1 and §8.10 had corrected these to 12 and 1. The extra
bytes swallowed tag-1 close markers. In the clamp, `base` (the head) was never closed, so the arm, hose,
anchor and tower became its children and took its 90° turn and −1.116 m offset.

**Scope:** 11 of 702 models had a wrong tree, 9 visibly. Among them, the Poodle's and the Puff's thrust
transforms pointed sideways.

**Fix:** both sizes corrected in all three readers. `LaunchClampPresenter` now hangs the truss from its own
origin, not the attach node.

**Results:**
- Live on stock `Kerbal X`: head on top of a vertical truss, arm pad 7 cm from the attach node, arm
  horizontal toward the hull.
- Stretch at two heights: 4.44 m (×1.747) and 5.47 m (×2.154).
- The release clip swings the arm down and away.
- Switching to a fixture is refused.
- Still open: fixture placement (above).

### Engines and RCS used no propellant; the thrust limiter did not limit the burn — [fixed 2026-10-07, plan 077]

Two bugs, both found live in the 077 review.

- **No propellant use.** `DemoFreePlaySession.StepElectrical` (plan 076) stepped the EC pool on
  `entry.Inventory`, the world's copy from before the step, and returned it. That refilled every tank the
  engines and RCS had just drained, but only on craft with an EC system, which is why the sim fixtures
  (no EC) never showed it. It now steps the inventory it is given. Live after the fix: the stock craft drains
  LiquidFuel 37.0/s and Oxidizer 45.2/s, exactly 6 × 68.51 kg/s in a 45/55 mix, and RCS uses
  monopropellant.
- **Thrust limiter.** `StepPowered` built the per-section thruster groups, which the physics flies, without
  `ThrustLimits`. So TWR and the readouts were limited but the burn was not. Fixed at all three
  `BuildThrusterGroups` call sites. Live at 50%: each group gives 107.5 kN and 34.26 kg/s, half its full
  value, and the drain halves.

Tests: `PartActionSessionTests.ThrustLimit_HalvesTheAccelerationAndFuelUseOfARealBurn` failed before the
fix. `Burning_DrainsPropellant_WhenTheCraftHasElectricCharge` does **not** catch the EC bug: the fixture
runs the powered branch that has no physics state yet, which writes back before the electrical step. It
needs a fixture that reaches the full physics branch. Open, so the EC regression has live coverage only.


### ~~Solar panel parse inverts `isTracking`~~ — [resolved 2026-10-07, plan 076]

Fixed in plan 076 Block A. `SolarPanelData` now correctly reads `isTracking = false` as OFF and defaults deployable panels to tracking ON.

### ~~Solar generation uses body +Y as every panel's normal~~ — [resolved 2026-10-07, plan 076]

Fixed in plan 076 Block B. `ElectricalSystem.StepPool` now computes per-panel normals from part pose × facing axis, with sim-owned tracking angle for tracking panels. Body-sphere shadow and inverse-square distance scaling are also implemented.

**Correction (plan 076 review, 2026-10-07):** Block B as first committed did not fix this. It still used part +Y as
the facing axis (so fixed side-mounted panels gave 0 at every sun angle about the long axis), used +Y for both
the tracking axis and the facing axis (so turning could not aim a panel), never stepped the tracking angle, and
let retracted deployable panels generate (a regression of plan 072c). Fixed in the review: fixed and tracking
panels face part +Z (measured live: +Z points out from the mount on 6 of 6 fixed panels across two stock craft),
tracking turns about part +Y at 2°/s only while extended. Live: a stock station core's two large tracking panels
went from 24.4 to 48.8 EC/s as the far one turned 178° to the sun; a pad day/night sweep gives 0 at night and up
to 0.338 EC/s by day from two 0.35 EC/s fixed panels.

### ~~Space centre floats over the sea after the map-longitude fix — [interim, plan 059]~~ — [fixed, plan 066: the space-centre decal blends the ground to the observed 64.785 m plateau; the 115 m pin is gone]

After `EquirectMap.UOffset` 0.5 → 0 (measured: whole-planet mask fit against a published map, 91.1 % at
exactly 270° mirrored), the natural ground under the space centre is sea (≈ −708 m); the coast is 1.5° west.
The site is pinned at its old height (`DemoFreePlaySession.InterimSpaceCentreElevationMetres` = 115 m via
`SiteFlatten.CentreElevationMetres`), so it floats — accepted by the user for testing. Likely real fix: the
space-centre decal supplies that land (docs/17 §3.3's unread `+64 float64` holds 70 for the space centre, 200 for
the island airfield). Decode the decal's height fields in the workshop, then drop the pin.

### ~~Launch-site decals are placed near the south pole — [verified, plan 059]~~ — [fixed, plan 066: centre read y-polar; coverage 1 at the pad, 0 at the antipode]

`LaunchSiteDecalBinding.SurfaceDistanceMetres` dots the corpus centre vector `(x, y, z)` (y-polar, docs/17
§3.3) straight against `ElevationLatLonToUnit`, which is sim Z-polar. The space-centre decal therefore lands at
elevation-lat −74.6° instead of under the pad, and its high-resolution terrain has never been drawn. Fix:
convert through the sim's axis order (`CorpusFrame.ToBodyFixed`: (x, z, y)) before the dot product; add a test
that the space-centre decal's coverage is 1 at the pad.

**Held back in plan 064:** the axis fix alone would switch on `SampleDecal`, which samples the decal
map as a whole-planet equirect texture with an undecoded scale, so guessed relief would appear round the pad.
Fix together with the decal's projection and height decode. **Planned: `066-launch-site-decal.md`**
(also covers "Space centre floats over the sea").

**Left open from plan 066:** the island airfield's decal has no combine rule (its fit did not converge,
`format-docs/14` §7.14.6.4), so its ground is the global map alone. The space-centre coastline shows small
stair-steps where byte 0's 8 blend levels meet the sea.

### ~~Chutes on non-primary vessels do not step — [verified, narrowed in 051]~~ — [fixed, plan 067: debris in the bubble steps its chutes and per-part drag]

**Planned with staging debris on the ground: `067-surface-debris.md`.**

Chute state now lives on the world vessel record, is split by part ownership on staging, survives
vessel switches, and is saved (051). What remains: only the primary vessel's chutes advance, because
only it gets aero, so a chute on a separated piece stays in whatever phase it had at separation. The
legacy `World.Undock` / `Decouple` / `TailSplit` / `TryDock` paths also rebuild vessel records
without chute states or activated ids (pre-existing for activated ids); staging uses
`DecouplerSplit`, which carries both.

Remaining: a piece outside the 200/350 m bubble is on rails and has no aero, so a chuted booster that
drifts out of the bubble falls ballistically and the ground destroys it (plan 067 §B). The legacy
`Undock` / `Decouple` / `TailSplit` / `TryDock` record rebuilds above are unchanged.

### ~~Impact speed is taken when the CoM reaches the ground, not the lowest part — [verified, plan 062]~~ — [fixed, plan 065: touchdown and resting height from the lowest collision sphere]

Touchdown is still the CoM crossing the contact radius (the origin-at-contact contract noted at `PinToRadius`).
The per-part cascade uses the spheres to decide *which* parts hit, but a craft falling freely gains speed over the
last few metres between its lowest part touching and its CoM arriving: about 2 m for the starter stack, worth
≈ +1.8 m/s at 10 m/s. `PeriapsisHarness.DropTest` starts at the CoM and is not affected. Fix together with the
`PinToRadius` burial: detect touchdown by the lowest sphere. **Planned: `065-lowest-part-touchdown.md`.**

### ~~Pieces broken off by an impact are deleted, not kept — [verified, plan 062]~~ — [fixed, plan 064: debris held on the surface (`WorldVessel.LandedBodyFixed`)]

Nothing holds a non-primary vessel on the surface: `WorldVessel.Sit` is bookkeeping only and non-primary vessels
are on rails with no surface hold. In the Editor (roof drop, plan 062 Outcome) an engine that detached at impact
ended 66 m below the roof it hit. Plan 062 therefore deletes every surviving piece other than the primary after
`World.RemoveParts`, so a radial part knocked off a lander simply disappears. The same gap applies to staging
debris dropped near the ground. Fix: a surface hold for non-primary vessels (landed situation, pinned body-fixed
position), then keep impact pieces.

### ~~A destroyed craft is still drawn — [design gap, plan 062]~~ — [fixed, plan 064: `PartVesselRenderer.HidePrimaryWreck` + prompt]

A total impact sets `IsCrashed` and the wreck keeps every part on screen. Plan 062 Future Enhancement 1.

### ~~Quadtree terrain: cracks along the 12 cube edges — [verified in code, plan 058]~~ — [fixed, plan 064: cross-face balance (`TerrainQuadtreeKey.AllNeighbours`)]

`TerrainQuadtree.EnforceBalance` only balances same-face neighbours (`SameFaceNeighbours` returns null
across a face edge), so two chunks either side of a cube edge can differ by any number of levels. Skirts
hide small gaps; a large level difference along an edge can still show a crack. Fix: cross-face neighbour
lookup (map (face, x, y) across the edge using the `FaceBasis` table) in both balance and a test.

### ~~Quadtree terrain: texture seam at longitude ±180° off the ramp — [verified in code, plan 058]~~ — [fixed, plan 064: per-chunk U unwrap]

`TerrainChunk.EquirectUv` wraps inside any chunk straddling the antimeridian, so one row of triangles
interpolates U across the whole texture. Invisible under `TERRAIN_COLOR` (ramp reads `uv2` elevation),
visible on bodies without the ramp or under Height Debug. Fix: unwrap U per chunk (shift by ±1 when a
chunk's vertices span > 0.5).

### ~~`SpawnedOnPad` setter clears the resting radius on every set — [found 2026-09-27, plan 056 review]~~ — [fixed, plan 064: braces]

`sim/Presentation/DemoFreePlaySession.cs`, `SpawnedOnPad` setter: `if (!value)` has no braces, so
only `_standingOnPadDeck = false` is conditional and `_restingSurfaceRadiusMetres = 0` runs on
every assignment, including `true`. Indentation says both were meant to be conditional. Harmless on
the paths seen so far (every `true` assignment is a fresh spawn or load), but a latent trap for a
facility-rest craft. Fix with braces plus a test that setting `true` keeps the resting radius.


### ~~`World.DecouplerSplit` shares dry mass by part count instead of by mass~~ — [fixed, plan 062]

~~When a decoupler fires, `World.DecouplerSplit` divides the vessel's `DryMassKg` between the two halves
by counting parts, not by summing the parts' masses.~~ Fixed by plan 062: both `DecouplerSplit` and the
new `RemoveParts` accept an optional `dryMassByPartId` lookup (catalogue dry mass keyed by part instance
id). When provided, each piece's dry mass is the sum of its parts' catalogue values. The session builds
the lookup from `_partCatalogueByName` and passes it to both operations. The old part-count share remains
as the fallback when the lookup is absent (tests, placeholder craft).

### ~~Failed resume or missing craft loads a placeholder instead of an error~~ — [fixed, plan 060]

~~When `DemoFreePlayHost` cannot read a save slot it logs "Falling back to fresh space-centre session"
but carries on with a flight session built from the default craft path, so the player lands in orbit
in the fallback/placeholder craft with no explanation.~~ Fixed by plan 060: a failed resume now
returns to the start menu with a visible error message (`FlightMessage.ShowAfterSceneLoad`) instead
of silently falling back to a placeholder session.

### ~~Saves and craft are not tied to a game~~ — [fixed, plan 060]

~~Save slots lived flat under `%LOCALAPPDATA%/Periapsis/Saves/<slot>/`, while craft files lived in
one shared `persistentDataPath/Craft/` folder. A "game" had no identity of its own.~~ Fixed by plan
060: each game has its own folder under `Saves/<game-slug>/` holding save points (`persistent.sfs`,
`quicksave.sfs`, named saves), craft files (`Ships/VAB/`, `Ships/SPH/`), and editor files
(`Editor/`). A `SaveMigration` step in `LoadingSceneManager` moves legacy flat saves and the shared
craft folder into per-game directories on first launch. The start menu has a two-level load system
(games → save points), and Resume picks the newest save of the most recently played game.

### Chute canopy texture wrong on four chutes — [fixed in plan 055, confirmed by user 2026-09-27]

The Mk25, Mk16-XL, Mk2-R and Mk12-R canopies drew with the casing texture. There were two causes, and both
had to be fixed. (1) Old-format material payloads were skipped, so no material named its texture. Plan 055
decodes all 14 indices, and the canopy material resolves to texture 1 (370/370 payloads, docs/02 §7.2).
(2) This one was not in the plan's diagnosis: `PartLoader` gave every renderer the whole material array. A
single-submesh canopy therefore drew with material 0, the casing, whatever the decode said. The tag-8
renderer's material indices are now read (docs/02 §8.8.1) and each renderer binds only its own. A corpus
test covers it: 2,813 indices, 0 out of range, and the canopy object is the only user of the canopy material
on all four chutes. Confirmed visually on the Mk25.

### Mk2-R chute will not surface-attach to a pod — [fixed in plan 057]

The pod had no `node_attach`, so `EvaluateSurfaceCandidate` rejected it as a surface target. Fix:
a part accepts surface attachments when its `attachRules` position 3 is `1` (149/565 parts in the
install have position 3 = `0`, almost all leaf accessories; pods, tanks and structural parts carry
`1`). The target's own `node_attach` is no longer required. Tagged `[H]` pending `Q-01-02`.

### Radial chutes attach inside-out and turn the wrong way on round tanks — [fixed in plan 057]

The surface-attach ghost pose aligned `node_attach` with `−normal` for all parts, but parts whose
mesh extends along `+node_attach` (chutes, sensors, batteries) ended up inside-out. Fix: compute the
renderer bounds centroid of the ghost clone; if the centroid lies on the `+node_attach` side, align
with `+normal` instead. Parts whose mesh lies against `node_attach` (decouplers, fins, solar panels,
struts) keep the original `−normal`. "Turns the wrong way on round tanks" was the same inversion
mirroring roll as the part moved around the cylinder.

### Surface render jitter at `Factor == 1` — float32 quantum at body-radius distance — fixed in plan 041

**Fixed by plan 041** (`90762ce`, body-fixed display frame). The diagnosis below is kept as the record of why.


**Own feature, deliberately deferred out of 039.** 039's subject is rover driving, which works; this
is a rendering-architecture problem that predates it and outlives it. Pick it up as its own plan
(next free number) rather than reopening 039.

**Symptom.** With a single part parked on the runway in flight view, the craft and the ground
visibly shake. Not a physics bug — the sim is stable. Confirmed by measurement, not inspection:
a 90-frame recorder over the live scene, `Factor` pinned at 1 throughout.

**Two independent mechanisms, both float32 precision at ~600,000 display units.**

At `Factor == 1` the home body's mesh centre sits one body radius — measured **600,118** display
units — from the scene origin, because the camera origin is a craft standing on that surface.
float32 ULP at 600,118 is **0.0625 m**. Every measured jitter amplitude is exactly 1–2 of those
quanta, which is what identifies this as quantization rather than drift:

| Quantity | Measured range | In ULPs |
|---|---|---|
| vessel absolute position | 0.0699 | 1 |
| vessel ↔ space-centre site | 0.125 | 2 |
| vessel ↔ runway | 0.0625 | 1 |

1. **Placing surface objects through the body transform.** `BodyRenderer.TryPlaceOnBody` runs
   `BodyFixedToMeshLocal` → `TransformPoint` → `InverseTransformPoint`. The first of those casts a
   ~600,000 **metre** body-fixed vector to float32 as its opening operation; the other two run at
   the same magnitude. The space-centre site was worse: parented under the body mesh, its small
   world position (~1,394) is produced by *cancelling* two ~600,000-magnitude float32 vectors, so
   it inherited the full 6.25 cm quantum despite its own tiny magnitude.

2. **A lossy Kepler round-trip feeding the display origin.** `DemoFreePlayHost.SnapshotVesselInertial`
   called `SimPresentationAdapter.VesselInertialPosition` → `RailsVessel.InertialState` →
   `TwoBody.StateFromElements`. For a landed craft those elements are re-derived from the pinned
   physics state *every frame* (`PinToRadius` → `CommitFlightToWorld` → `ToRails` →
   `ElementsFromState`), and the pinned direction itself wobbles, so `state → elements → state`
   returns a different answer each frame. That value becomes `InterpolatedOrigin` /
   `CameraOriginInertial`. The craft hides it — in craft focus it is drawn at `vesselPos − origin`
   with both operands from one snapshot, so the noise cancels exactly — but every body mesh is drawn
   at `(stableBodyPos − noisyOrigin) × Factor` and inherits it wholesale.

**Fixed on branch `039-ksc-site-flatten`, verified by re-measurement.**

| Fix | Effect |
|---|---|
| Landed craft use the double-precision `(sim − origin) × Factor` path instead of `TryPlaceOnBody`; dead `TryAttachLanded*` removed (`PartVesselRenderer.PoseRoot`) | vessel range **0.0699 → 2.8e-08** |
| Snapshot reads `PrimaryPhysics.Position + bodyCentre` for the primary instead of the rails round-trip (`DemoFreePlayHost.VesselInertialForSnapshot`) | removes the noise from the origin |
| Space-centre anchor reparented from the body mesh to `SimHost`, positioned per-frame in double via `RefreshKscAnchorPlacement`; rotation still taken from the body spin transform | site/runway stable |

Confirmed in the Editor by the user: craft and runway no longer jitter, space centre looks correct.
The scale chain is unaffected — `FitWorldScale` / `MetresToSiteLocal` / the pad-marker anchoring are
all written relative to `lossyScale`, so they self-adapt; the before/after algebra gives identical
world scale and marker offset.

**Regression caught while doing this:** `SpaceCenterController.TryAttachSiteRoot` gated its build on
`anchorPos.sqrMagnitude < 1e-6f`. The anchor is camera-relative now and legitimately sits at ≈0, so
that guard would have hung the site build forever. Replaced with an explicit
`DemoFreePlayHost.KscAnchorPlaced` flag.

**Still open: the body mesh itself jitters, visible at the runway edge.** Stable pavement now sits
against wobbling terrain. This one is *not* fixable by better arithmetic. The body's display
position is `(bodyCentre − origin) × Factor`, which for a craft pinned at body-fixed point `P`
equals `−ToInertial(P, theta)` — magnitude 600,118, rotating with the body at ~175 m/s, i.e.
**~2.9 m per frame**. The mesh's own spin cancels the smooth part of that motion, which is why the
ground looks static, but it cannot cancel the quantization residual, so the surface re-snaps across
the 6.25 cm grid dozens of times per frame.

The deeper constraint: at `Factor == 1` the ground under the camera is rendered as
`(−600,000) + (+600,000)` inside the GPU's float32 vertex transform. A 1:1 body-radius sphere can
never have a surface finer than 6.25 cm there, however precisely the inputs were computed.

**Proposed solution — body-fixed display frame in surface mode.** Project through
`BodyFixedFrame.FromInertial(offset, theta)` before the `× Factor` cast. The body centre then
projects to exactly `−P × Factor`, a **constant**, so its float32 value never changes: the
quantization becomes static instead of time-varying, and static quantization is invisible. Craft,
runway and site are all fixed in body-fixed coordinates too, so everything near the camera becomes
genuinely stationary. Distant bodies appear to rotate once per sidereal day — which is what the sky
actually does from the surface. Stays inside the existing architecture: still full-double, still one
float cast, just a rotating reference frame for the final projection.

Two cautions for whoever picks this up:

- **The frame must be applied consistently** — bodies, vessels, the site, orbit lines, markers,
  labels, node arrows, camera up-vectors. Miss one call site and that object visibly rotates out of
  sync with the ground. Inventory the `SimToDisplay` / `GetBodyDisplayPosition` /
  `GetVesselDisplayPosition` call sites before starting.
- **The surface↔orbital transition** needs care to avoid a visible snap, and `BodyRenderer`
  currently hard-sets `localRotation = Quaternion.identity` with sidereal spin on a `Spin` child,
  which must not double-apply once the display frame carries the rotation.

**Rejected alternative.** Camera-relative rendering (split the centre into a hi/lo float pair and do
the subtraction in the vertex shader — what Cesium and HDRP do) solves it more thoroughly and would
give true sub-centimetre terrain, but needs a custom body shader and bypasses Unity's transform for
the body. Bigger deviation from how this codebase works; reconsider only if sub-centimetre absolute
accuracy is ever required rather than mere stability.

**Also note, unrelated to jitter but found while tracing it:** the interpolation in
`DisplayScale.InitializeInterpolation` is degenerate. `DemoFreePlayHost` passes
`stepDt = Session.UniversalTime - prevUt` and `currUt = Session.UniversalTime`, so
`fraction = (currUt − prevUt) / stepDt` is **always exactly 1.0** and `MixSnapshots` always returns
`curr`. The whole prev/curr mixing machinery is dead weight as currently wired. Harmless, but do not
assume interpolation is smoothing anything.

#### Implementation inventory (surveyed, so the next pass does not have to re-derive it)

`docs/19-camera-and-origin-contracts.md` §4 already anticipates this and calls it *"the structural
fix, not a tuning problem"*. Read that first.

**Good news — the projection surface is narrow.** Exactly **three** sites perform the
`(float)(x * Factor)` cast: `DisplayScale.SimToDisplay(Vec3)` (L69–75),
`GetBodyDisplayPosition` (L140–144), `GetVesselDisplayPosition` (L241–245). Everything else routes
through `SimToDisplay`. A body-fixed variant added at those three points covers nearly all of it.

**The frame pair already matches.** `BodyFixedFrame.ToInertial` uses `R_z(−θ)` *specifically* so a
body-fixed surface point stays under the same texel as `BodyRenderer`'s Unity yaw
`Euler(0, θ, 0)` after the Y↔Z swap — documented at `sim/Frames/BodyFixedFrame.cs:114-118`. So the
sim-side rotation and the existing mesh spin are a matched pair by construction; no new sign
convention is needed.

**The gate already exists.** `DemoFreePlaySession.EffectiveViewMode` (L652–661) resolves
`Auto → Rover` (if `_isGroundedAndWheeled`) `→ Surface` (if `PrimaryUsesRadialCameraUp()`) `→ Orbit`
per frame. `FlightViewMode.Surface`/`.Rover` is the ready-made signal; do not invent a new mode
concept.

**Orbit lines are mostly already suppressed.** A landed or crashed primary draws no orbit line, no
SOI patch and no Pe/Ap markers (`OrbitLineRenderer.UpdateVesselOrbits` L1211–1223), and body orbit
lines are all off at `BodyLodTier.Close`, which is what surface range resolves to. The **one**
orbit-family path not gated is the manoeuvre ghost / chained preview (`UpdatePrimaryGhostLine`,
gated only on `ManoeuvrePlan.Count == 0`) — that still draws in surface mode if a plan exists.

**Precedent already in-tree.** `FlightGroundCollider` (plan 039d) is a body-fixed local frame,
recentred as the vessel drifts, at true metre scale and deliberately exempt from `WorldScale.Factor`.
`SurfaceModeController` (EVA, `G` key) solves the same problem by swapping the whole scene and
suspending the solar-system renderers — different mechanism, not the flight case, but worth reading
for what it chose and why.

**Risks, in descending order of how badly they bite:**

1. **θ precision — the subtle one.** `RenderBodySnapshot.RotationAngle` is a **`float`**
   (`sim/Presentation/RenderFrameSnapshot.cs:11,37`, populated at `SimPresentationAdapter.cs:47`),
   and `BodyRenderer.cs:1023` consumes that float for the mesh spin. θ grows unbounded
   (`θ₀ + 2π·t/T`); at UT ≈ 1e6 s with T ≈ 21600 s, θ ≈ 291 rad, where float32 ULP is ~2e-5 rad ≈
   **12 m of arc at 600 km**. If the display frame's rotation comes from that float while its
   projection comes from `RotationAngleAt(ut)` in double, the two disagree by metres — a worse
   jitter than the one being fixed. **One θ source, in double, for both.**
2. **The anchor's rotation and position come from different sources.**
   `DemoFreePlayHost.cs:1988–1989` sets position from the double projection but rotation from
   `_kscAnchorBodySpin.rotation` (a float32 transform read-back), with `_kscAnchorSurfaceAlign`
   baked at `PlaceKscAnchor` time from `BodyFixedToMeshLocal` output. If `Spin` stops carrying the
   body's rotation in surface mode, this must be re-derived or the whole space-centre site rotates
   off the ground — and `HubCameraOrbit` reads `_target.up`/`_target.rotation` from that same
   anchor.
3. **`skyPull` mutates the projected body centre** (`BodyRenderer.cs:983–991`, rescaling when past
   0.85 × farClip). The whole premise is that the body centre becomes *constant*; this is a live
   branch that would silently relocate it.
4. **Two different origin-selection rules in one file.** `GetBodyDisplayPosition` re-resolves the
   effective origin as `posSource == InterpolatedPositions && InterpolatedOrigin.HasValue`
   (L133–136); `GetVesselDisplayPosition` uses plain `InterpolatedOrigin ?? origin` (L241). Also,
   θ must be sampled at a time consistent with whichever snapshot the positions came from — the
   interpolated body positions are a prev/curr *mix* while `RotationAngleAt(ut)` is a single UT.
   Moot today only because the interpolation is degenerate (above); it bites the moment that is
   fixed.
5. **`Rover` vs `Surface` asymmetry.** `TryRadialCameraUp` accepts both (`SolarSystemCamera.cs:696–697`)
   but `FlightGroundCollider` accepts only `Rover` (`:104`); the correction note at
   `SolarSystemCamera.cs:675–682` records that excluding Rover from the camera was itself a bug.
   Whichever predicate gates the display frame, this is a live trap.
6. **Size exaggeration assumes an inertial body centre.** `BodyRenderer.cs:1000–1023` derives
   `sizeTier` from `cameraDistance < trueDisplayRadius * 2f` and scales `Spin` by
   `exaggeratedRadius * 2f`. Not verified at exactly 1:1 — if the mesh is exaggerated at all in
   surface mode, terrain relief will not match `FlightGroundCollider`'s true-metre patch.
7. **Seven independent copies of the Y↔Z swap**, none shared: `DisplayScale` ×3,
   `SurfaceModeController.SimToUnity`, `FlightGroundCollider.SimToUnity`,
   `BodyRenderer.BodyFixedToMeshLocal`, `SolarSystemCamera.SimToUnityDir`,
   `BodyRenderer.TryInertialSunDirection`. Note `SimToDisplay(Vector3)` (L58) does **not** swap —
   callers pre-swap. A new body-fixed projection becomes the eighth unless this is consolidated first.
8. **Burn-arrow direction is derived by differencing two projections**
   (`OrbitLineRenderer.cs:779–789`, a 1000 m probe against a ~600,000-magnitude float32). Rotation
   is linear so it survives `FromInertial`, but it is the same cancellation class as risk 1.
9. **`SolarSystemCameraLateRig.cs` was not read.** Late-order camera rig in the same folder;
    check for a fourth camera-up derivation before finalising.

Also worth consolidating while in there: `PlaceholderRenderer` and `PartVesselRenderer` each carry
their own private `CameraLocalToDisplay` and `SimToUnityDir` — two copies of one convention that
must change together.

### ~~Quicksave / quickload on F5 / F9~~ — [resolved, plan 056]

Implemented in plan 056. F5 quicksaves to a fixed "Quicksave" slot; F9 quickloads from it via the
resume path. Short on-screen message confirms each action. The debug bindings that occupied F5 and
F9 moved to a Debug section in the Esc menu (Spawn docking pair, Toggle CoM markers).

Remaining `debug.*` / `flight.dev_*` bindings still on keys (candidates for a later Esc-menu pass):
- `flight.dev_toggle_csv_log` (F6), `flight.dev_dump_torque` (F7),
  `flight.dev_infinite_propellant` (F8)
- `debug.toggle_fairings` (F), `debug.toggle_shrouds` (G), `debug.toggle_force_overlay` (F10),
  `debug.load_random_part` (N)

### Flight HUD showed engine stages only (plan 046) — fixed in 051

The stage panel listed only stages holding an engine, so a chute-only or decoupler-only stage had no
row. **Fixed in 051:** `sim/Craft/StageStack.cs` lists every stageable part per stage (engines via
`PartStagingEligibility`, decouplers, chutes) and marks the stage the next Space press fires, taken
from the same `CurrentStage` the firing code reads; `FlightHud.UpdateStageStack` draws one row per
stage. Pinned by `StageStackTests`, which checks the marker against what staging actually activates
and splits (3 rows; engine, then decoupler, then chute), not against the snapshot.

### Periapsis editor wrote non-stock `attN` (plan 048) — fixed in 051

The writer put `<parent's node key>,<parent>` on the child only. **Fixed in 051:** it writes the stock
`<own short node id>,<other part>` on both parts of a stack contact. The editor loader was the one
reader that took a node key from `attN` as the parent's node; it now finds the parent's node from the
parent's back-pointing `attN` entry and falls back to the old reading for pre-051 files.
`CraftAssembly` and `DragOcclusion` already read both. Pinned by
`Write_stack_contact_lists_own_node_on_both_parts`, the loader round-trip suite, and
`EditorWrittenCraft_StockAttN_OccludesSameFacesAsOneSidedConvention` (same face reductions as the
one-sided convention). `size` is now the drag-cube-extent bounds of the assembly, not `1,1,1`.

### Debug instrumentation left in shipped hot paths — fixed in 051

The per-mesh `PartRegistry`/`PartLoader` logs, the `FlightSession` `Console` diagnostics and their
shared `static` throttle, the RCS-resolve `Console` spam, the per-body `Debug.WriteLine`s in `data/`,
the `SpaceCenterController` wait/attach logs and the facility per-node log are gone. Warnings and
errors stay. An RCS resolution failure is reported once through
`DemoFreePlaySession.RcsResolutionFailure` (logged by the host as a warning, like
`DragCubeLabelReport`). `grep` for `Console.Write`, `Debug.Write` and `Debug.Log` over `sim/` and
`data/` returns nothing.

### Hub camera had no ground clamp — fixed in 051

`SpaceCenterController.ClampCameraDistance` was a stub, and nothing called it. **Fixed in 051** in the
class that owns the camera pose: `HubCameraOrbit` raises its pitch floor so the camera stays at least
`groundMargin` (2 m) above the anchor's ground plane (height = lookAtHeight + distance x sin(pitch)).
Plane geometry, not a raycast, because the site has no colliders. The dead stub is removed.

### Manoeuvre ghost line: three visualisation faults (plan 023d) — fixed or found fixed in 051

1. **Low poly at periapsis:** already fixed. `ForwardOrbitPath.Sample` steps uniformly in true
   anomaly for bound orbits, which clusters points at periapsis
   (`Adaptive_sampling_clusters_points_near_periapsis`).
2. **Line through the planet:** fixed in 051. The manoeuvre preview and chained segments stop at the
   first sample below the body's equatorial radius, and a clipped path is no longer marked as a
   closed loop (`Low_periapsis_transfer_stops_at_surface_clip`). Residual: it clips at the equatorial
   radius, not the terrain contact radius, so over high ground it can end a little below the surface.
3. **Full heliocentric orbit after SOI exit:** already bounded to half a period by
   `ManoeuvrePlan.ComputeTransferArc`; 051 also stops it at the next node's UT in a chained plan.
   There is no encounter prediction to stop at, so "stop at the next encounter" waits for one.

### Manoeuvre plans were session-only (plan 033) — fixed in 051

The plan is written to the primary vessel's `VESSEL` node on save (`PERIAPSIS_MANOEUVRE_NODES`,
`PERIAPSIS_MANOEUVRE_SELECTED_INDEX`) and restored on resume through
`DemoFreePlaySession.ApplyLoadedVesselState`. The same save now keeps lit engines
(`PERIAPSIS_ACTIVATED_PART_IDS`), which were also lost (every engine dark after a load), and chute
states (`PERIAPSIS_PARACHUTE_STATES`). All keys are optional on load.

**Corrected after the first Editor test (save mid-ascent):** orientation was lost, the engine was
off, and the camera came back hundreds of km out. The first cut only restored the records. Four
causes:
- the record's attitude was synced only on staging and docking, so a save wrote the spawn attitude;
- the record's `OnRails` flag was never updated while the session flew in physics, so a mid-ascent
  save wrote `mode = Rails`;
- throttle was not saved;
- the session kept the flight state it was created with, since resume replaced only the world
  records.

Fixes:
- `PrepareWorldForSave` (called by the save button) writes the live orbit, mode, attitude,
  throttle (`PERIAPSIS_THROTTLE`) and plan onto the record;
- `ApplyLoadedVesselState` rebuilds the physics state, attitude, controls and thruster from it;
- the camera pose is saved per slot (`camera.cfg`) and restored. Pre-051 saves of a craft in flight
  get launch framing instead of the orbital zoom-out.

Pinned by `FlightPersistenceTests.Resume_keeps_attitude_position_throttle_and_the_lit_engine`. It
resumes through the host's path into a session spawned in orbit and checks the attitude (|dot| = 1
to 1e-9), the altitude (within 1 m), the throttle, and thrust on the first step. The engine stays
dark when the key is stripped. The camera restore is Unity-side and has no test yet.

### Facility texture test failed on `main` (036e/036f) — fixed in 051

`MaterialTextureProperties_IndexIntoEntryTexturePptrs` counted null PPtrs as invalid indices. Every
index is in range; 10 of 1859 texture slots are legitimately unbound: 9 are empty in the source data
and 1 (`pool._ReflectionTex`) points at a Cubemap (ClassId 89), not a Texture2D. The decoder was
right. The test now asserts 0 out of range and exactly those 10 unbound, with the reasons.

### Smaller code-level items (plan 051) — fixed

- `PartVesselRenderer` toggles every jettison name of every `ModuleJettison` block, not the first.
- `SolarSystemCamera` class doc now says V cycles the view mode, which is what the code does.
- The inert Re-Root button is no longer shown in the editor strip.
- Loading-bar phase weights come from the previous run's measured phase durations (per machine,
  `PlayerPrefs`), falling back to the static weights on the first run.
- StartMenu already has `SettingsPaneUI` (confirmed in the Editor by the user); the "needs a scene
  rebuild" row was stale.
- Settings dropdown clipping: not real in the current layout. Since the tab redesign only the
  Controls section has a scroll viewport; the Graphics dropdowns are not under any `RectMask2D`.

### Vessel orbit line choppy during burns (plan 033) — fixed

FPS dropped from ~250 to 70–90 while the engine fired. Root cause, isolated by live bisection
(toggling `samplesPerOrbit` at runtime via `SerializedObject` during a burn):

| condition | fps | frame time |
|---|---|---|
| idle | 267 | 3.74 ms |
| burning @ 2048 samples | 150 | 6.65 ms |
| burning @ 128 samples | 253 | 3.96 ms |

A burning vessel's elements change every tick, so `GetOrRebuildVesselPath` cannot serve from cache
and re-runs the full `ForwardOrbitPath.Sample` up to 20×/sec. The 2.91 ms of overhead at 0.13
rebuilds/frame implies **~22 ms per 2048-sample rebuild** on the main thread. Coasting was never
affected — the path is cached, so 2048 samples cost nothing there.

Fix: added `DemoFreePlaySession.IsThrusting` and a `samplesPerOrbitWhileBurning` field (256). The
vessel path is sampled coarsely while burning and at full resolution while coasting — the orbit is a
moving target mid-burn, so the coarser polyline is visually equivalent, and full detail returns the
moment the orbit is stable. The other two original suspects were not the cause: `GetNodeBasisAtEpoch`'s
O(N²) is fixed separately below, and the LineRenderer upload is not a bottleneck.

See `AGENTS.md` § "Presentation performance" for the generalised rule and § "Measuring frame cost"
for the bisection method.

### `GetNodeBasisAtEpoch` was O(N²) per frame (plan 033) — fixed

Each call recomputed the full chained state propagation from the live vessel. Added
`GetAllNodeBasesAtEpoch`, a batch method that folds the chain once and returns every basis.
`UpdateNodeMarkersAndArrows` now calls it once per frame instead of N times.

### Orbit lines disappeared in map view (pre-033) — fixed

Vessel orbit lines flashed briefly then vanished when pressing M to enter map view while in orbit.
Confirmed fixed during plan 033 work. **If this recurs it is a regression, not this bug.**

### Warp clamp log message was misleading (pre-033) — fixed

The host logged "below the space boundary" for **all** warp clamps, but `ClampWarpRate` also clamps
for manoeuvre node approach (plan 033) and burn start (plan 035). The reported ~99.5 km clamp was
almost certainly the manoeuvre node stop, not the space boundary — the original diagnosis in this
file (altitude measured against terrain rather than `EquatorialRadius`) was **wrong**; the code
already used `EquatorialRadius`. Message now says "clamped" without attributing a reason.

### `CoastingHoldTests` failed without a reference corpus — fixed

Two of the three tests asserted attitude-dynamics behaviour without the no-corpus guard the first
one had, so the suite was permanently red on any machine without the reference install. A red
baseline hides real regressions, which matters because `AGENTS.md` makes "run `dotnet test`" the gate
before declaring anything done. Fixed using the repo's existing corpus-skip convention (early return,
as in `AeroMomentScaleTests`). Suite is now green: **1496 passed, 0 failed**.

### Missing-glyph warnings and obsolete Unity APIs — fixed

The RCS and assist lamps used U+25CF/U+25EF, which LiberationSans SDF does not cover, so they
rendered as hollow squares and logged a missing-glyph warning every frame. Replaced with ASCII
`[x]`/`[ ]`. Every other non-ASCII string in `unity/Assets/Periapsis/Scripts` was audited: the
remaining hits are `[Tooltip]` attributes (Inspector IMGUI, not TMP) and comments, so that closes the
whole class — including the U+2212 minus that rendered as a square in the burn bar countdown.

Also replaced 6 deprecated `FindObjectOfType`/`FindObjectsOfType` calls and removed two dead fields
(`OrbitLineRenderer._planDirtyDuringAsync`, written in three places and never read;
`ContentRootService._lastInstallPath`, never used at all). The Unity compile harness now reports
**zero warnings**, down from 8.

### Stage-0 counter ambiguity — [verified]

**Plan 046.** `ResourceInventory.CurrentStage` cannot express "stage 0 has fired." After the last
Stage press the counter reads 0 whether stage 0 fired or not. Phase A works around this by tracking
activated part ids explicitly instead of deriving activation from the counter. The counter still
drives tank staging and the HUD. A proper fix would change the counter semantics (e.g. start at
`maxIstg + 1`) but that touches tank staging, the HUD, and the 045 split simultaneously.

### Single-propellant thruster limitation — [verified]

**Plan 046.** `ActiveEngines.BuildThruster` reduces all activated engines to a single propellant
(the highest-ratio propellant from the largest-thrust engine). If engines disagree on propellant
(e.g. one burns LiquidFuel, another burns MonoPropellant), only the dominant one is modelled.
The warning is logged but the secondary propellant is ignored. Mixed-propellant support is deferred
to a future enhancement.

### Lifting-surface sampling frame error (plan 049) — fixed

`VesselAeroSampler`'s lifting-surface path used `partToVessel.Rotate(UnitY)` as the surface normal
and `ComputeAngleOfAttack` used part +X as chord / +Z as normal — neither composed through
`AssemblyToBodyBasis`, and the normal axis disagreed with the corpus evidence. **Fixed in plan 049:**
normal = `partToVessel.Rotate(B.Rotate(UnitZ))`, sin α = v̂ · n̂, chord axis dropped. Module curve set,
axis and required-free node now honoured. Finned `launch.craft` in the Editor: 30° pitch disturbance
back under 3° in 2.3 s. Confirmed in 049 Editor flight.

### Untextured space-centre buildings (plan 036e/036f) — fixed

Buildings rendered with a neutral grey tint pending texture decode and wiring. **Resolved:**
036e decodes `m_SavedProperties` and binds building materials onto Standard; 036f maps the ground
planes' splat terrain materials (blend mask + near/far grass + tarmac, no `_MainTex`) onto the
project's own `Periapsis/GroundSplat` shader.

### `PlaceholderRenderer` uses the double-precision path (plan 041) — fixed

`PlaceholderRenderer` for landed placeholder vessels was using `BodyRenderer.TryPlaceOnBody` →
`TransformPoint` on the Spin transform at ~600,000 display units, subject to float32 quantization.
**Fixed in plan 041:** landed craft now use the double-precision (sim − origin) × Factor path, the same
change made to `PartVesselRenderer.PoseRoot`. See `unity/Assets/Periapsis/Scripts/PlaceholderRenderer.cs:86-91`.
