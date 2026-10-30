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

### Editor: a part turns about its centre instead of its attachment node - [reported, owner 2026-10-30]

Turning the Mk1 crew cabin (`MK1CrewCabin`) with the rotate keys or gizmo pivots it about its centre, so its attach point
moves off the node it sits on; the original turns a part about the node it is attached by (stack node or surface attach
point), so it stays attached in place. Check the held-part rotation and the placed-part rotate gizmo (plans 653 and 754
touch placement); the pivot should be the attaching node, and every part with an off-centre node is affected, not only
this one.

### Science: transmitting the same subject again pays again - [reported, owner 2026-10-30]

A transmission pays the subject's value times the experiment's transmit scalar (e.g. half). Transmitting the same subject
again pays half of what is left, and so on, so repeated transmissions creep toward the full value. Owner rule: a subject's
transmissions together pay at most what one transmission pays (value x scalar); once that is reached, transmitting again
pays 0. Only recovering the data can earn the rest. (If the original creeps the same way, this is our own improvement on
it; record it so in docs/33.) Check `ScienceLedger` and the transmit path (plan 703, docs/33).
Also show each experiment's transmission efficiency (its `xmitDataScalar`: crew report 100 %, thermometer and barometer
50 %, accelerometer 45 %, gravity scanner 40 %, goo 30 %; owner checked the community wiki: thermometer 50 %) in the part
window and the science result dialog ("Transmits: 50 %"), as the original's part info does. Owner, same day: in the
transmission window, a result that will not pay in full shows an orange warning with what it gives
("Transmitting gives only 1.2 of 2.4 science"; "gives 0 science" once the transmit share is used up), using
`UiTheme`'s warning colour. A transmission that pays 0 science is still allowed (warned, not refused) and still counts as
data received for contracts that ask for it (owner, same day).

### Antenna window: add "Transmit all" - [owner wish, 2026-10-30]

The owner wants a "Transmit all" action in an antenna's part window: send every science result aboard the vessel (all
containers and experiments) through that antenna in one go, queued packet by packet with the existing transmission
rules (plan 703's per-packet charge and cancel). Check whether the original's antenna window has a transmit action
(follow it if so; otherwise this is our own addition, recorded as such). Results that cannot be transmitted (non-transmittable
samples) are skipped with a note.

### Asteroids are visible from a level-1 tracking station - [reported, owner 2026-10-30]

Unknown objects (asteroids, and comets when they exist) show in the tracking station and map at tracking station level 1.
In the original the station must be upgraded (owner: level 3) before unknown objects are detected and tracked, unless the
player has an infrared survey telescope in space (the SENTINEL part, `ModuleInfraredTelescope`-style module in the
install), which finds them regardless. Gate detection by the facility level (read the level and the facility-limit
key from the install's facility config, as `FacilityLimits` does) or a working survey telescope; keep objects that are
already tracked or have been visited.

### Parachute lines are not antialiased - [reported, owner 2026-10-30]

The antialiasing setting smooths the scene but not the parachute's shroud lines, which stay jagged. Likely the lines are
drawn as 1-pixel line primitives or very thin geometry that MSAA/FXAA/TAA does not cover (or a material that skips the
AA pass). Check how the chute lines are drawn and make them thin camera-facing quads (or enable line smoothing) so
every AA setting applies; compare with the original's look.

### Terrain: a steep wall down to the beach near the home body's equator - [reported, owner 2026-10-29]

Near latitude -0.054, longitude 176.588 on the home body the ground drops to the beach as a big, steep wall, while the
mountain above it is less steep. Not yet measured: compare our height there (and the slope over a few hundred metres) with
the install's height map and procedural terrain at that spot; a steep step at a coast is the shape a height-map seam or a
coast/ocean blend would leave.

### Editor harness: `editor-fixes` mirror height checks are stale since plan 633b - [verified, plan 702 sweep; not today's merges]

`editor-fixes` reports `basicFin-Mirror`, `structuralWing-Mirror`, `radialDecoupler-Mirror`, `roverWheel1-Mirror`, `GearSmall-Mirror`, `landingLeg1-Mirror` "Mirror is the opposite side, so the height flips (0.44 against 0.44)" (heights 0.44, 0.47, 0.45, 0.72, -0.44, -0.44 equal on both) and two `children` checks (sensor offset 0.09 against 0.09; both sensors on the same face). Cause: plan 633b (`229ef26e`, 2026-10-24 22:28) made Mirror 2x in the hangar the vertical-plane reflection (height kept) and did not update `EditorCheck.Fixes.cs` (`MeasureSymmetry`, `AddWingChildren`, written for plan 595's opposite-side rule). 5a8cc8af passed it. Owner rule: no change to mirroring, so the checks are left as they are; update them to the 633b rule when mirroring is next touched.

### Plume fit: four nozzles the picture-based fit flags by its own limits - [plan 694's `fit` run, `PERIAPSIS_PLUME_FIT=1 -harness plumes`]

Plan 694's picture-based fit over all 91 engine parts/variants/modes (114 nozzles) flags four nozzles that are the harness's own limits, to read by eye in `fit-<part>.png`: `liquidEngineMini` and `liquidEngineMini_v2` measure the engine body, not the bell (bell drawn 0.46 m against a 0.23 m bell); `microEngine_v2-Shroud` and `liquidEngineMini_v2-Shroud` are drawn inside a shroud wider than the bell; `solidBooster_sm` is the deprecated box-shaped part with no bell (its flame starts at the box's end).

### Sound that is still missing - [data or sim missing]

No data file names a clip for crew and EVA (jetpack, footsteps), docking, or the 104 `EFFECTS` groups no module names (`docs/29` section 8 question 2); those stay undone because the install holds no data to take them from. No occlusion. Plan 620 did the listener effects (a low-pass on the effects bus by air density, a further cut and -6 dB in the cockpit view; values `[H]`, the install holds none). Plans 504 and 617 did the ambience beds (hub day and night, editors, menu, four space tracks) and Doppler.

### Body spin flag: shipped-game reading needed - [`[P]`, plan 667]

Bodies turn by the per-body flag at rotation+100 (7 of 17 once per orbit; the home body's stored solar day converted to sidereal), checked against the community wiki for 17 of 17 (`docs/15` section 11.2b). It is `[P]`, not `[C]`: one reading of the day of id 15 or 16 in the shipped game closes it (`observations/QUEUE.md` Q-15-11).

### Rotor blades: `precessionControl` is read nowhere - [plan 470, `docs/39` section 5c]

`precessionControl` (saved True on the stock helicopter's first rear rotor's blades) is read nowhere.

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
