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

### "Hold target" still reported not pointing at the target or switching off near it - [reported, owner 2026-10-31]

Not reproduced: a sim test (`TargetHoldTests`) with a rails target 200 m and 20 km away resolves a held nose within 0.001
degrees of the relative position direction, and nothing in `DemoFreePlaySession` drops the mode on distance. Still to check
in a live rendezvous: a target that is a loaded (physics) vessel, the Docking view at under 2 km, and whether the owner's
button press reached `StabilityHoldMode.Target` (the buttons now read "hold Target" on hover).

### KV capsules ("pea" is the KV-2): the integrated cradle is not jettisoned, and the ablator does not ablate - [reported, owner 2026-10-31]

Owner: staging a KV capsule must also release the cradle around it (the model object named `Jettison`, the mesh of the
`vostok` ring with children `JCOL1`/`JCOL2`, which the part's `ModuleAnchoredDecoupler` names as its `anchorName`),
drawn as separate debris; today nothing comes off. Needs a per-part "jettison this object" state in the sim snapshot and a
debris draw; the node half is done (plan 840).
Owner: the pea's heat shield ablator did not ablate on re-entry. `ModuleAblator` is read for all eight stock parts that
carry it (`AblatorDataTests`), so "not read" is ruled out. Possibly the cradle still covers the underside (occluded, no
flux). After the cradle fix, check by numbers that the ablator resource drops during a re-entry at the usual speed.
Also open: `PartMeshBounds`/`PartHullPoints`/the drag cube read the KV and Mk2 capsule meshes without the `MODEL` block's
`position` (0.2 and 0.25 m up), so their hull and collision bounds sit that far low.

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
