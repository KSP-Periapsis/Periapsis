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

### Part-test contracts can combine a ground situation with flight ranges, so they can never be completed - [reported, owner 2026-10-21]
A generated contract asked to test the Wheesley "splashed down at Kerbin" with altitude 4,000–8,000 m and speed
100–200 m/s. The altitude and speed ranges can't be met while splashed down (or landed). Confirmed in play: flying
within the listed altitude and speed did not complete it, so the hidden "splashed down" condition is enforced
(owner, 2026-10-21). In the original, landed and
splashed part tests carry no altitude band, and speed limits go with flying situations. Fix the generator (plans
421/422/426) so ranges are only attached to situations they can occur in, and add a test over many generated contracts
that every parameter set is satisfiable. Contracts already in saves are left as they are (owner, 2026-10-21: not important).
Second case seen: a test that requires altitude above 4,000 m "at the launch site", which means landed or prelaunch on the pad,
at about 70 m. Treat the launch site as a ground situation in the same rule.

### Fairing bases (e.g. AE-FF2): attach nodes in the wrong place, and no fairing build mode - [reported, owner 2026-10-21]
Seen on the AE-FF2, which came up through a test contract. It likely applies to every fairing base with
ModuleProceduralFairing: check all of them, and the cargo-bay-style fairings too.
1. **Nodes:** the AE-FF2 fairing base's green attach node draws inside the fairing shell, not at the top and bottom of
   the ring. Check the node positions read from its config (`node_stack_top` / `node_stack_bottom`, and any extra nodes
   ModuleProceduralFairing adds) against the drawn model. Check which transform or scale they're placed by, and whether the shell's
   own nodes are mistaken for the base's.
2. **Picking up:** a fairing base in the parts list or held should be the bare ring, without a generated shell.
3. **Build mode on placing:** placing a fairing base switches straight into fairing build mode. The player shapes the
   shell section by section with the mouse, as in the original. Right-click cancels build mode and keeps the
   fairing as built so far.
4. **Build mode later:** right-clicking a placed fairing base offers "Build fairing" in its part window, which re-enters
   build mode to reshape the shell.
5. **Material choice:** the fairing's material or colour choice (ModulePartVariants on the base; plan 380 variants)
   does nothing when selected. The shell keeps its look. Apply the chosen variant's material/texture to the generated
   shell panels as well as the base, and save it.
Working: deploying the fairing in flight looks good (owner, 2026-10-21).
The shell's sections and their saved form come from ModuleProceduralFairing's saved fields in stock `.craft` files
(read them, as plans 458/459 did for robotics). Keep plan 378's fairing work and existing saves loading as before.

### Editor: picking up a symmetric part of a loaded craft leaves its symmetry copies behind - [reported, owner 2026-10-21]
On a craft loaded from a `.craft` file, picking up one part of a symmetry group moves only that part. The other copies
stay attached. In the original, and for parts placed in this session, the whole symmetry set comes along. Most likely
the loader doesn't rebuild the symmetry links (the `sym` references in the `.craft` file) into the editor's symmetry
groups, or it rebuilds them only for parts attached in the editor (plans 353, 390, 393). Check the loader and the
grab path, and add a test that loads a stock craft with radial symmetry and checks that picking up one part removes the whole group.

### Pod part window is too tall and runs off small screens; it has noise rows - [reported, owner 2026-10-21]
The EVA kerbal's part window has the same problem, and worse ("HUGE"). It probably lists every inventory, science,
repair, flag, jetpack, chute, ladder and crew row added by plans 438, 447, 451 and 462. Apply the same fixes to it: clamp
and scroll, drop the text-only rows, and group into collapsible sections such as Science, Inventory and Actions.
Right-clicking a command pod opens a part window so tall that it goes below the bottom of the screen on smaller
displays. Fixes:
- Keep the window on screen: clamp it to the viewport, and give it a maximum height with a scroll area.
  `UiTheme.ScrollStep` sets the scroll speed floor.
- Remove noise rows. "Toggle cabin light: Light" is a text-only row, most likely the action's action-group assignment
  printed as info. The window also has a "Lights on" button for the same light, so the text row only repeats it.
  Drop text rows that just restate an action's name or group, and keep the button.
- Review the pod's row list for other rows like that (crew, inventory, science, experiments, repair, control from here)
  and group or collapse them. Follow how the original lists actions.

### Survey waypoints can't be set as a navigation target - [reported, owner 2026-10-21]
Survey contract waypoints already show on the map and in flight. They can't be selected as a target, like a vessel or body. The original lets you activate a
waypoint for navigation. When set as target:
- the navball shows a target marker and the HUD shows distance and bearing;
- the map shows it as the target;
- distance to the waypoint radius is shown, so the player knows when they are inside.
Set it from the map (click the waypoint), from the contract panel's waypoint row, or from the tracking station. Reuse
plan 416's navball targeting.

