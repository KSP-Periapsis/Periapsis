# Known bugs and deferred issues

Collected during implementation. Each entry names the plan/feature, the symptom, and any
diagnosis so far. Fix or triage when the relevant area is next touched.

Only game problems belong here. Editor-only resource use is not one: the Editor's Mono heap growing to tens of
GB before it collects is expected on the 64 GB development machine. Do not log it.

**Unity is frozen (2026-10-16, ADR-017):** entries headed "(Unity, frozen)" are won't-fix.

Entries are marked with how much confidence to place in them:

- **[verified]** — read in the code, or observed in a log/profile during the session that recorded it.
- **[reported]** — carried from a plan doc or a sweep; plausible and cited, but not independently
  re-confirmed here. Verify before acting.
- **[blocked]** — diagnosed, but the fix needs information nobody has measured yet.

---

## Open

### Harness `manoeuvre`: the burn never starts, the node marker does not centre in the hold - [found 2026-10-19, plan 384]
`-harness manoeuvre -site orbit` places and retimes the nodes correctly, then in the burn phase the navball's manoeuvre marker never gets within the align tolerance with the Manoeuvre hold on (the scenario waits its 400 s and fails: "the burn did not finish within 400 s", no arc samples). Identical on a clean `origin/main` at c104d250 (405.6 s there), so it was introduced by an earlier plan; the plan 331 run of the same scenario passed. Not diagnosed. [verified]

### Five bodies turn with an assumed day: owner measurement needed - [blocked, plan 347]

Every body now turns with the rotation period stored in its `CelestialBody` object (`docs/15` section 11). Four bodies (ids 6, 9, 13, 14) store a 100 s placeholder, not a period: `StockBodyConfigGenerator.ResolveRotationPeriod` turns them once per orbit about their parent (`[H]`, a guess that they are locked to their orbits). Id 12 stores the home body's 21,600 s, probably a copied default, and uses it. **Owner measurement needed: one sidereal day for ids 6, 9, 12, 13, 14** (an observation record in `docs/observations/`); add a `RotationPeriods` row with the record as its `Source` and the row wins. [blocked]

### Most engine sounds are silent: embedded Vorbis clips cannot be decoded - [found 2026-10-16, plan 315]
The Vorbis banks in the player files have no setup headers (`docs/08` section 2.2.7), so engage, disengage, flameout, jet, ion and vent clips (130 of 193 engine voices in the census) play nothing; only PCM16 and loose WAVE clips sound, with two stand-ins for the heavy engines' loop. The Unity head's sound player has not been run in the Editor. Backlog `sound-part-b`. [verified]

### Godot editor has no 30 s periodic autosave - [found 2026-10-16, plan 309]
Unity's editor also autosaves the draft every 30 s; the Godot editor writes `autosave-<facility>.craft` on Launch and Return only, so a crash or kill mid-edit loses the draft. [verified]

### Godot editor thrust-centre marker sits at engine part origins, not nozzle transforms - [found 2026-10-16, plan 309]
Unity's flight CoT marker sits at each engine's thrust-vector transform; the shared `CraftAssembly.ThrustCentre` (and so the Godot editor marker) uses part origins, the sim's own thrust anchor, so the marker can sit a little off the nozzle. Flight physics apply thrust from the same part origins. [verified]

### Runway launch at facility tier 1 or 2 stands off the strip - [found 2026-10-16, plan 310]
Sim runway launch uses the tier 3 strip (`DemoFreePlaySession.StockRunway*` constants); a tier 1 or 2 game has a different runway (End09 at x = -1153 and -1185 against -1303; End27 at 981 and 1006 against 1125). Godot hub run at tier 1: HUD heading 089.7, pitch -9.8. Unity uses the same constants. Needs its own plan.

### Engine and heat glow: what plan 295 left out — [found 2026-10-16, plan 295]

