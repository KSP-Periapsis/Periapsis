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
- The catalogue pictures of the three Near Future nuclear fuel containers (`nfe-nuclearfuel-0625-1`, `-125-1`, `-25-1`) are pure black (`-harness editor-catalogue -install <modded copy>`: every opaque sample is RGB 0 although the picture has 1711 to 2608 of 6400 opaque samples). Ruled out by number (plan 1529): the albedo file resolves to the right `.dds` and decodes with 94 to 100 % non-black samples, the mesh has no zero or NaN normal, tangent or position, the material list maps `Container` to the opaque `KSP/Bumped Specular` material (the lights use the alpha-blended and additive ones), and `PERIAPSIS_PART_SPECULAR=off` changes nothing. Not found: why a lit opaque textured mesh draws black. Next step is a large render of this one part in the editor scene, then bisect by hiding `FuelLights` and `WasteLights` (their alpha-blended material ignores `_TintColor`, and their 5-unit extent also sets the preview framing).

---

This list holds open defects only; missing features and design gaps are plan stubs in `docs/plans/backlog/`. A
plan that fixes an entry deletes it here and names it on the plan's `**Fixes:**` line; the plan's Problem and Outcome
are the record. Entries fixed before 2026-10-09 are in git history
(`git log -S "<title>" -- docs/plans/known-bugs.md`).

### Navball still not sharp enough - [reported]

Owner report 2026-11-07: "Since we are now making the navball ourselves, i think it should look sharper than it does." Plans 1490/1512 already render the ball at screen size with a generated 2048x1024 colour map and anisotropic filtering. Next: draw the lines, degree marks and numbers procedurally in the ball's shader (analytic anti-aliased lines from the sphere coordinate, resolution-independent) instead of sampling a texture, and check the markers/bezel too. Judge by one close-up screenshot against the current build.

### Parachute deploy puffs - [reported, not reproduced]

Owner report 2026-11-05 (night, ocean, low altitude, Mk16 chute opening on a two-pod stack): two hard-edged half-disc "smoke puffs" at a deploy, one among the shroud lines where they converge, one beside the pod. Plan 1491 found no source: no stock chute config has an `EFFECTS` node, no deploy effect exists in the head, and real descents (`chute` with `PERIAPSIS_CHUTE_LOOK=descent`, stock install and the modded copy's ReStock chute, semi and full stage, side and behind, 1 s and 5 s after each) show no emitting particle system and no puff. Needed: the craft file and mod list of that flight (or its save), or the part names of the two pods; then run the same harness on it (`PERIAPSIS_CHUTE_DESCENT=height:speed` for the speed and height, `-craft`). The census in `harness-chute.json` (`particleSystemsAtFullStage`, `chutePartMeshes`) names whatever draws.
