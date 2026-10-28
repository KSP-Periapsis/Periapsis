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

### Career: reverting a flight with tourists aboard loses the tourists - [owner, 2026-10-28]

The owner launched a craft carrying tourists (from a tourism contract) and reverted the flight; afterwards the contract was still there, but its tourists were gone from the roster, so the contract can no longer be flown. In the original a revert restores the game to its state before launch, so the tourists return with their contract still open. Check what revert restores for crew who are not the player's own (tourists are created by the contract, not hired), and whether the pre-launch snapshot includes them.

### Flight: after reverting during a node burn, the burn bar right of the navball starts partly filled on the next launch - [owner, 2026-10-28]

Reverted while burning a manoeuvre node; on the next launch the bar to the right of the navball (the node burn progress / delta-v remaining bar) was already partly filled although no node existed. Some per-flight burn state survives the revert (a static or a head node not reset on scene rebuild). A new flight should start with the bar empty and hidden until a node exists.

### Space centre: the walkway bridge between two buildings collides far from where it is drawn - [owner, 2026-10-28]

Driving a small craft on the space centre's paved road, the owner hit the elevated truss walkway of the research and development facility at its second upgrade level (owner: "mk2 R&D"), which spans from the building over the road and the lawn, while the craft was on the ground well below and beside the bridge (owner screenshot `<scratchpad>/bridge-collision.webp`, not committed). The bridge's collider does not match its drawn mesh: likely a box or hull built from the whole object (bridge plus its supports, or a bounding box down to the ground), a wrong transform/scale on the collider, or the collider of another LOD/level. Check how facility colliders are built (plans 320 and later facility work) for this object and whether a mesh/convex-parts collider or the object's own collider data should be used.

### Flight: the transonic vapour cone looks like a ball, not a cone - [owner, 2026-10-28]

Near Mach 1 the condensation effect around the craft is drawn as a roughly spherical cloud. Its position is right (owner: on a plane it starts at the front of the wings, as it does now); only the shape is wrong. It should be a cone (a bell/shock-collar shape) opening backwards from that point, around the craft's axis along the airflow, thin-walled and see-through in the middle, fading in and out around Mach 0.9 to 1.1. Check the effect's mesh/particle emission shape and its orientation to the airflow; the original draws it as a cone around the craft.

### Parts: the afterburning turbofan's nozzle does not vector - [owner, 2026-10-28; config read]

The `J-404 "Panther"` (`jetEngineAfterburning.cfg`): the nozzle's mode change works (it moves when switching Dry to Wet, the
`TurboJetNozzleDry`/`Wet` clips). Owner, later: the exhaust plume does pivot with the gimbal (seen in Dry mode at least), but the nozzle itself does not, so the gimbal reaches the effects but not the drawn nozzle. Most likely the nozzle mesh hangs under `Nozzle`, which the original carries along with the gimballed `NozzlePoint` through `FXModuleConstrainPosition`; check Wet mode too. The config has a `ModuleGimbal` (`gimbalTransformName = Gimbal`, range 10
degrees, `gimbalResponseSpeed = 8`, `useGimbalResponseSpeed = true`) and an `FXModuleConstrainPosition` (`Nozzle` follows
`NozzlePoint`, position only; read nowhere in our code). Check whether the gimbal's thrust vectoring is applied in the sim for this part
(engine with two modes) and whether the head turns the `Gimbal` node; if the nozzle mesh hangs under `Nozzle` rather than `Gimbal`, the
position constraint is what carries it with the gimballed point, so it needs implementing. Sweep the other stock parts with
`FXModuleConstrainPosition` (and multi-mode engines with a gimbal).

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
