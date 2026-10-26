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

### Editor: the large drill draws a partial duplicate when placed - [owner 2026-10-26]

Owner picture (orchestrator notes folder, `big-drill-duplicate.png`), VAB: of two large surface drills on a tank, one
shows a second, offset copy of part of its model (an extra housing and the drill head hanging out below), the other
looks normal. Suspect plan 643, which gave surface drills (`ModuleAnimationGroup`) the editor "Extended / Retracted at
launch" row and preview: the deploy preview may add an animated copy beside the static mesh, or the symmetry twin
(plans 653/655, flipped holder) draws the animated sub-tree twice. Check a single drill, a symmetric pair, and after
toggling the launch state; compare drawn node counts with a plain part.

### Editor Mirror 2x: small surface parts land on one spot, tilted, not facing outward - [owner 2026-10-26]

Owner picture (orchestrator notes folder, `mirror2x-small-parts.png`): with Mirror x2 (not Radial), two small
surface-attached parts (thermometers) on a tank sit almost on the same spot, each tilted differently, and neither lies
flat on the hull facing outward. Expected (original): the twin is the reflection of the primary across the craft's
vertical mirror plane; each copy sits on the hull at its reflected point with its attach axis along that point's
surface normal. Likely the Mirror path (unchanged by plans 638/653: "Mirror and Radial 3+ are still turned copies")
reflects the position but not the attach orientation, or reflects about the wrong plane so a part near the plane
gets its twin beside it. Test: a small part on a cylinder off the plane and near it, SPH and VAB; both copies flush and
outward, positions mirror images. Consider using 653's reflection rule (`TwinLocalDelta`, flipped twin) for Mirror too.

### Editor: attaching an elevon to a swept wing is "horrible" - [owner 2026-10-25]

Owner: attaching an elevon to a structural (rectangular) wing works great; attaching to swept wings is horrible.
No detail yet on what goes wrong (position, angle, flicker). Likely the surface hit on the swept wing's trailing edge:
an angled edge gives a surface normal and attach point that the elevon's surface-attach node aligns to badly, or the
pick lands on the wing's top/bottom face instead of the edge (thin mesh). Reproduce with a stock swept wing
(e.g. a delta or swept wing part) and an elevon, Radial x2 too, compare with the structural wing; one picture each.

### Editor: surface snap steps - owner expects 12.5 degree increments, not reproduced - [owner 2026-10-25]

Owner: "snapping items to a round surface does not snap to 12.5 degree increments like earlier." Plan 653 measured the hover
(`-harness editor-fixes -sym638 sph`): with the snap on the ghost sits exactly on one of the eight meridians (45 degrees,
`EditorSurfaceAttach.SnapDivisions`, the plan 017b/274 value; the bar's "snap 8"), for a gear, a wing, a control surface and a fin on a
fuselage, Radial x2. No plan, doc or install file names a finer step (the install's `settings.cfg` has only `VAB_USE_ANGLE_SNAP`). Ask the owner
which part, which parent and which step they remember (the gizmo's own rotation snap is 15 degrees); if a finer step is wanted it is the one constant.

### Landing gear default placement orientation is wrong (low priority) - [owner 2026-10-25]

After plan 638 the Radial twin of a gear is a correct reflection (owner confirmed), but a freshly picked gear's default
orientation is still not the original's. Owner: "not important". Check which way the original holds LY-01 when picked
in the SPH (wheel down, rolling along the craft's forward axis) and match it.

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

### Stock `Val-Thopter` hovers, but not as the original does yet - [found 2026-10-21, plan 470, [H]]

It lifts off and holds a hover (a 30 s `-harness launch -site runway` at `PERIAPSIS_LAUNCH_THROTTLE=0.035`: off the runway at 3.3 s, 4 to 7 m up for 18 s, attitude within about 15 degrees), and what is left is not the tumble:

- **Full throttle does not lift it** (`-harness launch`, throttle 1: 0.97 of the weight on the runway, 0.79 at 1 km; the craft sits or sinks). Plan 495 checked the blade model and found it consistent: the curve argument is the sine of the angle of attack (the install's default set has its keys at sin 15, 30, 45 degrees), a blade in hover meets the air in its rotor's plane so its angle of attack is its pitch, the deflection is added to the angle as the wing path does, the rotors hold the saved 460 rpm, and the tip Mach is 0.85 (the fan blade's `liftMachCurve` is flat at 0.2 to 0.27 there). The fan blade's lift peaks at 4.6 degrees (15 kN for the side rotors at throttle 0.05, 1.8 of the weight) and falls to 0.43 of that at the KAL's 20 degrees (a fifth of the throttle: the play head is the throttle times the program's 5 s, the keys end at 1 s). So the saved values cannot give a climb at full throttle with this curve, `[H]` which means either the original reads one of three things differently, none of which the install's files settle: the vessel's Mach instead of the blade's (a hovering craft at Mach 0, five times the thrust: the craft would then lift at a throttle of about 1 percent and have a huge surplus at 20 degrees), the throttle's span (the track's last key at 1 s instead of the program's 5 s: hover at 15 percent, full throttle unchanged), or a deploy angle that is not the blade's pitch in degrees. An owner reading of the helicopter's thrust or climb against throttle (hover throttle, and full-throttle climb rate) would pick between them.
- **The altitude does not settle at a fixed throttle**: at a fixed collective the assist trim must carry the thrust's pitch moment (380 N m at rest), which grows with the craft's drift (1300 N m after 18 s at throttle 0.03, past the reaction wheels and the blades' 1.8 degrees), so the tilt grows from 5 to 20 degrees in every run (plan 495 trace, throttle 0.03: up 19 m in 10 s, down again as the tilt grows, over at 20 s), and a touchdown with thrust on tips the craft over. No rotor flapping is modelled (the speed stability a real disc has); a pilot's stick is not simulated by the harness.
- `precessionControl` (saved True on the first rear rotor's blades) is read nowhere (`docs/39` section 5c).

### Engine and heat glow: what plan 295 left out — [found 2026-10-16, plan 295]

- Eight named clips do not exist in their models (v2 Mainsail, `solidBooster_v2`, two pointy cones and the standard cone, `S2-17Emissive_ESA`, the deprecated LV-909's `HeatAnimatioEmissiveLiquidEngine3`), so those parts never glow. The turbofan's fan spin (`TF2FanSpin`, `affectTime = false`, `baseAnimSpeed 0.01`, `baseAnimSpeedMult 100`, `animWrapMode 2`) sets a speed, not a position, and is not played; how those three numbers make a spin rate is not in the install's files `[H]`.
- The lag unit (`responseSpeed` closes that fraction of the gap per 1/60 s: 16.7 s for the stock 0.001), the heat ramp (the tint's, 0.5 to 1 of the limit; `ModuleAnimateHeat` carries only `ThermalAnim`, no number to read) and sampling the clip at position times its length are chosen, not measured `[H]`. Compare against a reference play of one engine (glow after 5 s and 20 s at full throttle) and adjust `PartGlow`.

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
