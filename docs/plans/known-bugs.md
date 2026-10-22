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

### Flight pause menu: put "Recover vessel" at the top when recovery is possible - [reported, owner 2026-10-22; owner design choice]
In flight, the Esc menu should list "Recover vessel" first whenever the active vessel can be recovered (landed or
splashed on the home body, same rule as the existing recover action). Hide it when recovery isn't possible, or grey it
out with the reason. It's the same action as the HUD and part-window recovery, and still opens the recovery popup.

### Going on EVA from a capsule whose hatch faces down in the water shoves the capsule up out of the water - [reported, owner 2026-10-22]
With a splashed-down capsule lying hatch-down, going on EVA forces the capsule up out of the water, and it stops floating
normally. Likely cause: the kerbal spawns at the hatch, under the capsule or inside its collider, and the overlap
resolution pushes the capsule up. Fix: when the hatch is blocked or underwater, place the kerbal at the nearest free
spot (beside the capsule at the waterline), or refuse with "hatch is obstructed" as the original does. Never let the
spawn push the vessel. Add a test with a splashed capsule rolled hatch-down: EVA must not change the capsule's vertical
velocity beyond a small tolerance.

### Science buttons should show how much science is still to gain - [reported, owner 2026-10-22; owner design choice]
Experiment buttons (Crew report, EVA report, Surface sample, Mystery Goo, Science Jr., EVA science and so on) should show
the science still to be gained in the current situation and biome. For example "(5)" when 5 points are left, and "(0)"
when it has already been collected or transmitted to its cap. Compute it from the plan 404–407 science value: subject
value × remaining cap, after what is stored on board and in the archive. Recompute when the situation or biome changes.
Plan 439 already puts hotkeys in brackets on buttons, so show the science differently to avoid two bracketed numbers,
e.g. "Crew report (G) · +5" or a small science badge. This is an owner design choice, an improvement over the original.

### Editor part window: variant/colour buttons take too much room; use a dropdown - [reported, owner 2026-10-22]
The part window lists each variant (colour or material, plan 380) as its own button, which makes the window tall.
Replace the row of buttons with one dropdown showing the current variant's name, built with the UI kit. Choosing one applies it
as the buttons do now, symmetry copies and fairing shells (plan 485-fairing-build) included.

### Editor staging: dragging a whole stage highlights a stage instead of showing an insertion line - [reported, owner 2026-10-22]
When a whole stage is dragged in the editor's staging column, the stage under the cursor is highlighted. The drop
actually inserts the stage between two stages, so the highlight is misleading. While a stage is dragged, show an insertion
line between the stages where it will land, with no stage highlight. Keep the stage highlight for dragging a single part
icon, which joins the stage it is dropped on. Same rule in flight staging if it can be reordered there.

### Career bar numbers jump sideways while the green reward text shows - [reported, owner 2026-10-22]
Back in the hub after a contract, the career bar (science, funds, reputation) shows the green gain text, e.g. "+12,000".
That text pushes the numbers sideways, and they jump back when it fades. Give each value a fixed-width slot sized for
the number plus its gain, e.g. a minimum width and tabular (monospaced) digits, or draw the gain over or below the
number instead of inline. Nothing should shift while it shows or fades. Plan 485-harness-focus just moved the bar top
right; build on that.

### NERV's collision shape is too short: the engine bell sinks into the ground - [reported, owner 2026-10-22]
A NERV resting on the ground sits with its bell inside the terrain, so its collider doesn't reach the bottom of the
drawn model. Check how its collision shape is built (the .mu colliders or the drag/hull points used for ground contact)
against the drawn mesh bounds. Then audit all engines for the same gap: a harness lists each part's collider bottom
against its mesh bottom.

### Part previews of the radial parachutes (Mk2-R, Mk12-R) show their back side - [reported, owner 2026-10-22]
The part-list preview of the Mk2-R and Mk12-R radial parachutes shows the side that mounts against the hull, not the
front. Radial parts face outward along their surface-attach normal, and the preview camera pose doesn't account for that.
Plan 353 fixed the cockpit preview's forward. For surface-attached radial parts, turn the preview so the side away from
the `srfAttach` node faces the camera. Check the other radial parts too (RCS blocks, radial decouplers, lights,
ladders, radial engines).

