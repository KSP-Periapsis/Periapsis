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

### Flight camera: cannot go below the water surface - [owner, 2026-10-27]

The flight camera is kept above the ground, which is right, but it is also kept above the sea surface. Owner: it should be allowed under water (the original lets the camera dip below the sea). Clamp against the terrain only; check what the view looks like under water (the ocean surface seen from below, any underwater tint or fog) and add what is missing.

### Terrain: the ocean shows through low desert ground as blue crosses and blobs - [owner, 2026-10-27, screenshot]

Over a desert area of the home planet, seen from altitude, the ground has many blue patches: cross-shaped (one vertex and its neighbours, a plus of quads) and larger blobs, in the ocean's colour. [H] The ground there lies at or just below sea level, so the ocean surface pokes through wherever a terrain vertex dips under it; the cross shape says single height-map samples. Where: viewed from latitude 1.405, longitude -137.417; the patches lie both northeast and southeast of that point. Check: the terrain height of those vertices against sea level (are they below 0?), and whether the original's desert is above sea level there (the height-map offset/scale, or the procedural layers adding a small negative noise). If the original also has ground below sea level there, check whether it hides the ocean over land (an ocean mask from the height map) rather than drawing water where the terrain is below it.

### UI: large distances read as long km numbers - [owner, 2026-10-27]

Distances such as Ap 21,781.9 km or 16,000 km are hard to read. Owner: switch to larger units: Mm (megametres) from 10,000 km, then Gm, with a few significant digits (21.78 Mm). Do it in the one shared distance formatter so the map markers, HUD, part windows and planner all change together; check the original's thresholds and keep them if it has them.

### Time warp capped at 1000x high above the home planet - [owner, 2026-10-27]

The owner could not warp past 1000x in orbit of the home planet at 16,000 km altitude, far above every altitude limit the original has for that body, so the top rates should be open there. The original caps warp by altitude above the current body (each body's own altitude limit per warp rate, from its config), so 1000x can be correct low over a body; the higher rates open further out. Check: where the vessel was (body, altitude) when capped, whether our limits come from each body's own limits, and whether the cap lifts at the altitudes the original lifts it. Also check that a pending manoeuvre node, thrust, or the transmission do not hold the cap.

### Science: transmission takes its electric charge in one chunk at the end - [owner, 2026-10-27]

Sending data home takes all the electric charge at once when the transmission completes. As in the original, it should work out the charge the whole transmission needs (the antenna's packet cost per packet, from its config) and draw it packet by packet over the transmission time; if the charge runs out, the transmission is cancelled (the original keeps the partial science already sent and the remaining data; check against the original and the antenna module's fields).

### Science: a second crew report can no longer be stored - [owner, 2026-10-27, regression]

The owner can no longer store more than one crew report; it worked a few days ago. **Owner design choice, 2026-10-27:** crew reports may stack (the original allows it through the EVA, store, board, run-again routine; we skip the routine), so they are exempt from plan 418's one-result-per-subject rule; other experiments keep it, and the original's diminishing science per subject still applies. Record the exception in docs/33 section 11 (the paragraph starting 'Improving on the original'). Same flight: the craft's experiment storage unit no longer collects the crew report either (Collect All), which also worked a couple of days ago; likely the same cause, so fix both together. Find what changed: bisect the science commits since 2026-10-22, plan 648 first (an experiment posts a toast and opens no dialog; Review data on the part or pod), then plans 568/569 (Collect All discards duplicates) and 511.

### Map: the body popup appears too late after a click - [owner, 2026-10-27]

Clicking a body in map view opens its popup only after a noticeable delay. [H] The single click probably waits out the double-click window (a double-click focuses the body), so every popup is late by that window. Options: open the popup at once and let a double-click focus as well (closing or keeping the popup), or shorten the window. Measure the delay first.

### Map: the planned node's path changes during the burn - [owner, 2026-10-27]

During a transfer burn to the home planet's first moon, with the node made by the transfer planner, the node's planned path changed: the periapsis back at the home planet, after leaving the moon's sphere of influence, moved while burning. In the original the planned path stays as planned while the current path changes with the burn. [H] Candidates: the planned path is rebuilt each update from the vessel's live state plus the node's remaining delta-v (so it drifts with the burn's errors and with the remaining delta-v shrinking), instead of from the state the node was planned at; or the patched-conic chain past the moon is resampled at a coarser resolution while thrusting (the burning regime), which moves its later patches. A third: the transfer planner keeps re-solving its node during the burn. Record which: log the node's delta-v and epoch and the planned post-encounter periapsis per update during a harness transfer burn.

### Map: the home planet's name label sits in the middle of the planet - [owner, 2026-10-27, reported before]

In map view, when the mouse hovers over the home planet, its name label is drawn at the planet's centre, over the planet, instead of beside it like the other bodies' labels. The owner reported this before and it is still there (the earlier report was not found in this list). Owner: the hover label is nice to have, but not when viewing the planet up close (when the body fills much of the screen). Hide the hover label while the body is that large on screen (a threshold on its on-screen radius), and keep it for bodies seen from afar.

### Map: a zero-delta-v node on a steep suborbital path makes Ap and Pe flicker - [owner, 2026-10-27]

