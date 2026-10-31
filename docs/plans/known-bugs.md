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

### Science contracts ask for impossible situation and biome pairs - [reported, owner 2026-10-31]

A "gather scientific data" contract at the home body asked for a result splashed down in the deserts, which has no
water. The generator must only pair a situation with a biome where it can happen: splashed only in biomes that hold
water (shores, water, ice caps where the sea reaches), landed not in open water; check the same for field research
(plan 783) and survey waypoints. Derive "has water" from the body's own data (ocean flag plus the biome map or terrain
height below sea level), not a hand list. Owner: a desert may hold a river, so a biome counts as wet when any of its area
lies below sea level on an ocean body; only biomes with no water at all lose the splashed situation.

### Terrain seam on the home body's major moon - [reported, owner 2026-10-31, screenshot]

A visible straight seam in the ground's shading at about latitude -0.447, longitude -105.660 on the home body's major
moon (`Mun`): the ground on one side of a line is lit differently from the other (normals or a texture/tile edge not
matching across a terrain patch or quad boundary). Seen from a landed craft, low enough that the near-ground shader terrain draws it (owner), so look first at the
terrain shader's near-ground path (its tiling/blend or normal across a patch edge). Reproduce at that spot with the sun high.

### Transmit All: no warning, and no cancel while sending - [reported, owner 2026-10-31]

"Transmit All" sent without the warning the owner expected (the original asks before transmitting results whose
transmit value is below their recovery value, and warns when the antenna's charge will not last), and the button does
not turn into a Cancel button while the transmission runs. Owner: it should warn, and show Cancel while transmitting
(cancelling stops the queue; packets already sent stay sent).

### Two burn indicators in flight - [reported, owner 2026-10-31]

Flight shows two manoeuvre burn indicators (burn time / delta-v left). Owner decision: keep the one on the navball, remove
the other one.

### Editor: a part blocks its own attach nodes - [reported, owner 2026-10-31]

The editor now lets a part's body block attach nodes (an occupied space hides nodes inside it), but a part also blocks
its own nodes, so nothing can be placed on the underside nodes of that same part. Owner decision: a part never blocks
its own nodes, only other parts' nodes. Find the plan that added node blocking (search `docs/plans/` for node
blocking/occlusion in the editor) and exclude the node's own part from the test.

Investigated (plan 788): the rule is plan 754 (`EditorPlacementController.NodeVisible`, `SurfaceNearerThanNode`) and both
already skip the node's own part. `-harness editor-fixes -p754 nodes` now also aims at the bottom node of the long tank and
of the root seen from above and the far side (only their own bodies in the way), and both take the part, so the owner's case
is not reproduced. Needs the owner's exact steps (which part, which node, which view, what was attached above it).

### Tracking station shows no debris - [reported, owner 2026-10-31]

The owner sees no debris in the tracking station (game with a craft in a 73 x 90 km orbit, after staging). Check whether
dropped stages are kept as vessels in orbit (or destroyed/never saved), and whether the tracking station's list and map
filter out debris (the original lists debris under its own type filter and draws its orbits).

Traced 2026-10-31 (agent, `TrackingDebrisTests`): in the sim a stage dropped in a 73 x 90 km orbit is kept as a vessel of type Debris, is in
`ToFlightSaveText` (2 vessels), survives hub entry (`DestroyDoomedUnloadedVessels` removes nothing) and is a row under the Debris filter
(`VesselList` -> `TrackingStationModel.Rows`/`Filter`, situation Orbiting); one dropped at 30 km on a falling path is destroyed when unloaded,
as the original. The map draws debris dots (`MapView.Station`). So no code path drops it in these cases, and the owner's `sandbox-63` save
holds only the one vessel. Still open: which staging the owner did (a stage dropped in the air on the way up is destroyed by design). Ask
for the repro: where was the stage dropped, and was the tracking station opened right after?

### Editor harness: `editor-fixes` fails "the mount normal must be the face's, the worst dot is 0,481" - [verified, 2026-10-31]

`-harness editor-fixes` (`EditorCheck.Fixes.cs` line ~360, the wing-lift attach step) reports a worst mount-normal dot of 0.481 against the 0.98 bar. It is the only failure left in the scenario; not looked into yet.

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