### Editor facility-limits line is redundant and cluttered - [reported, owner 2026-10-22]
The editor shows one long line: "Vehicle Assembly Building 1, Launch Pad 1: parts 9 of 30, mass 9.22 of 18 t, height 4.8
of 20, width 4 of 21.2 m" (plans 417/423). There is only one VAB, and the title bar already says which building it is, so the
building name and level are noise. Show only the limits, compactly, e.g. "Parts 9/30 · 9.2/18 t · H 4.8/20 m · W 4.0/21.2 m".
Merge them into the craft summary pill that plan 485 moved top left instead of a separate line. Colour a value amber
near its limit and red over it, and keep the full wording, with building and pad level, in a tooltip.

### Being on the launch site doesn't satisfy "Landed at Kerbin" - [reported, owner 2026-10-22]
A contract asking for "landed at Kerbin" is not met while the vessel stands on the pad or runway.
`ContractSituationOf` (`sim/Presentation/DemoFreePlaySession.Contracts.cs`) reports the pad deck as its own
launch-site situation, so the landed check fails. Owner: being at the launch site should count as landed. Make a landed
requirement accept the launch-site and prelaunch situations too, while a "at the launch site" requirement still only
accepts the pad or runway. Check the situation row (plan 484 and the editor contracts panel) shows green on the pad.

### Editor: a part flipped upside down won't attach to a stack node (NERV on a tank's top) - [reported, owner 2026-10-22]
Capsule, then FL-T100 on top, then a NERV held upside down over the tank's top node. The node marker is not grey, so the
pair is legal, but the part won't connect. `EditorPlacement`'s mating-node choice (`TryGetMatingNode`) probably picks
the held part's node from its unrotated orientation, e.g. the engine's top node to meet the tank's top. It should
use the held part's current rotation: a flipped engine mates with its bottom node, the one that now faces the parent node.
The snap pose must use that node too. Add a test: tank top node, engine rotated 180°, expect a snap with
the engine's bottom node. Check radial-symmetry and SPH (horizontal) rotations as well.

### Editor refuses stack nodes of very different sizes (10 m heat shield on a capsule) - [reported, owner 2026-10-22; read in code]
Holding the 10 m heat shield over a capsule's top node shows the node grey, meaning not allowed. `EditorPlacement.EvaluateStackMate`
uses `AttachmentCompatibility.Evaluate`, and its size rule refuses node sizes more than one class apart. That rule is a
documented guess ("node sizes differ by more than one class", confidence not Confirmed). The original lets mismatched node
sizes attach, so drop the size gate from the legality check. Keep only the confirmed kind gate (attach rules: stack,
surface and so on) and node occupancy. Size can still steer which node snaps first when several fit. Update the tests
that pin the size refusal.

### The 10 m inflatable heat shield is not deployable; staging it decouples it - [reported, owner 2026-10-22]
The 10 m heat shield inflates in the original (ModuleAnimateGeneric / deployable heat shield module, check its cfg).
Ours doesn't deploy, and staging it drops it like a decoupler. Check its modules in the install cfg: a shield that is also a
decoupler should deploy on its first stage and decouple only on a later one, or only through its own action, as in
the original. Model the inflated state's shape, drag and heat area, and save the deployed state. Check the other
deployable heat shields too.

### The sun is drawn many times too large in space; it should match its angular size - [reported, owner 2026-10-22]
From near the home body the sun's disc should be about as large as the Mun's: from our body data, about 2.2° for the
sun versus about 1.9° for the Mun at its orbit. In space the sun shows as a white glow several times wider, while the
Mun is near its true size (owner screenshot). Draw the sun disc at its true angular size
(2·atan(R/d) from the body data), with a separate, fainter glare/bloom halo around it that doesn't read as the disc.
Check the sky/sun shader, and the flight versus map views.

### Harness windows may come to the front again - [reported, owner 2026-10-22; not checked]
The owner sees Godot windows from agent runs that are no longer kept out of the way. `-harness` implies background mode
(plans 311/314: no focus, bottom of the z-order on Windows). Agents were told not to pass `-foreground`. Check whether
plan 477's staged graphics settings (display and window mode applied at start) override the background mode, and keep
harness windows from taking focus or the front.