- The heat-shield char `ModuleColorChanger` (8 modules, `_BurnColor`, driven by the ablator) is not driven and draws black. A plan of its own once the sim has the char.
- The Ion engine's glow clip animates `_Color` of its glow plane, and the throttle clips of the turbojet, turbofan and ramjet nozzles and fans move transforms and a light: not played. Seven named clips do not exist in their models (v2 Mainsail, `solidBooster_v2`, two pointy cones and the standard cone, `S2-17Emissive_ESA`), so those parts never glow.
- The lag unit (`responseSpeed` closes that fraction of the gap per 1/60 s: 16.7 s for the stock 0.001), the heat ramp (the tint's, 0.5 to 1 of the limit) and sampling the clip at position times its length are chosen, not measured. Compare against a reference play of one engine (glow after 5 s and 20 s at full throttle) and adjust `PartGlow`.
- Unity was compiled offline (C# 9) but not run: `PeriapsisHarness.GlowReport()` is ready for a pad read at throttle 0 and 1.

### (Unity, frozen) EVA in the Unity head not re-checked after plan 285 — [not run, plan 285]

Plan 285 moved Unity's crew input and camera-switch rules into `sim/Presentation`; the MCP bridge was not connected, so Unity parity on the harness `eva` steps was not run.

### (Unity, frozen) Unity sky reads ~10 levels brighter than the shared rule; Unity's sun light read 88 degrees up for a 70 degree site sun — [measured 2026-10-16, plan 283; read over plan 293; fixed in code plan 302, NOT measured in Unity]

Noon sky (sun 70 degrees) away from the sun: Unity was a near-constant 9-11 (of 255) higher per channel than Godot at every height up to 40 km, nothing above the air; the light read 88 degrees up while the site sun was 70.

Plan 302 (code only, the MCP was down): **one cause.** The shell's sun is `-light.forward` (`BodyRenderer.RefreshAtmospheres`), and the light was aimed from `TryInertialSunDirection` (camera origin and a display angle), not
the snapshot's sun direction. A sun too high puts the sun halo's wide lobe (0.15 c^30 x 6, a neutral white, only inside the air) into a view looking away from it: on the CPU twin, view 75 degrees up, sun 70 -> under 1 level;
sun 79 -> +10 neutral at 15 m and at 40 km (11,12,13 against 1,1,3); sun 88 -> +60. That is the measured signature (neutral, height-independent, zero above the air). Nothing behind the shell adds it (the skybox is black
faces with sparse stars, the shell is unlit, ambient never touches it). The light now takes the snapshot direction (`SunLightRules.DirectionToSun`, `BodyRenderer.TrySnapshotSunDirection`), falling back to the inertial rebuild
only with no craft snapshot. Still to do with the MCP up: log the light's elevation and capture `CaptureSky` at 15 m and 40 km; if a 70 degree light still leaves a gap, the display angle (`_displayThetaRadians`) is next.

### `TerrainBuildQueueTests.Prebake_RunsOnTheBackgroundThread_AndFillsTheCache` can time out under load — [seen 2026-10-16, plan 280]

A 20 s wall-clock limit; failed once in a full `dotnet test` run while other heavy work ran, passed alone and on the rerun.
A timing-sensitive test; consider waiting on the queue's completion signal instead of wall time.

### (Unity, frozen) Unity map: patch start and Sun-focus camera distance not measured in the Editor — [plan 298]

The Unity patch-centre and focus-clamp changes are compiled but were not run in Unity (MCP was down): patch start versus vessel line end, and the camera distance after focusing the Sun, are unmeasured. The Unity ghost (manoeuvre) patch still draws about the captured body positions.


### Body lift per shape: refit in plan 239

Plan 239 replaced the single 2.47 scale with a slenderness-dependent model fitted to five parts at AoA 3-15 deg (RMS 2-8 % of the
15 deg lift; points from 7 deg up within -15 to +16 %, 3 deg up to +37 % on small forces). The `Aeris 4A` recheck ran in plan 297: stable pitch slope at 300 and 1,050 m/s with `CoMOffset` applied.

### (Unity, frozen) Vessel editor (Unity): rotating a loaded plane hides the nose gear — [reported, owner 2026-10-14; not reproduced]

After the owner rotates a plane loaded into the Unity SPH (`EditorLoadCraft`), the nose LY-10 gear disappears. The plane looks right when launched.
- Measured in the Unity SPH right after load: all three gear span Y -1.102...+0.232 m in the part frame, identical to the reference Deployed drag cube. The
  `WheelCollider` transform is zeroed (plan 236), `WheelRetract` is at 85 degrees (extended), and `SuspensionPivot` is at its local rest (0, 0.062, 0.925).
- The Godot editor does not show it: after a 20 degree roll, a 20 degree pitch and a 70 degree camera orbit all three gear parts keep 13 of 13 meshes visible and inside
  the view (`editor-plane`, plan 299). The Unity bridge was down for plan 299, so the Unity side is unchecked.
- Candidates, Unity only: the editor preview re-posing the gear or the plan-237 linked-mesh presenter against the rotated root; renderer bounds not refreshed after child
  transforms move, culling the nose gear; the plane, which was drawn nose-down until plan 299 and so had its nose gear lowest, pushed into the floor by a rotation.
  Recheck first on a plan 299 build: load the `Aeris 4A`, rotate the root, look for the nose gear.
- Compatibility (plan 299): SPH `.craft` files saved by either head before plan 299 were written in the old frame and now load rotated 90 degrees; VAB and stock files are unaffected.

### `Aeris 4A` with assist off: nose settles at AoA -1.2 degrees and rings (zeta 0.26) - [plan 355, 2026-10-19]

Plan 355 fixed what the owner sees with assist on (its default): stick centred holds altitude, a full pull settles, a sideslip turns into the airflow. With assist **off** the airframe is what the data describe and it differs from the original as the owner describes it: hands off it settles at AoA -1.2 degrees and descends (level at 300 m/s needs +4.1; 20 % back stick holds it), and the short period (2.1 s) rings with damping ratio 0.26 (a sharp full pull overshoots about 50 %). Centre of mass, centre of lift (0.87 m behind at AoA 0, picture 0.84) and whole-craft lift (within 1.085 to 0.984 of the readings) all agree with the references, so if the original holds level with assist off something unmodelled adds about 125 kN.m of nose-up moment at 300 m/s. Needed from the owner: the stock `Aeris 4A` in the original with SAS off, gear up, 5.8 km, 300 m/s, full fuel: the neutral-stick pitch angle and the flight-path angle (so AoA), and the period of the pitch oscillation after a tap. Also open: the scalar moment of inertia is 4.3 times the roll value of the part tensor (roll is slower than a real plane's). See `docs/plans/355-plane-handling.md`.

### (Unity, frozen) Atmosphere rendering: plan 305's changes not seen in Unity, two views not captured - [plan 305, 2026-10-16]

Plan 305 changed the shared sky rules (green absorption, green wavelength 0.59, the thin-air floor 0.15, the star fade, the star disc on the light's direction). Godot was measured; Unity only compiles.

- Not run in Unity: the sun disc against its glow, the shader's new green absorption (HLSL is not compiled offline), the noon horizon and sunset hue, the thin-air body's limb (`CaptureSky`; the MCP's editor was on another checkout). Needs the owner's eye for the hue and the limb strength.
- Not captured as pictures: the night side from orbit and looking down from inside the shell (rules tests only, `AtmosphereRules305Tests`). Unity's frame time in orbit is not measured.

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

### Godot flight camera zoom minimum is 3 m, Unity's is 5 m - [found in plan 308]

The craft zoom limits are not in the shared rules: the Godot orbit camera keeps its own 3 m minimum (`Boot.Focus.cs`) where Unity's `SolarSystemCamera` stops at 5 m. Minor; decide which value is right and set it once in `MapCameraRules`.

### A tall craft landed on the second body topples - [found in plan 332

The debug window's *Land here* (plan 332) puts the Kerbal X on the ground with its legs down. On the home body it stands still for 12 s (tilt 0 deg, speed 0). On the moon
(-12.5, 100) it starts leaning at once: tilt 0.5, 2, 5, 10, 19, 31 deg at 1, 2, 3, 5, 8, 10 s, ground speed 0.4 rising to 1.2 m/s. Same craft, same legs, no terrain height map on the moon
(a sphere of the body's radius). Not diagnosed: the ground-contact solve (hull points and legs) at 1.6 m/s2 gravity, or the moon's rotation carry, are the first suspects.

### Godot hub: the space centre's buildings keep the CPU at about 16 ms a frame - [found 2026-10-18, plan 345]
With the GPU out of the way (Low preset, 1920x1200, no other process) the hub still takes 16.7 ms: 442 draw calls, 300 of them the facilities' meshes, none batched or instanced, drawn again in the shadow pass; the tracking station (7 calls) takes 2.6 ms. Batching or merging the static facility meshes per material is the lever. [verified]

### Godot editor: the protective rocket nose cones have no catalogue picture - [found 2026-10-19, plan 353]
`editor-catalogue` reports `rocketNoseCone_v2`, `rocketNoseCone_v3` and `rocketNoseConeSize3` (two `MODEL` blocks each, the cover and the cone) as never rendered: the preview renderer finds no visible mesh in them. The same on `main` before plan 353. [verified]

### Large craft: what is left after plan 391 (a 600-part craft, laptop, Low: pad 24-31 ms, 15-stage launch 23-30 ms) - [found 2026-10-20, plan 391]
A stage press on the 600-part benchmark craft still costs a 100 to 200 ms frame (the world split `DecouplerSplit` about 7 ms a stage and worse the first time, the first JIT of the staging code, 20 to 40 MB of garbage, 40 to 70 nodes changing parent). Debris: every piece in the bubble is stepped with its own aero sample (`pw.nearby` 3 ms a frame with 35 to 50 pieces) and its nodes posed every frame (1.5 ms); only craft of 128 parts or more are sampled in parallel. Per-part nodes: 9,400 tree nodes for 600 parts (15 a part), notified through every frame the vessel root moves (1.2 ms), plus about 8 ms a frame in the renderer on the iGPU; merging each part's static meshes or a `MultiMesh` per repeated part would cut both. Allocation 2.4 MB a frame idle and 4 MB in flight (frame snapshot 0.9, thermal 0.5, the analysis, `ToBodyFrameAboutCom`). The first build of a 600-part craft takes 3.5 s (part templates 1.4 s, plumes 0.7 s). The owner's desktop (5800X3D, 9070 XT, High) has not been measured after the fix: the laptop numbers predict 35 to 40 fps on the pad and 20 to 25 in flight, short of the 37 fps floor in flight. [verified on the laptop]

### Godot hub: a fresh hub holds 3.4 GB of working set - [found 2026-10-18, plan 345]
1.36 GB managed, the rest native (textures and meshes of the space centre, the install's detail textures, the driver's share of system memory on an integrated GPU). Not a leak (it is the same after a restart and does not grow with the session beyond 0.3 GB) and not examined further. [verified]

---

This list holds open defects only; missing features and design gaps are plan stubs in `docs/plans/backlog/`. A
plan that fixes an entry deletes it here and names it on the plan's `**Fixes:**` line; the plan's Problem and Outcome
are the record. Entries fixed before 2026-10-09 are in git history
(`git log -S "<title>" -- docs/plans/known-bugs.md`).

## Action groups: no per-wheel braking (plan 375)

A wheel's `BrakeAction` can be taken out of the Brakes group in the editor, but the brake input is vessel-wide (`FlightControls.Brake`), so that wheel still brakes with B and the Brakes button; a brake action put in another group latches the whole brake with that group. The original brakes only the assigned wheels. Owner decision 5 (plan 375) left it at the existing behaviour. Symptom: assigning one wheel pair to Custom 01 and removing them from Brakes still brakes them with B.

## Twin and quad engines: only the first nozzle swings (plan 385)

`PartPoseNodes.Find` looks a gimbal transform up by name with `FindChild`, so for an engine whose model has several nodes of that name (the RAPIER's four chambers, the Twin-boar's and the Mammoth's) only the first nozzle is posed; the others stay at rest and so do their plumes (plan 385's census: 36 of 44 nozzles of the gimbal engines swing, the 8 that do not are the second to fourth nozzles of those three engines). The fix is to pose every node of the name, each with the part-to-node rotation of its own frame (`ModelFrames.TryPartToNode` answers for the first node of a name only).
