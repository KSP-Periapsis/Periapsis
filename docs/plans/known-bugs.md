# Known bugs and deferred issues

Collected during implementation. Each entry names the plan/feature, the symptom, and any
diagnosis so far. Fix or triage when the relevant area is next touched.

Only game problems belong here. Editor-only resource use is not one: the Editor's Mono heap growing to tens of
GB before it collects is expected on the 64 GB development machine. Do not log it.

**Unity is frozen (2026-10-16, ADR-017):** entries headed "(Unity, frozen)" are won't-fix.

Entries are marked with how much confidence to place in them:

- **[verified]** — read in the code, or observed in a log/profile during the session that recorded it.
- **[reported]** — carried from a plan doc or a sweep; plausible and cited, but not independently
  re-confirmed here. Verify before acting.
- **[blocked]** — diagnosed, but the fix needs information nobody has measured yet.

---

## Open

### Alt lowers the throttle - [owner 2026-10-25]

Pressing Alt reduces the throttle. Alt is the physics-warp modifier (Alt + `.`/`,`), and the throttle keys are Shift
(up) and Ctrl (down), so Alt must not touch the throttle. Owner decision: remove Alt from the throttle binding. Check
the flight key map (and the settings' key list) for Alt bound to throttle-down; test that Alt + warp keys change the
physics warp and leave the throttle unchanged.

### Editor: changing a tank's fuel amount does not move the CoM marker - [owner 2026-10-25]

Owner: in the SPH, changing the fuel in a plane's tank (part window resource sliders) leaves the CoM marker where it
was. In the original the marker follows the wet mass at once (used to check balance full vs empty). Likely the
marker's cache is keyed on the part list/poses and a resource-amount edit changes neither; the amount change must
invalidate it (and the dV/mass readouts, check those too).
Owner follow-up, more serious: the CoM dot sits in the middle of the plane even with all fuel and engines at the back,
so the marker is not the mass-weighted centre at all (geometric centre / root / bounds centre?, or masses all zero or
equal in the editor's computation). Check against `CraftAssembly.ComputeCom` on the same craft (dry and wet), in the
SPH and the VAB; a test with a heavy part at one end. Gameplay-critical: players balance planes with it.

### Editor: attaching an elevon to a swept wing is "horrible" - [owner 2026-10-25]

Owner: attaching an elevon to a structural (rectangular) wing works great; attaching to swept wings is horrible.
No detail yet on what goes wrong (position, angle, flicker). Likely the surface hit on the swept wing's trailing edge:
an angled edge gives a surface normal and attach point that the elevon's surface-attach node aligns to badly, or the
pick lands on the wing's top/bottom face instead of the edge (thin mesh). Reproduce with a stock swept wing
(e.g. a delta or swept wing part) and an elevon, Radial x2 too, compare with the structural wing; one picture each.

### Editor: Radial twin rotates the same way as the held part; radial snap lost its angle steps - [owner 2026-10-25, likely regression from plan 638]

Owner, after plan 638 (Radial twins as true reflections):
1. "Rotating a radial part rotates both items the same way instead of opposite." With Radial x2, the player's rotation
   of the held part must be reflected onto the twin (mirror image: a yaw/roll to the left on one side is to the right
   on the other), as the original does. Owner follow-up: rotation IS mirrored for landing gear, but NOT for wings.
   Likely the wing path differs (wings/control surfaces kept their own left/right handling in 638, "verify flipping
   doesn't double-mirror them"), so the held rotation reaches the twin unreflected there. Check wings, elevons and
   other aero surfaces against the gear path.
   Same for the Move tool (owner): a fuel tank placed with Radial symmetry, moved "up" with the offset gizmo, moves its
   twin towards the player's side instead of up as well; Move works for the landing gear. The offset must be
   reflected onto the twin by the same rule (component along the symmetry plane's normal negated, the rest kept).
   Owner correction: the gear is NOT right either — moving one LY-01 forward moves its twin backwards. So the Move
   offset is reflected along the wrong axis (fore-aft negated instead of left-right), and for tanks the up/down
   component goes wrong. Derive the reflection from the actual symmetry plane in the craft frame (per building: SPH
   forward-horizontal, VAB vertical, docs/23 axes) for rotation AND move, for every part type; test each axis
   (forward, up, sideways) for gear, tank and wing.
2. "Snapping items to a round surface does not snap to 12.5 degree increments like earlier." Surface-attaching to a
   cylinder with angle snap on no longer steps around the circumference in fixed increments (the symmetry bar showed
   "snap 8" before). Check what 638 changed in the placement path (`EditorPlacementController`, symmetry placement)
   and restore the stepping; confirm the original's step value from the install/earlier plans rather than the
   remembered "12.5".
Tests for both and one editor picture (top view, Radial x2 part rotated).

### Solid boosters can still be throttled - [owner 2026-10-25]

Owner: "SRB can still be throttled." In the original a solid booster ignores the throttle (`throttleLocked = True`
in its engine module): once lit it burns at full thrust (only the thrust limiter, set before launch, scales it).
`throttleLocked` is already parsed (`StockEngineSpec`, `DemoEngineModule`, `ActiveEngines`, `PartActions`,
`DemoFreePlaySession`), so some path still applies the throttle to it: check the thrust a lit booster gives at
throttle 0 and 0.5 (sim force, plume and sound, fuel flow) and find the path that ignores the flag.

### Re-entry plasma shows on an ascent at 1,000 m/s, 50 km - [owner 2026-10-25]

Owner: a rocket climbing at about 1,000 m/s through 50 km was wrapped in plan 646's plasma (orange shell ahead of the
nose, violet sheet along the body); "I feel this was wrong". Likely cause: plan 646 drives the plasma from the Mach
pair 2.5-3.75 (Mach is high in thin cold air) with a square-root thin-air fade (`[H]`), so a modest speed in near
vacuum reads as re-entry. The original's re-entry glow depends on speed and density together (heat flux), and an
ascent at this speed shows at most a faint glow. Fix: gate the plasma on a heating measure (density x speed^3 or the
sim's convective flux) with an onset taken from the original's behaviour; check the ascent case shows none and the
2.5 km/s, 40 km capsule still does. Owner reference: real launchers (e.g. a reusable booster's fairing) never show
plasma on the way up; a normal ascent profile must stay clear of it. Owner: mind the scale — the home planet is about
1/10 of real size, orbital speed ~2.3 km/s, atmosphere top 70 km, so 1,000 m/s at 50 km here is the counterpart of a
real launcher's ascent; set the onset relative to this system's re-entry speeds, not real-world numbers. Owner picture: `side-session-notes/local_b5bec93b-e7b9-443a-b085-df91b84faa18/plasma-ascent-1000ms-50km.png`
in the orchestrator's notes folder (outside the repo).

### `wheels` harness: `radiusMetres` NaN for roverWheel2 - [found by plan 645, 2026-10-25]

On the Bug-E Buggy the `-harness wheels` report lists `radiusMetres` as NaN for the `roverWheel2` parts, so the spin
check fails and the scenario exits 1. Unrelated to 645's strut-direction fix. Find where the radius is read (wheel
collider config vs model) and why it is missing for this part.

### Landing gear default placement orientation is wrong (low priority) - [owner 2026-10-25]

After plan 638 the Radial twin of a gear is a correct reflection (owner confirmed), but a freshly picked gear's default
orientation is still not the original's. Owner: "not important". Check which way the original holds LY-01 when picked
in the SPH (wheel down, rolling along the craft's forward axis) and match it.

### Revert to launch once placed the craft high above the runway and dropped it - [reported, owner 2026-10-24; not reproduced]

After getting stuck on the level-2 runway's edge (since fixed, plan 584), "Revert to launch" put the craft high above the
runway and it fell hard. Not reproduced; revert reads nothing from the craft (plan 584). Repro idea: revert while wedged.
Plan 611 tried, in the sim (Aeris 4A and Thunderbird, `TrySpawnCraftAtSite` runway, `RunwaySeating611Tests`): a revert right after a
launch, after 40 s of flight at 5 km and 300 m/s, after 20 s rolling down the strip at 60 m/s, and twice in a row. Every spawn
starts at the same radius as a fresh launch (to the millimetre), falls at the same 1.3 m/s and rests at the same radius: the sim
spawn reads only the strip point and the craft.
Plan 619 tried it through the real head (`-harness revert-drop`, plus `-career -level 2` for the level-2 runway with `RunwayMarkers` and the
relocated pad; the pad and runway are launched from the space centre and reverted through the pause menu's buttons): a revert at once, twice
in a row, after 12 s of full throttle (98 m/s on the strip), during 5x warp, after the map and back, after a warp and the map, and after a
visit to the space centre and a second launch, for the Aeris 4A on the runway and the Kerbal X on the pad, in Sandbox (level 3) and Career
level 2. 17 launches and reverts per run: the spawn radar height equals the fresh launch's to within 0.04 m in every case (plane 2.56 to 2.63 m,
rocket 13.71 m at level 3 and 11.11 m at level 2), and the craft falls at most 0.04 m (settling). `ResolveSurfaceSite`'s cache only serves the
surface-object sites, not the space-centre pad and runway. Not tried: Career level 1 (the Aeris 4A is refused there) and a revert while the craft is
wedged on the strip's edge (the repro the owner named; the edge was fixed by plan 584). Needs the owner's exact steps.

### Editor: the service bay's top node did not take a part - [reported, owner 2026-10-22; not reproduced, plan 521]

Plan 521 found every node declared (358 parts, 0 mismatches) and the top node offered and snapped. `[H]` A part held
nearer the inner node (5 cm away) snapped inside the bay instead; 521 now prefers the outer node. Owner to confirm.
Plan 612 swept all 18 cargo-bay parts (every service bay size included), their `node_stack_top` and `node_stack_bottom`, 4 bay rotations, every part with one or two stack nodes held on the node
(turned as a snap leaves it) at 0, 5 and 15 cm off it, through the screen-projected rule at 60 px/m: 125,160 cases, the asked-for node always offered on the four service bays and the other bays
(`EditorAttachSweep612Tests`). Not tried: the live head (colliders, camera angles). Still needs the owner's exact steps (which bay, which part, where the cursor was).

### Editor: the Poodle-class engine cannot be dropped as a loose part - [reported, owner 2026-10-22; not reproduced, plan 514]

The owner could not drop `liquidEngine2-2_v2` anywhere but on an attach node. Plan 514 dropped every catalogue part
loose in the sim path (all pass) and found its stack-only attach rules are not the cause; not tried in the live editor.
Needs the owner's exact steps (which variant, dragged from the catalogue or picked off the craft, where released).
Plan 612 also tried: the screen-projected hover rule over a 24 x 16 m grid of cursor positions (0.5 m steps) around a pod + tank craft, for 4 held rotations: the Poodle-class engine offers no snap
(so a loose drop) at 97 % of positions, the same as a tank, a pod and two other engines; every engine in the catalogue committed loose with symmetry counts 1 to 4 and 3 rotations adds exactly one part
outside the craft. Open question left: the live head only (what the ghost's colliders or the picked-off path do); the sim rules do not refuse it.

### Sound that is still missing - [data or sim missing]

Other vessels never burn in the sim (only the controlled vessel thrusts), so a stage left behind is silent. No data file names a clip for crew and EVA (jetpack, footsteps), docking, or the 104 `EFFECTS` groups no module names (`docs/29` section 8 question 2); those stay undone because the install holds no data to take them from. No occlusion. Plan 620 did the listener effects (a low-pass on the effects bus by air density, a further cut and -6 dB in the cockpit view; values `[H]`, the install holds none). Plans 504 and 617 did the ambience beds (hub day and night, editors, menu, four space tracks) and Doppler.

### Five bodies turn with an assumed day: owner measurement needed - [blocked, plan 347]

Every body now turns with the rotation period stored in its `CelestialBody` object (`docs/15` section 11). Four bodies (ids 6, 9, 13, 14) store a 100 s placeholder, not a period: `StockBodyConfigGenerator.ResolveRotationPeriod` turns them once per orbit about their parent (`[H]`, a guess that they are locked to their orbits). Id 12 stores the home body's 21,600 s, probably a copied default, and uses it. **Owner measurement needed: one sidereal day for ids 6, 9, 12, 13, 14** (an observation record in `docs/observations/`); add a `RotationPeriods` row with the record as its `Source` and the row wins. [blocked]

### A moving servo on a large craft still costs about +1 ms and 0.35 MiB a step on 600 parts - [found 2026-10-21, plan 469, narrowed by plans 474, 476 and 499, verified]

On the 600-part benchmark craft with a chain of 20 hinges (`RoboticsPerf469Tests`, `PERIAPSIS_BENCH_CRAFT`) one hinge moving costs about 1 to 2 ms more than the craft with the same 20 servos at rest (the timings swing with other agents' runs, the allocation does not) and allocates 333 KiB a step against 140 KiB at rest (830 and 365 before plans 499 and 500); all 20 moving the same. What the drag occlusion, hull points, electrical snapshot, deploy cubes, the centre of mass, the inertia, the re-posed list, the ground clearance, the body-frame view, the link motions and the thermal step do for a pose change is local or cheap now. Per-step allocation still left (KiB, one hinge): `rob.servos` 89, `pw.live-mass` 78, `rob.commit` 70, `cm.follow` 67 (contacts, cubes and enclosures at the moved parts, 0.14 ms), `do.upd-reductions` 54, and the aero sample reads each moved part's link chain per stage (a part on k moving links costs k motions). A 60 to 100 part craft pays a sixth of it.
### Rotor blade aero is a little over its budget on a rotor with fewer blades than azimuths - [found 2026-10-21, plan 469, verified]

A rotor with fewer blades than azimuth samples (8) still sweeps each blade through all 8, and a steering blade adds two response samples per azimuth, in the vessel's aero sample (once per integrator stage), in `StepRotors`' torque sample and in the steering authority. Stock crafts pay little (`Kerbodyne Rotodyne` 0.22 ms in `StepRotors`, `Val-Thopter` 0.06 to 0.09). Ideas: one sample serving both uses (a one-step lag, `[H]`), the steering response and authority kept while pitch, spin and flow are unchanged, no torque sample for a rotor at rest with a zero target in still air, the rotors sampled in parallel (deterministic: a rotor's sum stays in blade order).

### Stock `Val-Thopter` hovers, but not as the original does yet - [found 2026-10-21, plan 470, [H]]

It lifts off and holds a hover (a 30 s `-harness launch -site runway` at `PERIAPSIS_LAUNCH_THROTTLE=0.035`: off the runway at 3.3 s, 4 to 7 m up for 18 s, attitude within about 15 degrees), and what is left is not the tumble:

- **Full throttle does not lift it** (`-harness launch`, throttle 1: 0.97 of the weight on the runway, 0.79 at 1 km; the craft sits or sinks). Plan 495 checked the blade model and found it consistent: the curve argument is the sine of the angle of attack (the install's default set has its keys at sin 15, 30, 45 degrees), a blade in hover meets the air in its rotor's plane so its angle of attack is its pitch, the deflection is added to the angle as the wing path does, the rotors hold the saved 460 rpm, and the tip Mach is 0.85 (the fan blade's `liftMachCurve` is flat at 0.2 to 0.27 there). The fan blade's lift peaks at 4.6 degrees (15 kN for the side rotors at throttle 0.05, 1.8 of the weight) and falls to 0.43 of that at the KAL's 20 degrees (a fifth of the throttle: the play head is the throttle times the program's 5 s, the keys end at 1 s). So the saved values cannot give a climb at full throttle with this curve, `[H]` which means either the original reads one of three things differently, none of which the install's files settle: the vessel's Mach instead of the blade's (a hovering craft at Mach 0, five times the thrust: the craft would then lift at a throttle of about 1 percent and have a huge surplus at 20 degrees), the throttle's span (the track's last key at 1 s instead of the program's 5 s: hover at 15 percent, full throttle unchanged), or a deploy angle that is not the blade's pitch in degrees. An owner reading of the helicopter's thrust or climb against throttle (hover throttle, and full-throttle climb rate) would pick between them.
- **The altitude does not settle at a fixed throttle**: at a fixed collective the assist trim must carry the thrust's pitch moment (380 N m at rest), which grows with the craft's drift (1300 N m after 18 s at throttle 0.03, past the reaction wheels and the blades' 1.8 degrees), so the tilt grows from 5 to 20 degrees in every run (plan 495 trace, throttle 0.03: up 19 m in 10 s, down again as the tilt grows, over at 20 s), and a touchdown with thrust on tips the craft over. No rotor flapping is modelled (the speed stability a real disc has); a pilot's stick is not simulated by the harness.
- `precessionControl` (saved True on the first rear rotor's blades) is read nowhere (`docs/39` section 5c).

### Engine and heat glow: what plan 295 left out — [found 2026-10-16, plan 295]

- Eight named clips do not exist in their models (v2 Mainsail, `solidBooster_v2`, two pointy cones and the standard cone, `S2-17Emissive_ESA`, the deprecated LV-909's `HeatAnimatioEmissiveLiquidEngine3`), so those parts never glow. The turbofan's fan spin (`TF2FanSpin`, `affectTime = false`, `baseAnimSpeed 0.01`, `baseAnimSpeedMult 100`, `animWrapMode 2`) sets a speed, not a position, and is not played; how those three numbers make a spin rate is not in the install's files `[H]`.
- The lag unit (`responseSpeed` closes that fraction of the gap per 1/60 s: 16.7 s for the stock 0.001), the heat ramp (the tint's, 0.5 to 1 of the limit; `ModuleAnimateHeat` carries only `ThermalAnim`, no number to read) and sampling the clip at position times its length are chosen, not measured `[H]`. Compare against a reference play of one engine (glow after 5 s and 20 s at full throttle) and adjust `PartGlow`.
- Unity was compiled offline (C# 9) but not run: `PeriapsisHarness.GlowReport()` is ready for a pad read at throttle 0 and 1.

### (Unity, frozen) EVA in the Unity head not re-checked after plan 285 — [not run, plan 285]

Plan 285 moved Unity's crew input and camera-switch rules into `sim/Presentation`; the MCP bridge was not connected, so Unity parity on the harness `eva` steps was not run.

### (Unity, frozen) Unity sky reads ~10 levels brighter than the shared rule; Unity's sun light read 88 degrees up for a 70 degree site sun — [measured 2026-10-16, plan 283; read over plan 293; fixed in code plan 302, NOT measured in Unity]

Noon sky (sun 70 degrees) away from the sun: Unity was a near-constant 9-11 (of 255) higher per channel than Godot at every height up to 40 km, nothing above the air; the light read 88 degrees up while the site sun was 70.

Plan 302 (code only, the MCP was down): **one cause.** The shell's sun is `-light.forward` (`BodyRenderer.RefreshAtmospheres`), and the light was aimed from `TryInertialSunDirection` (camera origin and a display angle), not
the snapshot's sun direction. A sun too high puts the sun halo's wide lobe (0.15 c^30 x 6, a neutral white, only inside the air) into a view looking away from it: on the CPU twin, view 75 degrees up, sun 70 -> under 1 level;
sun 79 -> +10 neutral at 15 m and at 40 km (11,12,13 against 1,1,3); sun 88 -> +60. That is the measured signature (neutral, height-independent, zero above the air). Nothing behind the shell adds it (the skybox is black
faces with sparse stars, the shell is unlit, ambient never touches it). The light now takes the snapshot direction (`SunLightRules.DirectionToSun`, `BodyRenderer.TrySnapshotSunDirection`), falling back to the inertial rebuild
only with no craft snapshot. Still to do with the MCP up: log the light's elevation and capture `CaptureSky` at 15 m and 40 km; if a 70 degree light still leaves a gap, the display angle (`_displayThetaRadians`) is next.

### (Unity, frozen) Unity map: patch start and Sun-focus camera distance not measured in the Editor — [plan 298]

The Unity patch-centre and focus-clamp changes are compiled but were not run in Unity (MCP was down): patch start versus vessel line end, and the camera distance after focusing the Sun, are unmeasured. The Unity ghost (manoeuvre) patch still draws about the captured body positions.


### (Unity, frozen) Vessel editor (Unity): rotating a loaded plane hides the nose gear — [reported, owner 2026-10-14; not reproduced]

After the owner rotates a plane loaded into the Unity SPH (`EditorLoadCraft`), the nose LY-10 gear disappears. The plane looks right when launched.
- Measured in the Unity SPH right after load: all three gear span Y -1.102...+0.232 m in the part frame, identical to the reference Deployed drag cube. The
  `WheelCollider` transform is zeroed (plan 236), `WheelRetract` is at 85 degrees (extended), and `SuspensionPivot` is at its local rest (0, 0.062, 0.925).
- The Godot editor does not show it: after a 20 degree roll, a 20 degree pitch and a 70 degree camera orbit all three gear parts keep 13 of 13 meshes visible and inside
  the view (`editor-plane`, plan 299). The Unity bridge was down for plan 299, so the Unity side is unchecked.
- Candidates, Unity only: the editor preview re-posing the gear or the plan-237 linked-mesh presenter against the rotated root; renderer bounds not refreshed after child
  transforms move, culling the nose gear; the plane, which was drawn nose-down until plan 299 and so had its nose gear lowest, pushed into the floor by a rotation.
  Recheck first on a plan 299 build: load the `Aeris 4A`, rotate the root, look for the nose gear.
- Compatibility (plan 299): SPH `.craft` files saved by either head before plan 299 were written in the old frame and now load rotated 90 degrees; VAB and stock files are unaffected.

### `Aeris 4A` with assist off: nose settles at AoA -1.2 degrees and rings (zeta 0.26) - [plan 355, 2026-10-19]

Plan 355 fixed what the owner sees with assist on (its default): stick centred holds altitude, a full pull settles, a sideslip turns into the airflow. With assist **off** the airframe is what the data describe and it differs from the original as the owner describes it: hands off it settles at AoA -1.2 degrees and descends (level at 300 m/s needs +4.1; 20 % back stick holds it), and the short period (2.1 s) rings with damping ratio 0.26 (a sharp full pull overshoots about 50 %). Centre of mass, centre of lift (0.87 m behind at AoA 0, picture 0.84) and whole-craft lift (within 1.085 to 0.984 of the readings) all agree with the references, so if the original holds level with assist off something unmodelled adds about 125 kN.m of nose-up moment at 300 m/s. Needed from the owner: the stock `Aeris 4A` in the original with SAS off, gear up, 5.8 km, 300 m/s, full fuel: the neutral-stick pitch angle and the flight-path angle (so AoA), and the period of the pitch oscillation after a tap. Also open: the scalar moment of inertia is 4.3 times the roll value of the part tensor (roll is slower than a real plane's). See `docs/plans/355-plane-handling.md`.

### (Unity, frozen) Atmosphere rendering: plan 305's changes not seen in Unity, two views not captured - [plan 305, 2026-10-16]

Plan 305 changed the shared sky rules (green absorption, green wavelength 0.59, the thin-air floor 0.15, the star fade, the star disc on the light's direction). Godot was measured; Unity only compiles.

- Not run in Unity: the sun disc against its glow, the shader's new green absorption (HLSL is not compiled offline), the noon horizon and sunset hue, the thin-air body's limb (`CaptureSky`; the MCP's editor was on another checkout). Needs the owner's eye for the hue and the limb strength.
- Not captured as pictures: the night side from orbit and looking down from inside the shell (rules tests only, `AtmosphereRules305Tests`). Unity's frame time in orbit is not measured.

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

### Godot hub: the GPU takes 22 ms at Medium and 12 to 17 ms at Low on the laptop, 47 % of it the terrain's pixel shader - [found 2026-10-21, plan 466]
`-harness tour -tour-ab-only " " -tour-quality 1 -tour-size 1920x1080` (every switch off against the same scene, alternating; `PERIAPSIS_AB_REPS` for more pairs) on the integrated-graphics laptop, GPU ms of the fresh hub: **Medium 22.5 to 23.9 ms (about 40 fps), Low 12 to 17.6 ms** (the same build differs by that much between runs because other processes share the GPU: only the ratios inside one run mean anything). Medium, of 22.5 ms: the home body (terrain, water, the sky shell and the buildings, all under its node) is 85 %; its terrain pixel shader about **10.6 ms** (the ground noise 5, the detail textures 2, the biome dressing 1.4, the rest 2); the terrain's lighting and shadow reception 2.4; its triangles and raster work 3.4; the water 1.4 (6 %); the atmosphere shell 1.4 (6 %, sky pixels only); FSR's upscale 2.4 (11 %: 77 % bilinear is 0.89 of FSR's time); the 2D interface, the stars, the buildings, the sun shadows (4 %), the distance haze and anisotropic filtering together under 5 %. 75 % of the time follows the pixel count (50 % render scale: 0.58). The depth prepass is what keeps it at 22 ms: off, the hub takes 46 ms. Tried and found neutral (A/B of 12 pairs, 0.994, range 0.93 to 1.06): sharing the coordinate products of a noise cell's eight corners (22 integer multiplies a lookup, not 40) and writing the ground noise's octaves out instead of looping over constant arrays: the driver already did both. Plan 502 baked the ground colour of the chunks without shore or snow (a layer of a texture array each, made on a background thread); what is left needs fewer pixels, not cheaper ground: the chunks with a shore or snow still run the full ground shader, the detail textures run per pixel on the near chunks, a cheaper upscale than FSR (a visible softening, the owner's call), and culling chunks beyond the horizon (about 2 %, the far levels 0 to 4 are 77 of the 213 drawn chunks). The harness's frame-time columns stop at 16.65 ms even with the vertical sync set to disabled (a 60 Hz cap on the background window): only the GPU column shows what a change saves. [verified on the laptop]

### Large craft: what is left after plan 618 (the 600-part benchmark craft, laptop, Low: script 10 to 11 ms a frame on the pad and in the launch, a stage press 30 to 45 ms) - [found 2026-10-20, plan 391; narrowed by plans 401, 456, 468 and 618]
A stage press of the 600-part craft is now 31 to 45 ms of wall time in the first four presses and 25 to 37 ms in the later ones on the laptop (a shared machine; `origin/main` before plan 618 read 69 to 134 and 55 to 60: the hull's support points of plan 541 took 36 to 82 ms of each press, now 1 to 2). What a press still does: the world split (1 to 2 ms), the drag occlusion (1 to 1.5), the HUD's stage rows (0.5 to 1), the electrical snapshot (0.9 to 1.6), the primary's layout (1 to 2), the collision spheres of the new list (`fp.get-spheres`, 4.5 ms on the first press), the thermal exposure (`ts.exposure`, 0.1 ms a frame all the time) and the garbage collections that land on a press frame (2 to 8 ms: 1 MB a frame is allocated in the launch, of which the frame's snapshot is 270 KiB, the landing aids' recomputation every 0.4 s 1.6 MB, the HUD 230 KiB, `advance-powered` 130 KiB). The first debris that hits the ground costs one frame of 70 to 140 ms (`effects`: 118 methods compiled on the main thread and the first smoke of an impact; the JIT warm-up does not cover it). Steady frames: debris is 25 pieces (565 parts) a frame in the launch and each takes about four physics sub-steps, so `aero.sample` is 105 calls and 3 to 4 ms a frame (about 1.2 microseconds a part and call: the drag cube, the body lift and about eight string-keyed lookups; caching the lookups per occlusion record would save about a fifth and risks a stale answer when the session changes a dictionary in place, so it was not built); the debris vessels' nodes (`others-update`) are 1.0 to 1.4 ms, the primary's `vessel-update` 0.9 to 1.2 and the HUD 0.9 to 1.2. `PERIAPSIS_PART_LAPS=1` lists the per-part scopes of the posing (each lap reads the clock and the 13 laps of 600 parts add 1 to 2 ms to the frame, so the per-part numbers are an order and not a cost; the sums of a few per-part ideas, a lazy plume exit and a chute that writes only a change, were 0.3 to 0.6 ms of the 12). Per-part nodes: 8,900 tree nodes for 600 parts; the parts that gimbal, deploy, open a chute, light, glow, link or burn (about 60 % of the benchmark craft) keep their trees because the code that animates them holds nodes of them, so merging meshes means rewriting those captures. The first build of the 600 parts is 1.4 to 1.9 s (the 44 part templates 0.55 s, the plumes of 142 engines 0.25 s: a plume measure per part definition would need a key that includes the variant and the shroud state). The owner's desktop (5800X3D, 9070 XT, High) has not been measured after plans 391, 401 and 618. [verified on the laptop]

### Godot hub: a fresh hub holds 3.3 to 3.6 GB of working set - [found 2026-10-18, plan 345; narrowed by plan 461]
0.47 GB of it is the managed heap once collected (it was 1.28 GB: whole reads of the install's 526 MB `sharedassets9.assets`, plan 461); the rest, some 2.8 GB, is native (textures and meshes of the space centre, the install's detail textures, the driver's share of system memory on an integrated GPU, the JIT warm-up's code) and was not looked into: the process's working set does not fall after a collection (3.28 GB before, 3.21 after). Not a leak (it does not grow with the session beyond 0.3 GB). [verified]

---

This list holds open defects only; missing features and design gaps are plan stubs in `docs/plans/backlog/`. A
plan that fixes an entry deletes it here and names it on the plan's `**Fixes:**` line; the plan's Problem and Outcome
are the record. Entries fixed before 2026-10-09 are in git history
(`git log -S "<title>" -- docs/plans/known-bugs.md`).
