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

### Editor: a symmetry group inside a branch is lost when the branch is picked up and attached again - [reported, owner 2026-10-29]

Owner's steps: 5 small tanks placed with symmetry under a large tank, engines below them (hovering one lights all 5).
Pick up the large tank (the branch comes along), hold it, place a new large tank, attach the held branch to it: now
hovering or picking one small tank takes only that one. Undoing the later boosters does not help; the reattach is what
breaks the group. Likely the branch's entries get new ids on reattach without the symmetry links being remapped (plans
653 and 719 touch this). Fix: keep every symmetry group inside a branch through pick-up and reattach; test the steps.

### Editor: the LT-1 landing strut surface-mounts with its plate tilted outward - [reported, owner 2026-10-29]

Placed on a tank's side, the stock `landingLeg1` (LT-1) sits with its mounting plate at an angle outward instead of flat
against the surface. Check its `node_attach` direction against the model's plate normal, and whether the surface normal
used is the drawn skin's or the collider's (the same question as the tank end-cap entry above; may share the cause).
Sweep every surface-attached part for a plate that is not flush. Owner, same day: turned by hand it sits flush, so only
the default orientation on pick-up is wrong; the LT-05 (`miniLandingLeg`) is fine. So compare the two parts' default
held rotation (the part's own model rotation, `node_attach` direction, or an initial rotation the editor applies) rather
than the surface normal.

### Editor: free placement (angle snap off) on a tank's side will not give a good angle - [reported, owner 2026-10-29]

Placing a part on the side of a tank with angle snap off (the owner's case: a battery) does not let it sit at a good
angle: it comes out tilted, while with angle snap on it sits right. Separate from the LT-1 entry above (that one is the
default orientation). Measure the mount normal and the part's up against the tank axis in both modes on several tanks
and parts; earlier surface-mount fixes may have covered only the snap path.

### Editor: a held part moves on a fixed plane that can run through the camera - [reported, owner 2026-10-29]

A part held free (not snapped) in the vertical building moves on a fixed, predefined plane. Turn the camera and that plane
can pass through the camera or run away from the viewer, so the part flies off or jumps. Owner's wish: the plane faces the
camera and passes through the centre of the root part, so the held part always moves across the screen at the craft's
depth. Check what the original does (it behaves like this) and do the same in both buildings.

### Tracking station opens focused on an unknown object instead of the home body - [reported, owner 2026-10-29]

Since asteroids (unknown objects) exist in the world, opening the tracking station focuses one of them rather than the home
body. The original opens on the home body (or keeps the last focus within the session); an unknown object, debris or a
flag is never the default focus. Likely the default pick takes the first vessel in the list, which is now an asteroid.

### Contracts: a station or base contract shows one checkmark, only when everything is met in orbit - [reported, owner 2026-10-29]

A station/base contract has several requirements (crew capacity, docking port, power, antenna, a resource amount, the
orbit or place), but the contract window shows a single checkmark that ticks only once all are met at the target. Wanted
(the original does this): each requirement its own line with its own checkmark, evaluated live against the active
vessel, so the craft-shape requirements (seats, port, power, fuel, ...) tick already on the pad and only the
place/orbit line waits for the flight. The contract completes when all lines hold at once at the target.
Owner, same day: a station in orbit with the 4,000-unit fuel aboard did not tick the fuel line until the vessel's type was
changed from ship to station. Needing the station type for the contract is fine (as in the original); the fuel line
(and every craft-content line) must not depend on the type: it should tick from what is aboard. The type itself gets its
own line ("Vessel type: station") so the player sees why it has not completed, and the type can be set in flight: the
original does it from a command part's window ("Rename vessel", a dialog with the name and the type list); add that.

### Editor: attach nodes behind parts are shown and win over the surface under the cursor - [reported, owner 2026-10-29]

On a complex craft the editor shows every free attach node, including ones hidden behind other parts, and a held part
snaps to a node higher up (behind the part the cursor is on) instead of surface-attaching where the cursor actually is.
Wanted: a node is shown and snappable only if the view ray to it is not blocked by the craft's own parts (test against
the part colliders the surface hit already uses), and a surface hit at the cursor beats a node that is farther from
the camera than that hit. The original behaves this way.

### Editor: surface mounts on a tank's end still follow the drawn curve (FL-TX900 and possibly others) - [reported, owner 2026-10-29]

A part surface-attached to the end of the `FL-TX900` tank follows the drawn rounded edge instead of lying flat on the
collision mesh, as plan 593 made it for domed ends (the editor's surface hit and probes use the part's collider where
it stands). Check why this tank (and which others) still hit the drawn skin: a collider missing or named differently,
several colliders, or a mesh collider that is itself rounded. Sweep every tank's end cap. Owner, same day: it is every
tank, not just this one, so suspect a regression of plan 593 itself (the collider path no longer used, or bypassed by a
later editor change) before any per-part cause; bisect against plan 593's merge. Also check plan 593's limit (the collider
hit is used only when it stands close enough to the drawn one, added for the wing's inset hull): near a tank's rim the
dome curves away from the flat collider end and the fallback to the drawn skin may be what follows the curve.

### Vapour cone sits beside the craft at any angle of attack - [reported, owner 2026-10-29, screenshot]

The cone is right when the craft points straight into the airflow, but with the nose off the flow it hangs to one side of
the craft at the step, missing the body. `MachFxNodes.Place` puts each collar at `FrontLocal + axis * U` with `axis`
the flow direction, so the collar's centre runs along a line through the front point parallel to the flow, which leaves
the tilted body. Likely fix: centre each collar on the craft's own cross-section at that step (the centroid of the slice)
while keeping it opening along the flow. Owner (2026-10-29): the airflow may push the cone a little downwind (it is
logical that it bends with the air), but only as a modest offset from the body, never off it.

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
