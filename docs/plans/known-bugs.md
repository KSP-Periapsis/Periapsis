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

### Navball markers have no hover text; which one points at the target is unclear - [reported, owner 2026-10-31]

The owner was unsure whether the yellow dot among the SAS direction buttons (left panel: green circle prograde, green
X retrograde, blue triangles, magenta diamonds, UP, yellow dot, blue X, blue circle) is "towards target". Checked in
`godot/Scripts/Ui/NavballSymbols.cs`: the yellow dot (3rd from the bottom) is "hold target"; below it the anti-target
(X) and manoeuvre (circle). The colour switch has no case for `AntiTarget`, so anti-target falls through to the
manoeuvre colour (blue); `UiTheme.MarkerTarget` is yellow where the original's target markers are magenta. Fix both
colours to the original's and give each button a hover text (the names exist already as the "hold ..." strings).
**Also a real fault (owner):** "hold target" does not point at the target, or switches itself off when the target is
close (during the rendezvous). As the original, it points the craft's nose at the target vessel at any distance and
drops back to stability assist only when the target is cleared. Check the target direction it steers to (relative
position, not velocity; frame) and any distance cut-off. Test by numbers: a craft 200 m and 20 km from a target holds
within 1 degree of the target direction. Prograde/retrograde switching to target-relative in the navball's Target speed
mode is correct (owner agrees); the hover text should name the frame, e.g. "Prograde (target)". In the original the target
markers are magenta (target direction and anti-target, a circled dot), and the yellow-green ones are prograde/retrograde
and the like. Check our marker colours and glyphs against the original's navball textures (`docs` for the navball
plan), and give every navball marker (and the SAS mode buttons beside it) hover text naming it ("Target", "Prograde",
"Radial out", ...). Harness check by numbers that each marker has its tooltip.

### Revert to the building resets the crew seat assignments - [reported, owner 2026-10-31]