### Settings Cache page is very slow to show its information - [reported, owner 2026-10-22]
Opening the Cache tab in settings (`SettingsCachePage`, plan 273) takes a long time before the sizes and counts appear.
Likely cause: it walks every file in the cache folder synchronously on the UI thread to sum sizes (the mesh and terrain
caches hold many files). Fix: compute the totals on a background thread and show "measuring…" until they arrive, or keep a
running total, e.g. a small index file the cache updates on write. Never block the frame.
**The rows don't add up to the total** (owner screenshot, 2026-10-22): Meshes 493 (31.6 MB), Textures 220 (1.20 GB),
Previews 504 (4.8 MB) and Index 1 (4.9 MB) make 1,218 files and about 1.24 GB, yet Total reads 62,418 files and 1.54 GB.
About 61,200 files and 300 MB fall in a folder the page has no row for, most likely the terrain or elevation cache's
many small files. Give every cache folder its own row (with "Other" for the rest) so the rows sum to the total. Check
whether that folder's file count can shrink, e.g. by packing tiles. It also explains the slow page.
**Settings window lets the pause menu show through:** behind the Cache page, the pause menu's buttons ("Settings",
"Save", "Display windowed", …) are readable through the settings panel. Owner decision: keep the panels translucent, and
hide the window that opened another while the new one is open. For example, the pause menu hides while Settings is
open and comes back when Settings closes. Apply this to every window opened from another, via the UI kit.

### Editor loading screen goes away before the editor has finished loading - [reported, owner 2026-10-22]
Entering the VAB/SPH shows the loading page (plan 420), but the editor becomes visible before the loading bar is
complete. Parts, the catalogue and the hangar are seen loading in. Keep the loading page up until everything the first
frame needs is ready: hangar scene, part catalogue tiles and icons, the loaded craft's meshes, lighting. Drive the bar from
those steps, and lift it only after one fully drawn frame. Check the other scene loads (flight, tracking station, hub) for the
same early reveal.

### Editor cost line sits in the middle of the view - [reported, owner 2026-10-22]
The editor's cost/funds line (plan 415, editor costs) takes space in the middle of the screen, where the layout keeps
clear for the craft. Move it to an edge, e.g. into the top bar next to mass and part count or into a corner,
following the editor's other readouts. Use the UI kit.

### Five bodies turn with an assumed day: owner measurement needed - [blocked, plan 347]

Every body now turns with the rotation period stored in its `CelestialBody` object (`docs/15` section 11). Four bodies (ids 6, 9, 13, 14) store a 100 s placeholder, not a period: `StockBodyConfigGenerator.ResolveRotationPeriod` turns them once per orbit about their parent (`[H]`, a guess that they are locked to their orbits). Id 12 stores the home body's 21,600 s, probably a copied default, and uses it. **Owner measurement needed: one sidereal day for ids 6, 9, 12, 13, 14** (an observation record in `docs/observations/`); add a `RotationPeriods` row with the record as its `Source` and the row wins. [blocked]

### A moving servo on a large craft still costs about +1 ms and 0.45 MiB a step on 600 parts - [found 2026-10-21, plan 469, narrowed by plans 474 and 476, verified]

