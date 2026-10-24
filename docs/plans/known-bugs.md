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

### Revert to launch once placed the craft high above the runway and dropped it - [reported, owner 2026-10-24; not reproduced]

After getting stuck on the level-2 runway's edge (since fixed, plan 584), "Revert to launch" put the craft high above the
runway and it fell hard. Not reproduced; revert reads nothing from the craft (plan 584). Repro idea: revert while wedged.

### Three stock planes tip back onto their tail on the runway - [found 2026-10-23, plan 541, not diagnosed further]
Ravenspear Mk1, Ravenspear Mk3 and Thunderbird spawn level, then pitch up 17, 2.5 and 11 degrees within 5 s and stay: nose wheel load 0, one hull point (the engine's tail tip) in contact. Their centre of mass is at or behind the main gear line in the sim (Thunderbird: CoM z -4.69 against main gear -4.67). Check the sim's CoM (dry masses, fuel masses, part `physicsSignificance`) against the original's on these three, and the gear's reach, before touching the hull.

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

Other vessels never burn in the sim (only the controlled vessel thrusts), so a stage left behind is silent. No data file names a clip for crew and EVA (jetpack, footsteps), docking, or the 104 `EFFECTS` groups no module names (`docs/29` section 8 question 2). Not played: the night space-centre bed, the menu bed, `KSP_SpaceAmbience02..04`; no listener effects (cockpit versus outside, vacuum low-pass) or occlusion. Plan 504 did the ambience beds and Doppler.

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

### Godot hub: the space centre's buildings keep the CPU at about 16 ms a frame - [found 2026-10-18, plan 345; narrowed by plan 505]
Plan 505 (desktop, Low, 1600x900, `PERIAPSIS_FRAME_PROF=1 -harness tour -tour-bodies 0`; `[hub-prof]` lines on stdout): the hub's script work is 1.1 to 1.8 ms a frame (home terrain update 1.1, camera 0.2, sky 0.15, the rest under 0.1) and the renderer's CPU 2.7 ms, so about 4.5 ms; the 16.67 ms frame there is the background window's 60 Hz hold, not CPU. A still camera no longer re-runs the terrain quadtree (about 0.5 ms saved, noisy). The laptop's 16 ms CPU figure has not been reproduced below the draw-call count; measure it there with the same scopes. Earlier findings:
With the GPU out of the way (Low preset, 1920x1200, no other process) the hub still takes 16.7 ms: 442 draw calls (522 in the hub view of the laptop today), 300 of them the facilities' meshes (11 buildings, 301 surfaces), none batched or instanced, drawn again in the shadow pass; the tracking station (7 calls) takes 2.6 ms. Merging the static meshes of a building per material was built and measured (plan 461) and is not the lever: each object carries its own materials, so 301 surfaces become 283 (522 draw calls in view become 506, the render thread's CPU 4.5 to 3.4 ms, inside the noise), and a merged building is culled and ray-cast whole. What would cut draw calls is one material per building (a texture atlas), or hiding small objects beyond a distance; plan 466 measured that the buildings cost the GPU nothing (all 303 of their draw calls hidden: GPU 1.00 of the hub's), so on the laptop this is a CPU matter only. The owner's CPU-bound 16 ms has not been profiled below the draw-call count. [verified on the laptop]

### Godot hub: the GPU takes 22 ms at Medium and 12 to 17 ms at Low on the laptop, 47 % of it the terrain's pixel shader - [found 2026-10-21, plan 466]
`-harness tour -tour-ab-only " " -tour-quality 1 -tour-size 1920x1080` (every switch off against the same scene, alternating; `PERIAPSIS_AB_REPS` for more pairs) on the integrated-graphics laptop, GPU ms of the fresh hub: **Medium 22.5 to 23.9 ms (about 40 fps), Low 12 to 17.6 ms** (the same build differs by that much between runs because other processes share the GPU: only the ratios inside one run mean anything). Medium, of 22.5 ms: the home body (terrain, water, the sky shell and the buildings, all under its node) is 85 %; its terrain pixel shader about **10.6 ms** (the ground noise 5, the detail textures 2, the biome dressing 1.4, the rest 2); the terrain's lighting and shadow reception 2.4; its triangles and raster work 3.4; the water 1.4 (6 %); the atmosphere shell 1.4 (6 %, sky pixels only); FSR's upscale 2.4 (11 %: 77 % bilinear is 0.89 of FSR's time); the 2D interface, the stars, the buildings, the sun shadows (4 %), the distance haze and anisotropic filtering together under 5 %. 75 % of the time follows the pixel count (50 % render scale: 0.58). The depth prepass is what keeps it at 22 ms: off, the hub takes 46 ms. Tried and found neutral (A/B of 12 pairs, 0.994, range 0.93 to 1.06): sharing the coordinate products of a noise cell's eight corners (22 integer multiplies a lookup, not 40) and writing the ground noise's octaves out instead of looping over constant arrays: the driver already did both. Plan 502 baked the ground colour of the chunks without shore or snow (a layer of a texture array each, made on a background thread); what is left needs fewer pixels, not cheaper ground: the chunks with a shore or snow still run the full ground shader, the detail textures run per pixel on the near chunks, a cheaper upscale than FSR (a visible softening, the owner's call), and culling chunks beyond the horizon (about 2 %, the far levels 0 to 4 are 77 of the 213 drawn chunks). The harness's frame-time columns stop at 16.65 ms even with the vertical sync set to disabled (a 60 Hz cap on the background window): only the GPU column shows what a change saves. [verified on the laptop]

### Large craft: what is left after plan 401 (the 600-part benchmark craft, laptop, Low: pad 17 ms, launch 20 ms) - [found 2026-10-20, plan 391; narrowed by plans 401, 456 and 468]
A stage press of the 600-part craft is now 70 to 80 ms of wall time in the first press and 45 to 70 ms in the later ones on the laptop (a shared machine; a branch of `origin/main` before plan 468 read 100 to 120 and 55 to 100). What a press still does in proportion to the parts the craft has: the drag occlusion (1 to 3 ms), the world split (0.4 to 1.4), the HUD's stage rows when the tank list changes (0.5 to 1.2), the contact classification (0.3 to 1.2), the electrical snapshot (0.6 to 2.8), the snapshot's static parts and the part transform writes after the centre of mass moves (1 to 2): each a few microseconds a part of dictionary work, none the one to take. A drag occlusion and a split that update the last result instead of making a new one were designed in plan 468 and not built (an equal result needs the old order of the parts and of the contacts). What a press leaves behind costs every later frame: the debris physics (`pw.nearby`, 3 to 9 ms with eight pieces of 400 parts) and the debris vessels' nodes (`others-update`, 6 to 12 ms): not looked at below the scope. Per-part nodes: 8,900 tree nodes for 600 parts; the parts that gimbal, deploy, open a chute, light, glow, link or burn (about 60 % of the benchmark craft) keep their trees because the code that animates them holds nodes of them, so merging meshes means rewriting those captures. The first build of the 600 parts is 1.4 to 1.9 s (the 44 part templates 0.55 s, the plumes of 142 engines 0.25 s: a plume measure per part definition would need a key that includes the variant and the shroud state). The owner's desktop (5800X3D, 9070 XT, High) has not been measured after plans 391 and 401. [verified on the laptop]

### Godot hub: a fresh hub holds 3.3 to 3.6 GB of working set - [found 2026-10-18, plan 345; narrowed by plan 461]
0.47 GB of it is the managed heap once collected (it was 1.28 GB: whole reads of the install's 526 MB `sharedassets9.assets`, plan 461); the rest, some 2.8 GB, is native (textures and meshes of the space centre, the install's detail textures, the driver's share of system memory on an integrated GPU, the JIT warm-up's code) and was not looked into: the process's working set does not fall after a collection (3.28 GB before, 3.21 after). Not a leak (it does not grow with the session beyond 0.3 GB). [verified]

---

This list holds open defects only; missing features and design gaps are plan stubs in `docs/plans/backlog/`. A
plan that fixes an entry deletes it here and names it on the plan's `**Fixes:**` line; the plan's Problem and Outcome
are the record. Entries fixed before 2026-10-09 are in git history
(`git log -S "<title>" -- docs/plans/known-bugs.md`).