### Part windows show an animation's action-group name instead of its Deploy/Close button - [reported, owner 2026-10-21; read in install cfg]
The Mystery Goo's part window shows a "toggle" button the owner couldn't make sense of. Its `ModuleAnimateGeneric`
sets `startEventGUIName` = Deploy, `endEventGUIName` = Close and `actionGUIName` = "Toggle Cover". The action name is
only meant for action groups, but the part window shows it. The window should show one button labelled with the
start or end name for the animation's current state (Deploy when closed, Close when open), and use `actionGUIName` only in
the action-group editor. Check every part with `ModuleAnimateGeneric` (bays, lights, ladders, panels, landing gear)
for the same mistake, and make sure the button says what it does.

### Debris crashing into the ground has no explosion - [reported, owner 2026-10-21]
When debris (spent stages and broken-off parts) hits the ground hard enough to be destroyed, it disappears without
a fireball or sound. As in the original, a destroyed part should show an explosion and play a boom. Scale both by the
part's size and mass, and by the fuel left in it if that is cheap. Use the install's explosion effect and sound
assets if they exist, read at runtime. Apply it to every destroyed part, the active craft included, not only debris.
When many parts are destroyed in the same frame, merge or cap the effects so a big crash doesn't hitch. Check plan 430
(part breakage) and the existing crash path.

### Sun glint on water stays white at sunset - [reported, owner 2026-10-21]
When the sun is low, the sun and sky turn orange-red, but the sun's reflection on the water stays white. The water's
specular glint (plan 389 glint, plan 351 haze) should use the sun colour after atmospheric extinction along the sun's
path, the same colour the sun disc and the terrain light get. It should also dim with that extinction. Check that
the water reads the attenuated sun colour from the shared atmosphere rule instead of a fixed white light colour.

### Survey waypoints: tracking-station clutter, no link from the contract, and sites hard to tell apart - [reported, owner 2026-10-21]
Waypoints of offered (not yet accepted) survey contracts show in the tracking station, as in the original, but they
clutter it. Proposed (owner and orchestrator, 2026-10-21):
- **Filter:** a waypoint toggle in the tracking station with three states: All, Accepted only (default) and Off.
  Offered-contract waypoints draw dimmer than accepted ones.
- **"View in tracking station"** button on each contract, offered or accepted: it opens the tracking station centred
  on that contract's waypoints. Every waypoint stays visible, whatever the filter is set to, but the chosen contract's
  waypoints get a highlight outline (cyan, for example) so they stand out (owner, 2026-10-21). The highlight clears when
  another contract is chosen or the player clears it.
- **The other direction:** clicking a waypoint in the tracking station selects it and fills the side panel (as a
  selected vessel does). The panel shows the contract number and title, the site "n of m", what to do there, and
  buttons "Open in Mission Control", which jumps to that contract, and "Set as target". It also highlights the rest of
  that contract's sites in the same outline (owner, 2026-10-21). Use the side panel rather than a floating context menu,
  so it matches how the tracking station already shows vessels. A right-click menu with the same entries is optional. Pair it with "Set as target" (see the waypoint-target entry).
- **Telling sites apart:** today the text is only "Temperature site" or "Observational site". Add:
  1. a unique generated name per waypoint, from our own name list, not the original's;
  2. the biome and the distance and bearing from KSC in the text, e.g. "Highlands, 142 km W of KSC";
  3. "Site 2 of 4" numbering within a contract, with done/open state;
  4. a colour per contract shared by its markers and its contract row;
  5. an icon per experiment type (thermometer, barometer, observation) on markers and rows.
  Owner (2026-10-21): biome and distance on the marker label add nothing, because the map already shows where the
  point is. Several contracts can share a biome, so the label has to tell contracts apart. So the marker label is the
  unique site name plus the contract colour (1 and 4), and "Site n of m" (3). Biome and distance (2) go only in the
  contract's text in lists, where the location isn't visible.
  Decided (owner, 2026-10-21): numbering is the key. Each contract gets a short number, shown on its row in every
  contract list and panel (e.g. "#7 Survey near Highlands"). Each waypoint label carries the contract number and its site
  number, e.g. "7-2" or "#7 · 2/4", so a marker maps straight to its contract. The number stays the same for the
  contract's lifetime and is saved, and numbers are not reused while the contract is alive. Contract colour, unique
  site names and type icons are optional extras.

### Tracking station doesn't show launch sites - [reported, owner 2026-10-21]
The tracking station (plans 334, 344) shows no launch sites. As in the original, mark the launch sites on the home body
(KSC pad, runway and the other sites from plan 346) with icons and names, at least when zoomed in on the home body.
Use the same site list the launch-site picker uses, and hide sites that the game mode or facility level makes
unavailable, as the picker does.

