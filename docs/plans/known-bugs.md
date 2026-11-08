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

### Landing aids cost about 25 ms every 0.4 s while a plan is on a star orbit — [verified]

Measured by plan 1562 (a node a quarter orbit ahead on a 1.6e10 m star orbit, six bodies): `LandingAids` (`ComputeLandingAids`) takes 22 to 28 ms each time it is recomputed (every `LandingAidsMinRealSeconds` of real time while the clock runs); the rest of the path logic is under 1 ms. The cost is `LandingPrediction.Predict`'s own 256-sample `ForwardOrbitPath.Sample` for the present path and for each node's path (the turning-spaced times of plan 1558). A path whose periapsis is far above the highest terrain and that meets no other sphere cannot land, so the sample need not be walked for it.

### Map zoomed out to several planets still draws vessels orbiting a planet or moon — [reported]

Owner, 2026-11-07: when the map is zoomed out far enough to see several planets, hide every vessel (marker and orbit line) that is not in orbit of the star. Vessels around a planet or moon crowd the planet's marker at that scale. Pick the threshold by the camera distance relative to the focused body's sphere of influence (a vessel's parent sphere smaller than a few pixels), and keep the active vessel and the target visible.

### Sound that is still missing - [data or sim missing]

No data file names a clip for crew and EVA (jetpack, footsteps; observation Q-29-clips) or the 104 `EFFECTS` groups no module names (`docs/29` section 8 question 2; observation Q-29-unnamed-groups); `docs/observations/OBS-2026-11-03-embedded-audio-clip-bindings.md` found no jetpack or footstep clip anywhere in the data (`[P]`) and nothing that binds the 104 groups; those stay undone because the install holds no data to take them from. No occlusion. Plan 620 did the listener effects (a low-pass on the effects bus by air density, a further cut and -6 dB in the cockpit view; values `[H]`, the install holds none). Plans 504 and 617 did the ambience beds (hub day and night, editors, menu, four space tracks) and Doppler.

### A craft that leaves a small moon's sphere inside one long rails jump is re-placed with the bodies at the jump's end — [known, not fixed]

Plan 1558 cuts a long rails jump at the first sphere **entry** (`World.EarliestSoiEntry`), so a deep pass of a small moon is entered and deflected. The **exit** is not cut: `AdvanceRailsCore` steps with the body positions of the jump's end, so a craft that leaves a moon's sphere inside the same jump is re-elementised about the parent with the moon where it is at the end (a position error of the moon's travel since the exit, up to a few hundred km at high warp). Same cut for the radius crossing (closed form from the conic) would fix it.

### An engine flame shows for about half a second after the map closes with only stock engines — [reported, unconfirmed]

Owner, 2026-11-07: stop a burn with the map open, close the map a good while later (native resolution, no FSR, in orbit), and a flame is drawn for about half a second. Measured, `-harness map-plume` (pad, and `-site orbit` with a rails warp behind the map): the stock plume tubes, the heat glow and the stock smoke are right on the first frame after the close, on rails or in physics. A mod engine's own particle emitters (`ModelEmitterNodes`) did show it; that is the one cause found. If the flame is still seen on a craft with only stock engines, the cause is not in the nodes the harness reads (a picture-level effect, or the upscaler change at `DisplayApplier.SetTemporalSuspended` with FSR 2.2 on); needs the owner's craft and settings.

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

### Parachute deploy puffs - [reported, not reproduced]

Owner report 2026-11-05 (night, ocean, low altitude, Mk16 chute opening on a two-pod stack): two hard-edged half-disc "smoke puffs" at a deploy, one among the shroud lines where they converge, one beside the pod. Plan 1491 found no source: no stock chute config has an `EFFECTS` node, no deploy effect exists in the head, and real descents (`chute` with `PERIAPSIS_CHUTE_LOOK=descent`, stock install and the modded copy's ReStock chute, semi and full stage, side and behind, 1 s and 5 s after each) show no emitting particle system and no puff. Needed: the craft file and mod list of that flight (or its save), or the part names of the two pods; then run the same harness on it (`PERIAPSIS_CHUTE_DESCENT=height:speed` for the speed and height, `-craft`). The census in `harness-chute.json` (`particleSystemsAtFullStage`, `chutePartMeshes`) names whatever draws.