On the 600-part benchmark craft with a chain of 20 hinges (`RoboticsPerf469Tests`, `PERIAPSIS_BENCH_CRAFT`) one hinge moving costs about 1 to 1.7 ms more than the craft with the same 20 servos at rest (origin/main before plan 476: 2.3 to 2.4 ms on the same machine; the timings swing with other agents' runs, the allocation does not) and allocates 830 KiB a step against 365 KiB at rest (987 before); all 20 moving the same. What the drag occlusion, hull points, electrical snapshot, deploy cubes (plan 474), the centre of mass, the inertia, the re-posed list and the ground clearance (plan 476) do for a pose change is local or cheap now; what is left, per step: the body-frame list for the aero sample, rebuilt for every part because each part's body-frame position is relative to the centre of mass that the move shifted (180 KiB in small blocks, 0.11 to 0.18 ms), the link motion of the moved parts in `BuildPartLinks` (100 KiB, 0.05 ms: a list and a dictionary entry per part the hinge carries) and the aero sample reading about 0.4 ms more than at rest for it, the contacts, cubes and enclosures at the moved parts (`cm.follow` 0.14 ms), the hull's changed blocks and the surface hold (0.05 and 0.09 ms over rest: the clearance still reads every part once for its bound). A 60 to 100 part craft pays a sixth of it. Directions: pass the aero sampler the assembly-frame parts and the centre of mass (it subtracts it per part) so the list is not rebuilt; keep the link motions per servo and let the sampler look the carried parts up through the rig.

### Rotor blade aero is a little over its budget on a rotor with fewer blades than azimuths - [found 2026-10-21, plan 469, verified]

A rotor with fewer blades than azimuth samples (8) still sweeps each blade through all 8, and a steering blade adds two response samples per azimuth, in the vessel's aero sample (once per integrator stage), in `StepRotors`' torque sample and in the steering authority. Stock crafts pay little (`Kerbodyne Rotodyne` 0.22 ms in `StepRotors`, `Val-Thopter` 0.06 to 0.09). Ideas: one sample serving both uses (a one-step lag, `[H]`), the steering response and authority kept while pitch, spin and flow are unchanged, no torque sample for a rotor at rest with a zero target in still air, the rotors sampled in parallel (deterministic: a rotor's sum stays in blade order).

### Stock `Val-Thopter` hovers, but not as the original does yet - [found 2026-10-21, plan 470, [H]]

It lifts off and holds a hover (a 30 s `-harness launch -site runway` at `PERIAPSIS_LAUNCH_THROTTLE=0.035`: off the runway at 3.3 s, 4 to 7 m up for 18 s, attitude within about 15 degrees), and what is left is not the tumble:

- **Full throttle does not lift it** (`-harness launch`, throttle 1: the rotors give 0.97 of the weight, the craft sits). The blades' lift peaks at about 6 degrees of pitch (7.3 kN a side rotor) and falls to 4.0 kN at 20 degrees, where the craft's KAL ends (a fifth of the throttle). Its description says the throttle controls lift, so `[H]` the original's lift peaks later (the lift curve's argument, or the zero-lift offset of a blade: a pitch of 1.8 degrees already gives 4 kN, which a flat blade on this curve would not); an owner reading of the helicopter's thrust against throttle would settle it.
- **The altitude does not settle at a fixed throttle**: a phugoid of about 7 s that grows until the skids touch, and a touchdown with thrust on tips the craft over (21 s in the run above). A pilot's throttle is not simulated by the harness.
- `precessionControl` (saved True on the first rear rotor's blades) is read nowhere (`docs/39` section 5c).

### Engine and heat glow: what plan 295 left out — [found 2026-10-16, plan 295]

- The throttle clips of the turbojet, turbofan and ramjet nozzles and fans move transforms and a light: not played. Seven named clips do not exist in their models (v2 Mainsail, `solidBooster_v2`, two pointy cones and the standard cone, `S2-17Emissive_ESA`), so those parts never glow.
- The lag unit (`responseSpeed` closes that fraction of the gap per 1/60 s: 16.7 s for the stock 0.001), the heat ramp (the tint's, 0.5 to 1 of the limit) and sampling the clip at position times its length are chosen, not measured. Compare against a reference play of one engine (glow after 5 s and 20 s at full throttle) and adjust `PartGlow`.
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

### Godot hub: the space centre's buildings keep the CPU at about 16 ms a frame - [found 2026-10-18, plan 345]
With the GPU out of the way (Low preset, 1920x1200, no other process) the hub still takes 16.7 ms: 442 draw calls (522 in the hub view of the laptop today), 300 of them the facilities' meshes (11 buildings, 301 surfaces), none batched or instanced, drawn again in the shadow pass; the tracking station (7 calls) takes 2.6 ms. Merging the static meshes of a building per material was built and measured (plan 461) and is not the lever: each object carries its own materials, so 301 surfaces become 283 (522 draw calls in view become 506, the render thread's CPU 4.5 to 3.4 ms, inside the noise), and a merged building is culled and ray-cast whole. What would cut draw calls is one material per building (a texture atlas), or hiding small objects beyond a distance; plan 466 measured that the buildings cost the GPU nothing (all 303 of their draw calls hidden: GPU 1.00 of the hub's), so on the laptop this is a CPU matter only. The owner's CPU-bound 16 ms has not been profiled below the draw-call count. [verified on the laptop]

### Godot hub: the GPU takes 22 ms at Medium and 12 to 17 ms at Low on the laptop, 47 % of it the terrain's pixel shader - [found 2026-10-21, plan 466]
`-harness tour -tour-ab-only " " -tour-quality 1 -tour-size 1920x1080` (every switch off against the same scene, alternating; `PERIAPSIS_AB_REPS` for more pairs) on the integrated-graphics laptop, GPU ms of the fresh hub: **Medium 22.5 to 23.9 ms (about 40 fps), Low 12 to 17.6 ms** (the same build differs by that much between runs because other processes share the GPU: only the ratios inside one run mean anything). Medium, of 22.5 ms: the home body (terrain, water, the sky shell and the buildings, all under its node) is 85 %; its terrain pixel shader about **10.6 ms** (the ground noise 5, the detail textures 2, the biome dressing 1.4, the rest 2); the terrain's lighting and shadow reception 2.4; its triangles and raster work 3.4; the water 1.4 (6 %); the atmosphere shell 1.4 (6 %, sky pixels only); FSR's upscale 2.4 (11 %: 77 % bilinear is 0.89 of FSR's time); the 2D interface, the stars, the buildings, the sun shadows (4 %), the distance haze and anisotropic filtering together under 5 %. 75 % of the time follows the pixel count (50 % render scale: 0.58). The depth prepass is what keeps it at 22 ms: off, the hub takes 46 ms. Tried and found neutral (A/B of 12 pairs, 0.994, range 0.93 to 1.06): sharing the coordinate products of a noise cell's eight corners (22 integer multiplies a lookup, not 40) and writing the ground noise's octaves out instead of looping over constant arrays: the driver already did both. What is left needs fewer pixels or fewer noise lookups per pixel, not a cheaper lookup: baking the ground colour of mid and far chunks into a texture when the chunk is built (the ground noise, detail and biome blocks then run only on the near chunks; large, and a C# port of the shader's colour function), the four coarsest noise octaves per vertex on chunks whose vertices are denser than a tenth of the cell (about 3 %), a cheaper upscale than FSR (a visible softening, the owner's call), and culling chunks beyond the horizon (about 2 %, the far levels 0 to 4 are 77 of the 213 drawn chunks). The harness's frame-time columns stop at 16.65 ms even with the vertical sync set to disabled (a 60 Hz cap on the background window): only the GPU column shows what a change saves. [verified on the laptop]

### Large craft: what is left after plan 401 (the 600-part benchmark craft, laptop, Low: pad 17 ms, launch 20 ms) - [found 2026-10-20, plan 391; narrowed by plans 401, 456 and 468]
A stage press of the 600-part craft is now 70 to 80 ms of wall time in the first press and 45 to 70 ms in the later ones on the laptop (a shared machine; a branch of `origin/main` before plan 468 read 100 to 120 and 55 to 100). What a press still does in proportion to the parts the craft has: the drag occlusion (1 to 3 ms), the world split (0.4 to 1.4), the HUD's stage rows when the tank list changes (0.5 to 1.2), the contact classification (0.3 to 1.2), the electrical snapshot (0.6 to 2.8), the snapshot's static parts and the part transform writes after the centre of mass moves (1 to 2): each a few microseconds a part of dictionary work, none the one to take. A drag occlusion and a split that update the last result instead of making a new one were designed in plan 468 and not built (an equal result needs the old order of the parts and of the contacts). The first press adds 7 to 20 ms of code and data touched for the first time: the first ground-contact solve after the clamps let go (3 ms), the first positional engine sounds (6 ms; a silent positional player played at load changed nothing), 11 methods the JIT list does not reach (3 to 5 ms: `System.SZArrayHelper` generics, the ground probes' `TryCast`), the first split and the first shrink of the vessel nodes (1 to 2 ms each). What a press leaves behind costs every later frame: the debris physics (`pw.nearby`, 3 to 9 ms with eight pieces of 400 parts) and the debris vessels' nodes (`others-update`, 6 to 12 ms): not looked at below the scope. Per-part nodes: 8,900 tree nodes for 600 parts; the parts that gimbal, deploy, open a chute, light, glow, link or burn (about 60 % of the benchmark craft) keep their trees because the code that animates them holds nodes of them, so merging meshes means rewriting those captures. The first build of the 600 parts is 1.4 to 1.9 s (the 44 part templates 0.55 s, the plumes of 142 engines 0.25 s: a plume measure per part definition would need a key that includes the variant and the shroud state). The owner's desktop (5800X3D, 9070 XT, High) has not been measured after plans 391 and 401. [verified on the laptop]

### Godot hub: a fresh hub holds 3.3 to 3.6 GB of working set - [found 2026-10-18, plan 345; narrowed by plan 461]
0.47 GB of it is the managed heap once collected (it was 1.28 GB: whole reads of the install's 526 MB `sharedassets9.assets`, plan 461); the rest, some 2.8 GB, is native (textures and meshes of the space centre, the install's detail textures, the driver's share of system memory on an integrated GPU, the JIT warm-up's code) and was not looked into: the process's working set does not fall after a collection (3.28 GB before, 3.21 after). Not a leak (it does not grow with the session beyond 0.3 GB). [verified]

---

This list holds open defects only; missing features and design gaps are plan stubs in `docs/plans/backlog/`. A
plan that fixes an entry deletes it here and names it on the plan's `**Fixes:**` line; the plan's Problem and Outcome
are the record. Entries fixed before 2026-10-09 are in git history
(`git log -S "<title>" -- docs/plans/known-bugs.md`).