### Mission Control: contract icons drawn upside down - [reported, owner 2026-10-21]
The contract/agency icons in Mission Control are upside down (not mirrored; owner corrected an earlier "flipped and
upside down"). Likely the texture origin issue other install textures had: DDS/Unity textures stored bottom-up and read
without a vertical flip. Check the icon loader against how the tech tree, part icons and flags (plans 350, 427) load
theirs. Fix it in the shared texture path rather than per screen. Dump the
loaded icons to a folder for the owner to confirm the orientation (see the memory note on dumping assets for visual ID).

### Contracts show no difficulty; the original shows stars - [reported, owner 2026-10-21]
In the original, each contract shows a difficulty rating of one to three stars (trivial, significant, exceptional) in
Mission Control and the contract lists. Our contracts have a prestige level internally (the contract generator's
trivial, significant and exceptional tiers, plans 421/422) but the UI doesn't show it. Show it as one to three stars on
every contract row and in the details, in Mission Control and the in-flight and editor contract panels (see backlog
`editor-contracts-panel`). Use the UI kit.

### Focused survey contracts are too hard for their reward (500 m waypoints) - [reported, owner 2026-10-21; owner design choice]
Focused survey contracts ask for readings within about 500 m of each waypoint. That takes a very precise landing or a
very long flight or drive, and the reward doesn't match. First check where the 500 m comes from: the install's
contract config (survey parameters in `Contracts.cfg` and similar), or a value of ours (plans 421, 426). If it's ours and
wrong, fix it to the install's value.
Owner design choice, an improvement over the original: split surveys into types with different trade-offs, e.g.
- a loose type: much larger waypoint radius, normal reward;
- a precise type: the tight radius, with a clearly bigger reward (funds, science and reputation).
Keep the radii and reward multipliers per type in one tunable place, and show the radius in the contract text and on
the waypoint marker.
Working (owner, 2026-10-21): survey contracts complete as expected, and reverting after a completed contract behaves
correctly.
Distance filter (owner, 2026-10-21): a survey close to KSC is easy to reach precisely, so it must not get the precise
type's small radius or bigger reward. Choose the type, and scale the reward, by distance from the launch site. Near KSC,
only the loose type with its normal reward. Far away, the precise type is allowed with its bonus. Put the distance
thresholds next to the radii and multipliers.
Difficulty stars follow the type (owner, 2026-10-21): the loose type keeps the low rating today's surveys likely have
(one star), and the precise, higher-reward type gets a higher star rating. Link this with the "Contracts show no
difficulty" entry.

### Craft in the VAB/SPH has a blue tint from sky reflections - [reported, owner 2026-10-21]
In the editor the craft looks blue-tinted, most likely from the sky's ambient light and reflections. The editor is
inside a building, so it should be lit by the hangar's interior. Check the editor's environment (plans 383, 409 editor
lighting and skybox): ambient light source, reflected light and sky contribution. Use a neutral or warm interior
environment instead (e.g. a fixed ambient colour, or reflection probe or cubemap from the hangar interior), so parts show their real
colours. Compare with the original's editor look.

### Part-test tracker says "not activated" when the real problem is the situation - [found 2026-10-21, owner report; read in code]
`ContractEngine.EvaluateTest` (`sim/Contracts/ContractEngine.Parameters.cs`) skips every vessel that is not at the
contract's body in its situation before it looks at activation, so the note stays "not activated" whether the part is
staged or not (owner saw this while flying for a "splashed down" test). The note should name the first unmet
condition in order:
1. wrong body or situation ("needs: splashed down at Kerbin, now flying");
2. the part not activated (staged, or the "Run test" action for unstaged parts);
3. the first altitude or speed limit that is off.
Working case confirmed in play: a Mainsail test (flying, 4,000–8,000 m, 100–200 m/s) completes when the engine is
staged inside the window (owner, 2026-10-21). So the basic flow works, and the bugs here are the misleading note and
the timing rule below.
For reference, "activated" means the part is in the vessel's activated set: an engine counts once staged, and needs no
propellant, air or thrust.
**Second bug: activation timing.** The test must happen while the vessel is inside the parameters: right body and
situation, and every limit met. It doesn't count if the part was activated earlier (owner, 2026-10-21: "it should be
activated within the parameters, not earlier"). Today any part in the activated set counts, so an engine staged on
the pad completes the test once the vessel later enters the window. The only guard is `Excluded`, which holds the parts
already active when the contract was accepted. Fix: record the activation event (staging, or the "Run test" action)
with the vessel's observation at that moment, and complete the test only if that moment meets everything. A part
already active when entering the window does not count; it has to be activated again (re-staged or "Run test").

### SAS state carries over from the previous flight into a new launch - [reported, owner 2026-10-21]
If SAS was turned off in the last flight, a new launch also starts with SAS off. A new launch must start with the default
control state, not the one left by the previous vessel. Check the same leak for RCS, SAS mode, throttle, brakes, gear,
lights, action-group toggles and the navball frame, and reset them all per new vessel. Vessels loaded from a save keep
their saved state. The default SAS state at launch is what the head used before this leak appeared. If the original's
default is known, follow it.

### Part-test contracts give an experimental part that can't work without parts the player lacks - [reported, owner 2026-10-21]
A test contract makes its part available before research (experimental), e.g. a turbofan, but an air-breathing engine
also needs an air intake the player may not have yet, so the test can't be flown.
Decided fix (owner, 2026-10-21): the generator only offers a test whose part can work with what is available, meaning
researched or experimental parts. For an air-breathing engine that means some intake. Find the dependency from the
part's resource needs (IntakeAir propellant → a part that produces IntakeAir), not a hand-written list. This is likely
the original's behaviour [H]. Granting the dependency with the contract was considered and not chosen.

### Overheating gauges show too early - [reported, owner 2026-10-21]
A part's heat gauge appears long before the part is in danger. Owner: show it only once the part reaches 70 % of its
destruction temperature (part or skin, whichever is closer to its limit). Check the original's threshold if a source
shows it, otherwise record 70 % as an owner design choice. Keep one place for the threshold so it can be tuned.

### Interface sounds play with master volume at 0 % - [reported, owner 2026-10-21]
With the master volume slider at 0 %, interface sounds (button clicks and similar) are still audible. The interface
channel apparently doesn't go through the master level (plan 434 sound levels). Every channel (interface, effects, music,
engines, ambience) must be scaled by master, and 0 % master must be silent. Add a test that master 0 mutes every bus.
Owner also wants the volume sliders on their own Audio tab in settings, instead of mixed in with other settings,
and to fix both together.