The owner set one seat to Empty (for a rescue), reverted to the building to add fins, and launched again: the crew
panel had reset to the default fill, so two crew flew instead of one. The editor's crew assignment (plan 785's Empty
seat included) must survive a revert to the building and a re-entry of the editor, and the launch must use it. Plan 785
notes the crew choice is not saved into the craft file; keep it in the editor/session state across the revert (and
consider writing it to the craft file as the original's manifest does). Test: set a seat Empty, revert to building,
launch: the manifest has the seat empty.
Owner, later: in the two-seat "Mk2 pea" capsule, one seat Empty and one seat "Default fill" launched with **zero** crew.
"Default fill" must put a crew member in that seat (the default pick for it), whatever the other seat holds. Owner
decision: a craft with no crew and no probe core (nothing can control it) must NOT launch: the launch is refused, with
the reason in a toast (not a blocking popup).

### Camera rotates during time warp on the launch pad - [reported, owner 2026-10-31]

Warping while landed on the pad makes the flight camera rotate. The body turns under warp and the camera's frame
probably follows inertial space instead of the landed vessel's surface frame (or the vessel's landed co-rotation,
`CarryAttitude`, is applied to the craft but not the camera's reference). As the original: on the ground the camera
holds its view relative to the craft and the surface while warping. Test by numbers: the camera's direction in the
surface frame stays constant over a warp of several hours on the pad.
Likely the same frame cause (owner, same day): around 3,000 m up, a rocket flying straight up looks in the camera as if
it drifts a few degrees westward. The camera (or the up direction it uses) seems to switch to, or already follow, an
inertial frame while the ground still turns east under it. Check at which altitude the camera's frame changes from
surface to inertial and match the original (surface-relative near the ground); test by numbers that a vertical
climb keeps the craft's drawn up-axis on the camera's surface vertical within a fraction of a degree to 10 km.

### Rendezvous launch countdown says "launch now" with a minute left - [reported, owner 2026-10-31]

The countdown to the launch time for a rendezvous with a craft in orbit switches to "launch now" at 1m 08s left
(owner's reading), not at zero. A craft with more performance gives the same 1m 08s (owner), so it does not come from
the craft's ascent estimate. Launching at 1m 08s put the craft well ahead of the target, so the countdown's time is
right (owner) and only the "launch now" label comes early: find the ~68 s threshold that switches the label and make
it a few seconds. **Correction, owner later the same day:** launching at the true T-0 (timed 68 s past "launch now"
with a stopwatch) still put the craft 122 km ahead of the target, both in a 160 km circular orbit. So the computed
launch time is also too early: the countdown should run longer. The calculator showed a phase angle of -29 deg (target
behind the site); the owner ended about 9 deg ahead of the target, so for that craft about -20 deg was right (estimate). Owner flew it at -20 deg: still 50 km (about 4 deg) ahead, so the
right angle for that craft and ascent is about -16 deg, 13 deg less than the calculator's -29. Check the ascent-time estimate and the phase-angle
lead (e.g. the target's motion during the ascent, the launch site's eastward speed or the body's rotation counted
with the wrong sign or missing), and test with a stock ascent: the craft reaches the target's orbit within a few km of it. The countdown shows minutes and seconds all along (owner), so it is not rounding: the "launch
now" threshold is about 60 s, or the computed launch time is a minute off (e.g. an ascent-time lead subtracted twice or
not at all). Find which; "launch now" only within a few seconds of the right time, the lateness after it. Test by numbers at 90 s, 59 s, 5 s, 0 s and -5 s.

### "Pea" capsules: bottom node too high, inside the integrated decoupler - [reported, owner 2026-10-31]

Both "pea" capsules (the small capsules with an integrated decoupler at the bottom; find them in the install by the
owner's name in their titles) attach their bottom node at the capsule body's bottom, not at the bottom of the integrated
decoupler, so the part below sits inside the decoupler. Compare the config's `node_stack_bottom` (and any variant or
`ModuleDecouple` / model offset that moves it) with where our editor places the node and the drawn model's bottom;
check node scaling (`rescaleFactor`, `scale`) for these parts. Test by numbers: the node at the drawn mesh's lowest
point within 1 cm.
Owner, later: staging the pea capsule must also release the cradle around it (its integrated decoupler/shroud part of
the model jettisoned and drawn as separate debris, as the part's decouple/jettison modules say); today nothing comes off.
Owner: the pea's heat shield ablator did not ablate on re-entry. Possibly because the cradle still covers the underside
(the shield is occluded, so it takes no flux), or the ablator module is not read for this part. After the cradle fix,
check by numbers that the ablator resource drops during a re-entry at the usual speed.

### Editor: removing the root part also removes the loose (ghost) parts - [reported, owner 2026-10-31]

In the editor, deleting the root part deletes every loose part as well: the detached, not-attached ("ghost") parts and
branches lying in the building. They belong to no tree of the root and must stay where they are (as in the original,
where only the root's own tree goes). Check the delete path for the root and the draft's list of loose entries.

### Tracking station lets the player fly a rescue contract's craft - [reported, owner 2026-10-31]

The "Fly" button works on a rescue (or part-recovery) contract's stranded craft in the tracking station. In the original
such a craft is not the player's: it cannot be flown, switched to or recovered from the station until a vessel of the
player's comes near (it becomes the player's on rendezvous/boarding). Refuse Fly/Recover with a short reason (toast,
not a blocking popup — owner rule), keep Terminate as the original does; the same in flight's vessel switching
(`[`/`]`) and the Vessels tool. Plans 644/796 touch rescue craft; read them.

### Quickload loses a contract completed after the quicksave - [reported, owner 2026-10-31]

The owner completed a contract, crashed right after, and pressed F9 (quickload to the last quicksave, taken before the
completion). The contract is gone: not active again, apparently not paid either. As the original, a quickload restores
the whole career state of the quicksave (contracts, funds, science, reputation, completed and active lists), so the
contract must be active again exactly as at the quicksave. Check whether the contract system state lives outside the
saved flight state or is not reloaded on quickload (the session's contract engine kept in memory across a load).
Reproduce: quicksave with an active contract, complete it, quickload, assert it is active and funds equal the save's.
Owner, later: the Messages list still says the contract was completed after the quickload, so the completion (and
likely its pay) survived the load while the contract vanished. The message log must also be restored to the quicksave
(messages posted after it removed).

### Contract flight waypoints can lie inside the terrain - [reported, owner 2026-10-31]

Contract altitudes are above sea level (checked, see `backlog/contract-condition-checks.md`). A survey or flight
waypoint whose altitude window is drawn at random can end up below the ground over high terrain (e.g. "below 1,500 m"
over 2,000 m mountains), so it cannot be met. The generator must check the terrain height at the waypoint: the window's
top must be above the terrain plus a safe margin (and the bottom raised to at least the terrain plus margin), or the
waypoint is re-drawn. Test by numbers over the home body's mountains.

### Editor harness scenarios stuck at the start menu (late 2026-10-31) - [reported, plan 809 surface-attach agent]

`-harness editor-fixes` (full and `-mounts-only 1`) and the unchanged `editor-attach` stayed at "screen: start menu" and
timed out, on main after plans 809/810/811. Earlier the same day `editor-fixes` passed (plan 804). First check the
launch line (Godot options, then `--`, then harness args, `-install`); if it still sticks, bisect 809 (subassembly button),
810 (game slug read at use in `Boot.Hub`) and 811. The new `-mounts-only` check (small-part surface mounts) has never run.

### "Warp here" keeps the starting rate when a higher one becomes allowed - [reported, owner 2026-10-31]

A "warp here" (warp to a chosen time or point) picks its rate under the altitude limit at the start and keeps it. As the
vessel climbs out of a body's low-altitude limit zone the allowed rate rises, but the warp stays slow. It must step the
rate up (and down again near the target or another body's limit) as the limits allow along the way, as the original's
warp-to does, and slow down to land exactly on the target time.

### Rails warp allowed while an engine is burning - [reported, owner 2026-10-31]

The player can step up to rails (on-rails) time warp while an engine is thrusting. As the original: rails warp is refused
while the vessel accelerates under thrust (only physics warp is allowed), with the usual on-screen message. Check
`ClampWarpRate` and the hub/tracking-station frozen path of plan 786 (which must not open this up for the flown vessel).
Owner design choice: every refused warp (rails or physics) says why in a toast (`PostMessage(..., toast: true)`), never a
popup or dialog that blocks input.

### LY-10 landing gear strut does not compress - [verified, plan 808 wheels harness]

The `GearSmall` (LY-10) drawn strut never moves with suspension compression; the `wheels` harness now skips the
strut-slope check for a strut that does not move. Check which transform the original's wheel suspension module names for
this part and whether we bind it.

### Editor: a part blocks its own attach nodes - [reported, owner 2026-10-31]

The editor now lets a part's body block attach nodes (an occupied space hides nodes inside it), but a part also blocks
its own nodes, so nothing can be placed on the underside nodes of that same part. Owner decision: a part never blocks
its own nodes, only other parts' nodes. Find the plan that added node blocking (search `docs/plans/` for node
blocking/occlusion in the editor) and exclude the node's own part from the test.

Investigated (plan 788): the rule is plan 754 (`EditorPlacementController.NodeVisible`, `SurfaceNearerThanNode`) and both
already skip the node's own part. `-harness editor-fixes -p754 nodes` now also aims at the bottom node of the long tank and
of the root seen from above and the far side (only their own bodies in the way), and both take the part, so the owner's case
is not reproduced. Needs the owner's exact steps (which part, which node, which view, what was attached above it).

### Plume fit: four nozzles the picture-based fit flags by its own limits - [plan 694's `fit` run, `PERIAPSIS_PLUME_FIT=1 -harness plumes`]

Plan 694's picture-based fit over all 91 engine parts/variants/modes (114 nozzles) flags four nozzles that are the harness's own limits, to read by eye in `fit-<part>.png`: `liquidEngineMini` and `liquidEngineMini_v2` measure the engine body, not the bell (bell drawn 0.46 m against a 0.23 m bell); `microEngine_v2-Shroud` and `liquidEngineMini_v2-Shroud` are drawn inside a shroud wider than the bell; `solidBooster_sm` is the deprecated box-shaped part with no bell (its flame starts at the box's end).

### Sound that is still missing - [data or sim missing]

No data file names a clip for crew and EVA (jetpack, footsteps), docking, or the 104 `EFFECTS` groups no module names (`docs/29` section 8 question 2); those stay undone because the install holds no data to take them from. No occlusion. Plan 620 did the listener effects (a low-pass on the effects bus by air density, a further cut and -6 dB in the cockpit view; values `[H]`, the install holds none). Plans 504 and 617 did the ambience beds (hub day and night, editors, menu, four space tracks) and Doppler.

### Body spin flag: shipped-game reading needed - [`[P]`, plan 667]

Bodies turn by the per-body flag at rotation+100 (7 of 17 once per orbit; the home body's stored solar day converted to sidereal), checked against the community wiki for 17 of 17 (`docs/15` section 11.2b). It is `[P]`, not `[C]`: one reading of the day of id 15 or 16 in the shipped game closes it (`observations/QUEUE.md` Q-15-11).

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
