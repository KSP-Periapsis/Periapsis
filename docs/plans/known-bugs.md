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

### Harness `tour`: the hub after the tour holds 121 % of the fresh hub's 3D nodes and costs more per frame - [found 2026-10-20, plan 431, verified on a plain `origin/main` base]
`-harness tour` fails its two closing checks: the hub after the tour (step 6) has 2,239 3D nodes against 1,850 in the fresh hub (121 %, held to 110 %) and a median frame of 16.7 to 21.2 ms against 10.8 to 11.3 ms (147 to 197 %, held to 110 %; GPU time is the same, 10.9 against 9.8 ms, the CPU render time 6.5 against 3.0 ms). The extra nodes are under the HUD layer (about 344 3D nodes: 11 in the fresh hub, 355 after the first flight; most likely the crew portrait figures of plans 362 to 367 that the flight's Crew panel builds and keeps) and the map (3 to 47). They stay once the craft is gone. Plan 345's check predates the portrait tiles, so part of this is a stale limit, but the frame cost is not explained: free the flight screens' 3D content when the hub comes back (or stop what draws it) and recheck. Every other scenario that can run here passes; this is the one left failing. [verified]

### Harness: a segfault at exit remains in `report` (and in any run that quits while a worker is still busy) - [found 2026-10-20, plan 431]
Plan 431 traced one cause: `ReliefLibrary`'s bake thread makes Godot `Image`s and was still baking the later bodies when the engine tore down (the managed stack in the log ended in `Image.CreateFromData` under `ReliefLibrary.MakeSlope`); `BodyNodes.Shutdown`, called from `Boot._ExitTree`, now joins it. `vessels`, `map`, `quicksave` and the rest exit 0 since. `-harness report` (crash, revert to pad: the vessel is rebuilt and the crew warm-up runs) still exits 139 after printing its result, with no managed stack in the log; the other background tasks (`CrewFigureLibrary.Prefetch`, `FlightSound` preload, `MusicPlayer`, `MenuScene`, `EditorInterior`) touch no engine object by their comments and were not changed. A native debugger run is the next step. [verified]

### Five bodies turn with an assumed day: owner measurement needed - [blocked, plan 347]

Every body now turns with the rotation period stored in its `CelestialBody` object (`docs/15` section 11). Four bodies (ids 6, 9, 13, 14) store a 100 s placeholder, not a period: `StockBodyConfigGenerator.ResolveRotationPeriod` turns them once per orbit about their parent (`[H]`, a guess that they are locked to their orbits). Id 12 stores the home body's 21,600 s, probably a copied default, and uses it. **Owner measurement needed: one sidereal day for ids 6, 9, 12, 13, 14** (an observation record in `docs/observations/`); add a `RotationPeriods` row with the record as its `Source` and the row wins. [blocked]

### Most engine sounds are silent: embedded Vorbis clips cannot be decoded - [found 2026-10-16, plan 315]
The Vorbis banks in the player files have no setup headers (`docs/08` section 2.2.7), so engage, disengage, flameout, jet, ion and vent clips (130 of 193 engine voices in the census) play nothing; only PCM16 and loose WAVE clips sound, with two stand-ins for the heavy engines' loop. The Unity head's sound player has not been run in the Editor. Backlog `sound-part-b`. [verified]

### Godot editor thrust-centre marker sits at engine part origins, not nozzle transforms - [found 2026-10-16, plan 309]
Unity's flight CoT marker sits at each engine's thrust-vector transform; the shared `CraftAssembly.ThrustCentre` (and so the Godot editor marker) uses part origins, the sim's own thrust anchor, so the marker can sit a little off the nozzle. Flight physics apply thrust from the same part origins. [verified]

### Runway launch at facility tier 1 or 2 stands off the strip - [found 2026-10-16, plan 310; fixed in code and measured in the Godot hub 2026-10-20, plan 417]
Sim runway launch used the tier 3 strip (`DemoFreePlaySession.StockRunway*` constants); a tier 1 or 2 game has a different runway (End09 at x = -1153 and -1185 against -1303; End27 at 981 and 1006 against 1125). Plan 417: the head gives the session the pad's and runway's markers at the levels the buildings stand at (`RunwaySiteMarkers`), `RunwayStripRules` turns them into the strip through the site frame, and `TrySpawnCraftAtSite` and the bootstrap use it below level 3 (at level 3 the measured constants are kept, so that game launches exactly as before). Harness `facilities`: a runway launch with every building at level 1 starts at the level-1 threshold (x = -1153) on its line. Unity is frozen and still uses the constants. [verified]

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

### (Unity, frozen) Unity map: patch start and Sun-focus camera distance not measured in the Editor — [plan 298]

The Unity patch-centre and focus-clamp changes are compiled but were not run in Unity (MCP was down): patch start versus vessel line end, and the camera distance after focusing the Sun, are unmeasured. The Unity ghost (manoeuvre) patch still draws about the captured body positions.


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

### Godot hub: the space centre's buildings keep the CPU at about 16 ms a frame - [found 2026-10-18, plan 345]
With the GPU out of the way (Low preset, 1920x1200, no other process) the hub still takes 16.7 ms: 442 draw calls, 300 of them the facilities' meshes, none batched or instanced, drawn again in the shadow pass; the tracking station (7 calls) takes 2.6 ms. Batching or merging the static facility meshes per material is the lever. [verified]

### Godot editor: the protective rocket nose cones have no catalogue picture and draw nothing - [found 2026-10-19, plan 353; diagnosed plan 397]
`rocketNoseCone_v2`, `rocketNoseCone_v3` and `rocketNoseConeSize3` carry two `MODEL` blocks (the orange foam cone and the white cover) and a `ModulePartVariants` whose base variant shows only the cover's `nose`/`collider` objects and hides the foam cone's. `PartModelPathResolver.ModelReference` returns the **first** `MODEL` only (`Squad/Parts/Aero/cones/Assets/orangeNoseCone`), so under the base variant every object that model has is hidden and the part has no visible mesh: the preview finds none and the placed part is invisible (the same in the editor and in flight). The fix is to load every `MODEL` of a part and compose them under one root (model paths, per-model `position`/`scale`/`rotation`, the variant's object lists across all of them); the three cones and the three fairings (`fairingSize1..3`, whose second `MODEL` is the catalogue icon, already hidden by `FairingShellNodes.HideIcon`) are the only stock parts with two. Not done in plan 397: it touches the resolver, the texture map, the extractors, the drag cube and the flight builder. Plan 431 tried the cheap rule "a part with `ModulePartVariants` and several `MODEL` blocks uses the last one": it draws the three cones' base variants, but it breaks the Making History parts that also have several `MODEL` blocks and variants (`Tube1`..`Tube4`, `EnginePlate1p5`..`EnginePlate5`, `LiquidEngineKE-1` and more, whose first `MODEL` is the right one), so it was reverted; the model has to be chosen from which model holds the base variant's `GAMEOBJECTS`. The `editor-catalogue` scenario leaves the three out by name until this is fixed. [verified]

### Large craft: what is left after plan 401 (the 600-part benchmark craft, laptop, Low: pad 17 ms, launch 20 ms) - [found 2026-10-20, plan 391; narrowed by plan 401]
The first stage press of a flight is still 60 to 75 ms of our own work (the later ones are under 50): ten to fifteen things of 2 to 10 ms each (the split, the drag occlusion of each new piece, the node layout, a HUD refresh, about 100 methods the JIT warm-up does not reach, a collection), none of them the one to take; a run of the same press in a throw-away session at load would warm them, at the cost of a second session's worth of loading. Per-part nodes: 8,900 tree nodes for 600 parts; the parts that gimbal, deploy, open a chute, light, glow, link or burn (about 60 % of the benchmark craft) keep their trees because the code that animates them holds nodes of them, so merging meshes means rewriting those captures. The first build of the 600 parts is 1.4 to 1.9 s (the 44 part templates 0.55 s, the plumes of 142 engines 0.25 s: a plume measure per part definition would need a key that includes the variant and the shroud state). The owner's desktop (5800X3D, 9070 XT, High) has not been measured after plans 391 and 401. [verified on the laptop]

### Godot hub: a fresh hub holds 3.4 GB of working set - [found 2026-10-18, plan 345]
1.36 GB managed, the rest native (textures and meshes of the space centre, the install's detail textures, the driver's share of system memory on an integrated GPU). Not a leak (it is the same after a restart and does not grow with the session beyond 0.3 GB) and not examined further. [verified]

### Godot harness `science` pad script: the Keep step fails - [found 2026-10-20, plan 429]
`-harness science -science-script pad` at 1600x900 reports `science: Keep closes the dialog and the pod keeps the data FAILED: open False, held ` (the dialog is closed as asked, but the pod's data is not found in its holder afterwards; the rest of the script runs). It fails the same way on a clean `origin/main` (bed1d469), so it is not from plan 429's transmission change. Not diagnosed: start from `ScienceCheck` step "keep" and `DemoFreePlaySession.ScienceStateOf` for the pod after the dialog's Keep button.

---

This list holds open defects only; missing features and design gaps are plan stubs in `docs/plans/backlog/`. A
plan that fixes an entry deletes it here and names it on the plan's `**Fixes:**` line; the plan's Problem and Outcome
are the record. Entries fixed before 2026-10-09 are in git history
(`git log -S "<title>" -- docs/plans/known-bugs.md`).
