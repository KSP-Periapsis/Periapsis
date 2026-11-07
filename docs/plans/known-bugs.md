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

### Sound that is still missing - [data or sim missing]

No data file names a clip for crew and EVA (jetpack, footsteps; observation Q-29-clips) or the 104 `EFFECTS` groups no module names (`docs/29` section 8 question 2; observation Q-29-unnamed-groups); `docs/observations/OBS-2026-11-03-embedded-audio-clip-bindings.md` found no jetpack or footstep clip anywhere in the data (`[P]`) and nothing that binds the 104 groups; those stay undone because the install holds no data to take them from. No occlusion. Plan 620 did the listener effects (a low-pass on the effects bus by air density, a further cut and -6 dB in the cockpit view; values `[H]`, the install holds none). Plans 504 and 617 did the ambience beds (hub day and night, editors, menu, four space tracks) and Doppler.

### An engine flame shows for about half a second after the map closes — [reported, blocked]

Owner, 2026-11-07: stop a burn with the map open, close the map, and the flame is drawn for about half a second. Plan 1548 ruled out the plume nodes: `-harness map-plume` (cuts the throttle behind the open map and closes it two frames later; 10 of 16 frames behind the map still showed a flame, as plan 1487's five-a-second posing allows) found 0 of 68 frames after the close with a plume tube shown or an engine running, because `Boot.PoseNodes` poses the craft on the first frame the map is not active. What is left is unmeasured: the upscaler change when the map closes (`DisplayApplier.SetTemporalSuspended`, FSR 2.2 comes back, plan 473) with a history picture of the last flight frame, or a picture-level effect the nodes do not show. Needs a screenshot run with FSR 2.2 on (`-harness map-plume` with the upscaler setting) before a change.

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

### Modded part visuals - [reported]

What plan 1472 did not settle (checked on the owner's CKAN copy, `KSP-modtest`):

- 13 DMagic parts (`dmUSAsert`, `dmUSGoo`, `dmUSMat`, ... `USRPWS`) name a model in `UniversalStorage/Parts/US_1M110_Wedge_ScienceBay`, a folder the copy does not have (the mod is a dependency of that part group); they draw the placeholder cube. Nothing to change in the engine unless the dependency is meant to be optional.
- The ReStock chute canopies (5 parts) are posed from their deploy clips' bones, checked in the `chute` scenario with forced phases and airflow, not in a real descent: the canopy's trail turn uses the stock chutes' long axis (model +Z), which this skinned model may not share.
- The lit cockpit windows of the Near Future pods at rest in the editor are drawn from the file's own values and were not compared with the original game, so if they are wrong that is not one of plan 1472's causes either.

---

This list holds open defects only; missing features and design gaps are plan stubs in `docs/plans/backlog/`. A
plan that fixes an entry deletes it here and names it on the plan's `**Fixes:**` line; the plan's Problem and Outcome
are the record. Entries fixed before 2026-10-09 are in git history
(`git log -S "<title>" -- docs/plans/known-bugs.md`).


### Harness sweep failures (plan 1541, 2026-11-07) - [measured]

Failures of the stock-install sweep on `origin/main` (`8b32bbed`), each also checked on `48618c36` (main as of plan 1515):

- `-harness navball`: `rimFitOk` false and `data.match` false for both the Prograde and the Normal hold (`rimSamples`: scale 0.45 at 75 and 89 degrees where the rim fit wants 1). Identical on `48618c36`; passed in plan 497. Predates plan 1527.
- `-harness partwindow`, check `eva`: "both windows are back, visible, pinned, at their positions" fails, engine window at y 299.24 against 274 before. Identical on `48618c36`.
- `-harness hub`, haze: the building haze fraction over the terrain rule is 0.93 to 1.32 at 3000 to 6000 m (limit 10 %), where `48618c36` read 1.02 to 1.09. It fails on every build from `f4dc5b42` (plan 1521) on; plan 1516's build (`42ec88fa`) passed only because it had fewer than 8 usable points (ratios null), so the check may be fragile (points picked by what is visible) rather than the haze wrong. Plans 1517 to 1520 were not built separately. Look at `buildingHazeMedian` (0.0719 before, 0.082 after at 4500 m) against `groundBesideHazeMedian` (0.0677, 0.0668).

### Parachute deploy puffs - [reported, not reproduced]

Owner report 2026-11-05 (night, ocean, low altitude, Mk16 chute opening on a two-pod stack): two hard-edged half-disc "smoke puffs" at a deploy, one among the shroud lines where they converge, one beside the pod. Plan 1491 found no source: no stock chute config has an `EFFECTS` node, no deploy effect exists in the head, and real descents (`chute` with `PERIAPSIS_CHUTE_LOOK=descent`, stock install and the modded copy's ReStock chute, semi and full stage, side and behind, 1 s and 5 s after each) show no emitting particle system and no puff. Needed: the craft file and mod list of that flight (or its save), or the part names of the two pods; then run the same harness on it (`PERIAPSIS_CHUTE_DESCENT=height:speed` for the speed and height, `-craft`). The census in `harness-chute.json` (`particleSystemsAtFullStage`, `chutePartMeshes`) names whatever draws.
