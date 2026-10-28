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

### Flight: after the only cockpit explodes, Continue lets the player fly on - [owner, 2026-10-28]

Flying the stock `Aeris 4A`, the owner overheated the cockpit and it exploded; on the flight-over dialog, Continue returned to flight and the remains could still be flown. In the original the wreck has no command part and no crew, so it has no control (no attitude, throttle or staging input; the remains fly on ballistically and the player can only revert, go to the space centre or switch vessel). Check what the session treats as controllable after the command part is destroyed (a stale control source, a probe-less wreck still counted as commanded, or the dialog's Continue resetting the control state), and that the remaining parts still behave physically. **Owner design choice, 2026-10-28:** when the last command part is lost, the throttle goes to zero, so the wreck's engines cut (an improvement on the original, recorded as ours). Continue only lets the player watch the debris fall or glide (camera follows it); no flight input reaches it.
Same flight, owner 2026-10-28: the engines cut, the wreck was followed to the ground and exploded on impact, but the parts stayed where they were, whole. Expected as in the original: each part whose impact speed exceeds its `crashTolerance` is destroyed with an explosion, joints that are overloaded break, and the surviving parts come apart and scatter as separate debris with their own physics (tumbling, bouncing, sliding). Find what the impact does today (one explosion effect for the whole vessel, no per-part destruction or joint break on ground contact) and make it per part.

### Tracking station: blue crosses and blotches of sea in the home planet's inland desert - [owner, 2026-10-28, after plan 709]

Zoomed in on the home planet's desert in the tracking station (west of the second launch site, north of the bay), dozens of small blue crosses and blotches show inland, as if sea shows through the land in single texels or small pits. Plan 709 changed the flight terrain's sea (map height kept, relief fading in above the shore) and the owner's coordinates (1.405, -137.417) did not reproduce there; this is the tracking station's (map-scale) planet, so the cause is likely in the map body's own sea mask or colour/height sampling (nearest-texel holes below sea level, or the ocean shell poking through low land). Check both the tracking station and the flight map at this spot. The owner checked the flight terrain at the spot after plan 709: no crosses there, so this is the map-scale planet only. Owner, 2026-10-28: the cross pattern is in several places near coasts, sometimes sea crosses on land and sometimes land crosses in the sea. A plus-shaped mark in both directions suggests the land/sea decision is made per texel with a 4-neighbour (cross-shaped) filter or blend, or the sea mask and the colour/height map disagree near the shoreline at different resolutions; look at how the map body decides sea vs land (threshold, filtering, mask resolution) rather than at single pits. Worst case (owner screenshot, a lake zoomed in close in the tracking station): the shoreline is a staircase of large square texels, and the land around it carries a repeating pattern of small rectangles in rows, with blue dots and dashes in rows along the shore, as if a tiled detail or noise texture, or a coarse sea mask with nearest filtering, decides sea against land. The sea/land boundary should follow the smooth height map at this zoom.

### Editor harness: `editor-fixes` mirror height checks are stale since plan 633b - [verified, plan 702 sweep; not today's merges]

`editor-fixes` reports `basicFin-Mirror`, `structuralWing-Mirror`, `radialDecoupler-Mirror`, `roverWheel1-Mirror`, `GearSmall-Mirror`, `landingLeg1-Mirror` "Mirror is the opposite side, so the height flips (0.44 against 0.44)" (heights 0.44, 0.47, 0.45, 0.72, -0.44, -0.44 equal on both) and two `children` checks (sensor offset 0.09 against 0.09; both sensors on the same face). Cause: plan 633b (`229ef26e`, 2026-10-24 22:28) made Mirror 2x in the hangar the vertical-plane reflection (height kept) and did not update `EditorCheck.Fixes.cs` (`MeasureSymmetry`, `AddWingChildren`, written for plan 595's opposite-side rule). 5a8cc8af passed it. Owner rule: no change to mirroring, so the checks are left as they are; update them to the 633b rule when mirroring is next touched.

### Plume fit: four nozzles the picture-based fit flags by its own limits - [plan 694's `fit` run, `PERIAPSIS_PLUME_FIT=1 -harness plumes`]

Plan 694's picture-based fit over all 91 engine parts/variants/modes (114 nozzles) flags four nozzles that are the harness's own limits, to read by eye in `fit-<part>.png`: `liquidEngineMini` and `liquidEngineMini_v2` measure the engine body, not the bell (bell drawn 0.46 m against a 0.23 m bell); `microEngine_v2-Shroud` and `liquidEngineMini_v2-Shroud` are drawn inside a shroud wider than the bell; `solidBooster_sm` is the deprecated box-shaped part with no bell (its flame starts at the box's end).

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

No data file names a clip for crew and EVA (jetpack, footsteps), docking, or the 104 `EFFECTS` groups no module names (`docs/29` section 8 question 2); those stay undone because the install holds no data to take them from. No occlusion. Plan 620 did the listener effects (a low-pass on the effects bus by air density, a further cut and -6 dB in the cockpit view; values `[H]`, the install holds none). Plans 504 and 617 did the ambience beds (hub day and night, editors, menu, four space tracks) and Doppler.

### Body spin flag: shipped-game reading needed - [`[P]`, plan 667]

Bodies turn by the per-body flag at rotation+100 (7 of 17 once per orbit; the home body's stored solar day converted to sidereal), checked against the community wiki for 17 of 17 (`docs/15` section 11.2b). It is `[P]`, not `[C]`: one reading of the day of id 15 or 16 in the shipped game closes it (`observations/QUEUE.md` Q-15-11).

### Stock `Val-Thopter` hovers, but not as the original does yet - [found 2026-10-21, plan 470, [H]]

It lifts off and holds a hover (a 30 s `-harness launch -site runway` at `PERIAPSIS_LAUNCH_THROTTLE=0.035`: off the runway at 3.3 s, 4 to 7 m up for 18 s, attitude within about 15 degrees), and what is left is not the tumble:

- **Full throttle does not lift it** (`-harness launch`, throttle 1: 0.97 of the weight on the runway, 0.79 at 1 km; the craft sits or sinks). Plan 495 checked the blade model and found it consistent: the curve argument is the sine of the angle of attack (the install's default set has its keys at sin 15, 30, 45 degrees), a blade in hover meets the air in its rotor's plane so its angle of attack is its pitch, the deflection is added to the angle as the wing path does, the rotors hold the saved 460 rpm, and the tip Mach is 0.85 (the fan blade's `liftMachCurve` is flat at 0.2 to 0.27 there). The fan blade's lift peaks at 4.6 degrees (15 kN for the side rotors at throttle 0.05, 1.8 of the weight) and falls to 0.43 of that at the KAL's 20 degrees (a fifth of the throttle: the play head is the throttle times the program's 5 s, the keys end at 1 s). So the saved values cannot give a climb at full throttle with this curve, `[H]` which means either the original reads one of three things differently, none of which the install's files settle: the vessel's Mach instead of the blade's (a hovering craft at Mach 0, five times the thrust: the craft would then lift at a throttle of about 1 percent and have a huge surplus at 20 degrees), the throttle's span (the track's last key at 1 s instead of the program's 5 s: hover at 15 percent, full throttle unchanged), or a deploy angle that is not the blade's pitch in degrees. An owner reading of the helicopter's thrust or climb against throttle (hover throttle, and full-throttle climb rate) would pick between them.
- **The altitude does not settle at a fixed throttle**: at a fixed collective the assist trim must carry the thrust's pitch moment (380 N m at rest), which grows with the craft's drift (1300 N m after 18 s at throttle 0.03, past the reaction wheels and the blades' 1.8 degrees), so the tilt grows from 5 to 20 degrees in every run (plan 495 trace, throttle 0.03: up 19 m in 10 s, down again as the tilt grows, over at 20 s), and a touchdown with thrust on tips the craft over. No rotor flapping is modelled (the speed stability a real disc has); a pilot's stick is not simulated by the harness.
- `precessionControl` (saved True on the first rear rotor's blades) is read nowhere (`docs/39` section 5c).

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