After launch, on a steep trajectory with a 100 km apoapsis, adding a manoeuvre node (no delta-v added yet) makes both the Ap and the Pe markers flicker. [H] Candidates: the current orbit and the node's (identical) planned orbit both draw their markers and win alternately; the planned orbit from the node's epoch gives slightly different elements each frame on a nearly radial, highly eccentric path (the periapsis deep inside the body); or the markers switch between two places as the path is resampled. Reproduce with the map harness on a suborbital vessel, and log the marker positions per frame.

### Staging: the body and atmosphere dropdowns do not match the UI style - [owner, 2026-10-27, visual]

The staging panel's dropdowns for the reference body and the atmosphere (for the delta-v readout) look different from the rest of the interface. Restyle them through UiKit/UiTheme (an option button and popup in the kit's style), not per screen.

### Flight: a modifier key alone shows 'partial control only' without signal - [owner, 2026-10-27]

On a probe with no connection, pressing AltGr alone posts the 'partial control only' message. AltGr is only a modifier and controls nothing, so the message should not appear. On Windows AltGr arrives as Ctrl+Alt, so a press of Ctrl or Alt alone is likely counted as a blocked control input too. The message should come only from a key that maps to a control that is actually refused.

### Staging: no drop line above the top stage while dragging - [owner, 2026-10-27, visual only]

When dragging a stage to rearrange the stack, a line shows the drop place between stages, but none is drawn when the drop place is above the top stage. Dropping there works; only the line is missing. Likewise, dragging over the centre of a stage box (dropping into that stage) works but shows no indicator at all; it needs its own highlight (the box itself), distinct from the between-stages line.

### Flight: landing gear makes a rocket fly as a plane (east/west on Q/E) - [owner, 2026-10-27]

A rocket with a rover on top (landing gear as its wheels, rover wheels not yet unlocked) pitches north/south as expected, but turns east/west on Q/E instead of A/D. Owner's diagnosis: having landing gear makes the game treat the craft as a plane, which changes the key mapping. A rocket with landing gear on its payload must still fly as a rocket, at least when launched from the pad (owner). The parts cannot decide it: a single-stage-to-orbit plane carries rocket engines, and a rocket can carry gear. Decide by the launch site (pad = rocket, runway = plane), or by the editor it was built in. Find what classifies the craft as a plane (the presence of gear, a wheel module) and what it switches; if a plane mode is kept at all, base it on something the original uses (the original maps yaw and roll the same for every craft, as far as known; to check), not on carrying gear.

### Editor: picking up a part drops its attached wheel - [owner, 2026-10-27]

In the VAB, a pod that is not the root part had an LY-05 wheel attached to it. Picking the pod up (making it the held ghost part) removed the wheel; the wheel should come along as the pod's child, like any other attached part. Check whether wheels (or surface-attached children generally) are left out of the held subtree.

### Career: launching from the home planet completes the star's orbit and explore milestones - [owner, 2026-10-27]

During an ordinary launch from the home planet the player was told they had reached orbit of the star and explored it (the 'orbit' and 'explore' records for the star). Likely the milestone check reads the vessel's reference body wrongly during launch (the star taken as the body, or the star's sphere of influence counted while still inside the home planet's). Owner: in the original these records need the vessel to be outside the home planet's sphere of influence, in orbit of the star. Check which body the progress tracker is handed on the pad and in the first seconds of flight.

### Editor: a 3x part attached to a Mirror 2x part places only one part - [owner, 2026-10-27]

Holding a part at 3x over a part that was placed in Mirror mode (2x) and attaching it places a single part. The original (owner confirmed) takes the target's count: the held part goes onto every member of the target's Mirror group (2 parts). Radial is not affected (it is only 2x). This touches symmetry, so check the owner's rule on mirroring changes before fixing.

### Load game: the preview's time is cut off - [owner, 2026-10-27]

The load-save window's preview cuts off the save's time text. There is room on screen: make the window a little larger and give the text more width.

### Editor: a part aimed at a flat wing face can mount with the normal 61 degrees off - [verified, plan 702 sweep; not today's merges]

`-harness editor-fixes` fails "the mount normal must be the face's, the worst dot is 0.481" (`wingFaceSweep`: 15 cursor points on a `structuralWing`, one has the hit normal 61 degrees from the drawn face's; mount point error 5 mm, wrong parent 0). Bisected (the check printed 1.0 before): two independent causes, both yesterday. Plan 655 (`b9cde47f`): the added `SquareNormalToAxis(..., 180.0)` after the meridian snap in `EditorSurfaceAttach.Resolve` (removing that line gives 1.0 at that commit; limiting it to 25 degrees did not, so the flat-wing case is not the angle test alone). Plan 665 (`609887ac`): `EdgeFaceDot` 0.97 (with 0.8 and no 655 line the sweep prints 1.0; with 0.97 and no 655 line 0.487), a cursor point on the wing's bevel region now counts as an edge and the normal is flattened into the plane. Fix: make the 655 squaring apply to a round hull only, and have the sweep skip cursor points whose drawn normal is within the bevel (below `EdgeFaceDot` of the thin axis).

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
