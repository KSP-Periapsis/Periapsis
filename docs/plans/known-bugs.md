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

### Engine and heat glow: what plan 295 left out — [found 2026-10-16, plan 295]

- `ModuleColorChanger` (36 modules, 33 parts) is not driven: 28 are cabin, pod and docking-port lights toggled in flight (`_EmissiveColor`, `animRate 0.8`), for which the sim keeps no switch state (only `ModuleLight` parts have one); 8 are heat-shield char (`_BurnColor`, from the ablator). Both draw black. A plan of its own once the sim has the light switch and the char.
- The Ion engine's glow clip animates `_Color` of its glow plane, and the throttle clips of the turbojet, turbofan and ramjet nozzles and fans move transforms and a light: not played. Seven named clips do not exist in their models (v2 Mainsail, `solidBooster_v2`, two pointy cones and the standard cone, `S2-17Emissive_ESA`), so those parts never glow.
- The lag unit (`responseSpeed` closes that fraction of the gap per 1/60 s: 16.7 s for the stock 0.001), the heat ramp (the tint's, 0.5 to 1 of the limit) and sampling the clip at position times its length are chosen, not measured. Compare against a reference play of one engine (glow after 5 s and 20 s at full throttle) and adjust `PartGlow`.
- Unity was compiled offline (C# 9) but not run: `PeriapsisHarness.GlowReport()` is ready for a pad read at throttle 0 and 1.

### EVA in the Unity head not re-checked after plan 285 — [not run, plan 285]

Plan 285 moved Unity's crew input and camera-switch rules into `sim/Presentation`; the MCP bridge was not connected, so Unity parity on the harness `eva` steps was not run.

### Unity sky reads ~10 levels brighter than the shared rule; Unity's sun light read 88 degrees up for a 70 degree site sun — [measured 2026-10-16, plan 283; read over plan 293; fixed in code plan 302, NOT measured in Unity]

Noon sky (sun 70 degrees) away from the sun: Unity was a near-constant 9-11 (of 255) higher per channel than Godot at every height up to 40 km, nothing above the air; the light read 88 degrees up while the site sun was 70.

Plan 302 (code only, the MCP was down): **one cause.** The shell's sun is `-light.forward` (`BodyRenderer.RefreshAtmospheres`), and the light was aimed from `TryInertialSunDirection` (camera origin and a display angle), not
the snapshot's sun direction. A sun too high puts the sun halo's wide lobe (0.15 c^30 x 6, a neutral white, only inside the air) into a view looking away from it: on the CPU twin, view 75 degrees up, sun 70 -> under 1 level;
sun 79 -> +10 neutral at 15 m and at 40 km (11,12,13 against 1,1,3); sun 88 -> +60. That is the measured signature (neutral, height-independent, zero above the air). Nothing behind the shell adds it (the skybox is black
faces with sparse stars, the shell is unlit, ambient never touches it). The light now takes the snapshot direction (`SunLightRules.DirectionToSun`, `BodyRenderer.TrySnapshotSunDirection`), falling back to the inertial rebuild
only with no craft snapshot. Still to do with the MCP up: log the light's elevation and capture `CaptureSky` at 15 m and 40 km; if a 70 degree light still leaves a gap, the display angle (`_displayThetaRadians`) is next.

### `TerrainBuildQueueTests.Prebake_RunsOnTheBackgroundThread_AndFillsTheCache` can time out under load — [seen 2026-10-16, plan 280]

A 20 s wall-clock limit; failed once in a full `dotnet test` run while other heavy work ran, passed alone and on the rerun.
A timing-sensitive test; consider waiting on the queue's completion signal instead of wall time.

### Unity map: patch start and Sun-focus camera distance not measured in the Editor — [plan 298]

The Unity patch-centre and focus-clamp changes are compiled but were not run in Unity (MCP was down): patch start versus vessel line end, and the camera distance after focusing the Sun, are unmeasured. The Unity ghost (manoeuvre) patch still draws about the captured body positions.


### Body lift per shape: refit in plan 239

Plan 239 replaced the single 2.47 scale with a slenderness-dependent model fitted to five parts at AoA 3-15 deg (RMS 2-8 % of the
15 deg lift; points from 7 deg up within -15 to +16 %, 3 deg up to +37 % on small forces). The `Aeris 4A` recheck ran in plan 297: stable pitch slope at 300 and 1,050 m/s with `CoMOffset` applied.

### Vessel editor: a loaded plane sits nose-down, and rotating it hides the nose gear — [reported, owner 2026-10-14]

Loading the stock `Aeris 4A` into the SPH (`EditorLoadCraft`) shows it nose-down rather than level. After the owner
rotates it, the nose LY-10 gear disappears. The plane looks right when launched.
- Measured in the SPH right after load: all three gear span Y −1.102…+0.232 m in the part frame, identical to the reference
  Deployed drag cube. The `WheelCollider` transform is zeroed (plan 236), `WheelRetract` is at 85° (extended), and
  `SuspensionPivot` is at its local rest (0, 0.062, 0.925).
- So the gear model is right at load. The fault comes with the rotation.
- Candidates: the editor preview re-posing the gear or the plan-237 linked-mesh presenter against the rotated root; or
  renderer bounds not refreshed after child transforms move, culling the nose gear.
- Separately, the SPH load orientation (planes should load level) needs its own check against how the editor maps the
  craft's root rotation for the SPH.
- An earlier "sits lower than the reference" impression came from this editor view; in flight the gear matches the
  reference (owner).

### `Aeris 4A` pitch trim: stable now, trim stiffness unverified � [plan 297, 2026-10-16]

Plan 297 applied `CoMOffset` (the wing's mass now sits where its lift acts): the plane is statically stable at 100 / 50 / 10 % fuel, at 300 and 1,050 m/s, and hands off it settles to AoA about -1.3 deg instead of tumbling. What stays open: the nose-down moment at AoA 0 is -28 kN.m at 300 m/s (-194 at 1,050), so the plane needs back stick to hold level, and the stability may be stiffer than the reference's ("slowly oscillates, needs small corrections"; owner). No reference pitch figure exists in `docs/`. Needed from the owner (original game or reconstruction), stock `Aeris 4A`, gear up, 5.8 km, 300 m/s, full fuel: the centre of mass in craft coordinates, the neutral-stick AoA it settles to (throttle 0, SAS off), and the period of the short pitch oscillation after a stick tap. Top-speed reference figures (1,380 m/s at 500 m, 353 kN per jet) are in `OBS`/plan 233 history and remain matched. Editor snapshots still place the mass at part origins. See `docs/plans/297-aeris-pitch-trim.md`.

### Editor snapshots place mass at part origins - [plan 297, 2026-10-16]

`EditorAssemblyDraft.Snapshot()` builds its parts without `CoMOffset`, so the editor's centre of mass, dV and any readout from it ignore the offset that flights, saves and docking now use (plan 297). On the stock `Aeris 4A` the flight centre of mass is 0.55 m from the editor's (assembly Z); Kerbal X differs by 0.8 mm. Fix: carry `CoMOffset` from the catalogue into the draft entries.

### Atmosphere rendering: cosmetic leftovers from plan 240 — [verified, 2026-10-14]

- The sun disc sits a few degrees off the centre of its glow. The glow follows the light direction, the disc the
  star body's display position. Owner: not important.
- Duna's limb is faint (density floor `MinDensityScale` 0.05); the noon horizon leans slightly teal and the
  high sunset sky slightly olive (the 0.55 µm green fallback). Stars stay faintly visible at noon.
- Not captured: the night side from orbit, and looking down from inside the shell. The frame-time check (no
  measurable cost) ran on the runway before the sun halo was added, not in orbit.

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
