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
