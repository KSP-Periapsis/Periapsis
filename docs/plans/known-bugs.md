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

### Parts with several MODEL blocks: hull, bounds and surface-attach read the first block only - [found, plan 990]

The head now draws every `MODEL` block of a part (`PartModelBlocks.Extras`, `ModelBuilder.AddExtraBlocks`; 21 install parts have later
blocks), but `PartMeshBounds`, `PartHullPoints`, `ComputedDragCube` and the editor's collider/surface-mount reads still use the first
block's mesh. An engine plate's shroud (and a fairing base's truss) is drawn yet takes no part in the part's box, hull points or
collision. Also left as before: a part whose resolver picked a later block for its variant (the nose cones, plan 444) draws that
block only, and the first block's own `position`/`rotation` is read for a single-block part only.

### KV capsules: the released cradle is presentation only - [found, plan 890]

The cradle (`Jettison` object) a KV capsule sheds when what was under it leaves is a drifting copy drawn by the head
(`CradleDebris`, 20 s). It is not in the sim: the cradle's mass stays on the capsule, and the capsule draws its cradle again
after a reload (the release is remembered only by the drawn model, `PartVisibility`). A real release needs a per-part
"object released" state in the vessel save and the mass moved to a debris piece.

### Editor: mirror/radial copies do not fill the other free nodes of a multi-node part - [owner 2026-11-01, plan 921 left it]

With mirror symmetry, an engine placed on one bottom node of an engine plate should fill the plate's matching free bottom
nodes with the copies, as the original does (`EditorSymmetryCopies.Collect` places copies by pose, not by free node). Not
done in plan 921 (it only stopped a stack-joined neighbour's mesh from hiding the other nodes). Needs a harness count
(copies on the plate's nodes) on `adapterLargeSmallQuad` with `liquidEngine`.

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
