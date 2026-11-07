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

### No node and no periapsis alarm on a planned path after an escape to the star's orbit — [reported]

Owner, 2026-11-07: with a planned escape from the home body into orbit of the star, (1) clicking the path after the sphere change to add a manoeuvre node is refused with a warning (wording not recorded); this must be supported, as in the original, which allows nodes on any later patch. (2) Asking for a periapsis alarm on the star-orbit patch says "The orbit has no periapsis ahead". Both suggest node placement and alarms are tied to the vessel's current patch; make them take the clicked or selected patch (its body, epoch and elements).
(3) After time-warping until the vessel actually was in the star's orbit, adding a node works but the frame rate falls to 1-2 fps on the owner's main computer (performance, high priority). Suspect the planned path after a node on a star orbit: very long period, many patches or encounter searches across planets each frame instead of throttled/cached (see "Presentation performance" in `AGENTS.md`; plan 1558's 1024-sample settled paths and crossing search are recent). Measure with `PERIAPSIS_FRAME_PROF=1` before guessing. The owner notes the planned path was cached before, so this is likely a regression: a cache that is missed or invalidated every frame in this regime (star orbit with a node). Bisect against older `main` commits (plan 1558 first) with the same save. Unclear from the report whether the "no periapsis ahead" alarm message was given before or after the vessel itself entered the star's orbit; if after, the alarm is wrong on a closed star orbit too. Related: the entry above on nodes placed inside the minor moon's sphere.

### A manoeuvre node placed on the path inside another sphere of influence lands in the current one, off the path — [reported]

Owner, 2026-11-07: clicking the planned path where it lies inside another body's sphere (after an encounter or an escape) to add a node does not put the node there. The node appears in the current sphere at a point that is not on the orbit. Repro (owner): the vessel is still in transit, about halfway between the home body and the minor moon, orbiting the home body on a path that crosses the minor moon's sphere; the map is focused on the minor moon; the node is put on the encounter segment inside that sphere. So the camera's focus body differs from the vessel's current body; suspect a frame mix-up between the focused body's display origin and the patch's body. Suspect the click-to-node path resolves the clicked time against the current patch's elements (or converts the clicked position relative to the wrong body) instead of the patch the click hit. Recent: plan 1558 changed planned-path sampling (spacing by turning, 1024 samples settled) and may have changed which patch or sample a click maps to; check before and after it.

### "Undersize Signals Intelligence Satellite" has no attachment nodes — [reported]

Owner, 2026-11-07: this part has no nodes in the editor (nothing attaches to it, it attaches to nothing). It is DMagic's `dmSIGINT.Small` (`<workshop>/KSP-modtest/GameData/DMagicOrbitalScience/OversizeScience/SIGINT_Small.cfg`, the owner's mods test install). It has no `node_stack_*` lines: its two nodes are `NODE { name = top; transform = Node.Stack.Top; size = 2 }` blocks that place the node at a transform of the model (`SIGINT.mu`, used through a `MODEL {}` block with `scale = 0.5, 0.5, 0.5`). The part reader evidently does not turn transform-placed `NODE` blocks into attachment nodes (only B9PartSwitch and dynamic nodes read `NODE` today). Fix: read the position and direction from the named model transform, with the `MODEL` scale applied, and check the other parts in that folder (owner confirmed 2026-11-07 that the smaller sibling part has no nodes either) (`SIGINT.cfg`, `SIGINT_End.cfg`, the Recon parts) and all of `KSP-modtest/GameData` for the same form.

### Map zoomed out to several planets still draws vessels orbiting a planet or moon — [reported]

Owner, 2026-11-07: when the map is zoomed out far enough to see several planets, hide every vessel (marker and orbit line) that is not in orbit of the star. Vessels around a planet or moon crowd the planet's marker at that scale. Pick the threshold by the camera distance relative to the focused body's sphere of influence (a vessel's parent sphere smaller than a few pixels), and keep the active vessel and the target visible.

### The flats on the home body's minor moon have sides of one uniform slope — [reported]

Owner, 2026-11-07: the sides of the flats (the flat plains on the home body's minor moon) are the same angle everywhere. Most should be less steep and some could be steeper, as in the original. Start from plan 349 (flats) and plan 343 (biome terrain): find what shapes the transition from flat to surrounding terrain (a fixed blend width or slope) and take its variation from the install's terrain data, not an invented noise.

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