### Part-test contracts: the part has no "Run test" button - [reported, owner 2026-10-21]
A "test part" contract (plans 421/422/426) can't be completed by hand: the part's window has no button to run the test.
The original adds a "Run Test" action to the part's right-click menu when the contract's conditions (body, situation,
altitude and speed ranges) are met. The button matters for parts that are not staged (owner, 2026-10-21); a part
that is staged, such as an engine or decoupler, is tested by activating it through staging. Add the action to the part window
(and as an action-group action if the original has one). Show it only while an active contract tests this part. When
the conditions aren't met, grey it out and give the reason, like the other refused actions.

### Recovering a vessel shows both a notification and the recovery popup - [reported, owner 2026-10-21]
On recovery the player gets a notification message and the recovery summary popup (plan 412-era recovery summary).
The popup is enough: drop the duplicate notification for recovery. Check other events for the same double report.

### Notification windows are much taller than their text - [reported, owner 2026-10-21]
A notification with only a line or two of text, e.g. after researching a tech node, opens as a tall window with mostly
empty space. The window should size to its content, with a sensible minimum and maximum height and scrolling only for
long text. Check the messages and notification windows (plan 364) and the shared UI kit's window sizing.
Owner also suggests showing short notifications in a screen corner, so they don't sit in the middle of the view. This is
an owner design choice.

### EVA before the upgrade is refused everywhere; it should work on the home body - [reported, owner 2026-10-21]
With EVA not yet unlocked (Astronaut Complex level 1, plans 417/423), going outside is refused in every situation. Owner:
in the original you can still go on EVA on the home body (landed or splashed on Kerbin), only not in space or on other
bodies. Fix the gate to allow EVA when the vessel is landed or splashed on the home body, and keep the refusal elsewhere.
Flag planting must follow the same rule. One of the early contracts is "plant a flag on the home body", which a
level-1 career has to be able to complete (owner, 2026-10-21). The wiki facility notes list EVA and flag planting together as
unavailable at level 1. Read those as "not off the home body", and recheck plan 423's gate.

### Graphics settings apply on every change; switching FSR 1 to FSR 2.2 stalls about 10 s - [reported, owner 2026-10-21]
Each change in the graphics settings is applied at once. Switching the upscaler from FSR 1 to FSR 2.2 (plan 471) freezes
the game for about 10 s, likely while render targets and FSR 2 pipelines are rebuilt. Owner's proposal: graphics
settings get an Apply button (stage the changes, apply them together once). Also check whether the stall can be cut,
e.g. by warming the FSR 2 pipelines once at start-up.

### Launch pad at facility level 1 draws its decals black - [reported, owner 2026-10-21; not reproduced]
The level-1 (tier 1) launch pad shows its decals as black. Not yet looked into. Likely candidates: the decal material's
texture is not bound, or its blend mode or alpha is not read for that tier's prefab (compare with how plan 400 handles
old-format shaders and with the level 2/3 pads).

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
