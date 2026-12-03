# 1630: modhost native DLL layer, slice 18 (hub and editor terrain, B9's response measured, window placement rule, particle stand-in, SmokeScreen binds whole, Deployable Engines)

**Status:** done on the experimental branch `experimental-native-modssupport` (never merged to `main`).
**Branch:** `1630-modhost-slice18`, squashed onto `experimental-native-modssupport`.
**ADR:** ADR-020 (branch scope). **Task doc:** `1630-modhost-slice18-task.md`. **Builds on:** plan 1629 ("Not done (next slice)").

## Goal
1. The hub and editor give the provider our terrain; SCANsat's big map in the space centre paints it (harness picture).
2. Why B9 Animation Modules' heat animation reaches only 0.008 in 3 s: measure, fix if ours.
3. SCANsat's tool strip clipped at the right screen edge: a general placement rule for windows a mod places by its saved position.
4. Census: `AssetBase`, the list-returning `Part.FindModelComponents`, `PartResourceList.dict`, a particle-system stand-in, then further down the list.
5. ModuleManager's test stops piling up temp folders.
6. A seventh mod with a DLL, run with 0 exceptions in its natural scene.

The binary formatter stays off and the GameDatabase root stays GameData (both owner decisions still open).

## Provenance (unchanged from 1610)
Mod DLL metadata (`modsigs`, the census), the mods' own config and data files, and the engine vendor's public script reference. B9's response law was measured
by calling the module's own public methods (`HandleResponseSpeed`) with chosen inputs, not by reading its code. SCANsat's map fill is called by name
(`SCANUtil.getData`, `SCANdata.fillMap`, its metadata). No original or engine-vendor assembly was opened; no decompiled source was read.

## Design
- **Hub and editor terrain (goal 1).** `DemoFreePlaySession.SupplyExternalTerrain` is public; `Boot.SupplyModSceneBodies` calls it after the bodies and the
  air, so the stand-in home body gets its `PQS` before the hub or editor scene starts.
- **B9's heat animation (goal 2): not a bug of ours.** The module's response step, measured at tick lengths 0.01/0.02/0.04 s and `responseSpeed`
  0.0001 to 1, is exactly `responseSpeed x 25 x tick` (a lerp towards the throttle setting each Update) [C: 15 of 15 probes]. The jet pod's own config sets
  `responseSpeed = 0.0001`, so the state after N updates is `1 - (1 - 0.00005)^N`: 0.00752 after 151 updates, measured 0.0075218 [C]. The engine's
  `engineAccelerationSpeed` (0.35) does not enter: the module reads `throttleSetting`, which the stand-in gives as the requested throttle [H]. The original
  runs `Update` once per rendered frame with the fixed tick as its step, so at 60 frames a second its glow moves about 1.2x as fast as ours (one update
  per 50 Hz physics tick) [H]. The test now asserts the law and the configured result.
- **Placement rule (goal 3).** `ExternalGuiLayer.KeptOnScreen` keeps a window's whole drawn extent (frame, its 1 px border, any element past the frame)
  4 px in from every edge and left of the tool rail when the rail is shown. Before, the strip's frame ended on the last pixel column (its right border off
  screen) and sat over the rail. The rule is the layer's, for every mod window, not SCANsat's.
- **Census (goal 4).** `AssetBase.GetPrefab<T>`/`GetPrefab` (null: no stock prefabs [H]); `Part.FindModelComponents<T>()` returns `List<T>` (no corpus DLL
  references the array form on a part; the internal model and prop keep arrays); `PartResourceList.dict` is the list's store (B9 adds to it, Firespitter
  replaces it), `Remove(PartResource)`. New stand-in assembly `UnityEngine.ParticleSystemModule`: `ParticleSystem` (main, emission, colour and force over
  lifetime modules as views of the system, `Emit`, `GetParticles`, `SetParticles`, `Clear`, `particleCount`), `ParticleSystemRenderer`,
  `ParticleSystemSimulationSpace`: particles are recorded, not simulated or drawn [H]. `Stubs/Assembly-CSharp/Effects.cs`: `EffectBehaviour`,
  `EffectDefinition`, `FXCurve` (one number a constant, "time value [in out]" lines the keys [P]), `KSPParticleEmitter` (+ `EmissionShape`, numbers [H]),
  `FloatingOrigin` particle registration, `VectorExtensions.IsZero`, `CelestialBody.gMagnitudeAtCenter` (= mu [P]), `FlightGlobals.getAtmDensity`/
  `getStaticPressure`/`getExternalTemperature` (no latitude or sun term [H]). Core: `Color.RGBToHSV`/`HSVToRGB`, `GameObject.CreatePrimitive` (no mesh [H]),
  `PrimitiveType`, `Random.insideUnitSphere`, `Transform.TransformDirection(x, y, z)`, `Transform.Translate(Vector3, Space)`, `Vector3.Magnitude`, `Vector3d.one`.
  Nothing of ours raises a part's effect events, so SmokeScreen's effects load but do not run [H].
- **ModuleManager's folder (goal 5).** One fixed folder `%TEMP%/periapsis-modhost-mm`, emptied at the start when nothing holds it, overwritten in place
  otherwise.
- **Seventh mod (goal 6): Deployable Engines.** Why: it bound whole already (89 of 89 references, 18 of 18 methods), it is small, and its
  `ModuleDeployableEngine` sits on corpus parts (Near Future Aeronautics' lift fans) whose natural scene is a flight.

## Outcome (2026-11-13)
- **Census, 27 of 27 corpus DLLs load.** Game-side references present 9,219 to **9,341 of 10,397**; types 3,304 to **3,307 of 3,348**; methods 19,721 of 21,125
  to **19,792 of 21,172** (the denominator grew with the types that now load); distinct missing members 1,175 to **1,056**. `UnityEngine.ParticleSystemModule`
  **51 of 51**; `SmokeScreen.dll` **424 of 424** references, 35 of 35 types, 178 of 178 methods.
- **Goal 1.** Harness `editor-part-mods -mods-scene-toolbar` (DynamicBatteryStorage and SCANsat): passed, 0 failures; after SCANsat's own altimetry fill the space
  centre's big map has 1,554 colours (3 before: the unscanned grey) and its pixels, read as positions on SCANsat's own legend, rank against our terrain height
  with Spearman **0.973** over 9,600 sampled pixels (raw brightness 0.776, the palette is not monotonic in brightness) [C]. `hub-scansat-window.png`. Log: only
  the binary formatter's 7 lines.
- **Goal 2.** See Design; `B9AnimationFromDllTests` passes with the law asserted at 6 probes and the 3 s result within 1 % of it [C].
- **Goal 3.** Harness `science -science-script scansat`: passed; `science-scansat-flight.png` shows the strip whole, border included, left of the rail [C, by eye].
- **Goal 5.** The 13 `periapsis-1629-mm-*` folders were not removed: the repo's shell guard refuses a recursive delete outside `C:\tmp\<name>`. They hold
  0.1 MB each and nothing locks them now; the owner can delete them. (The temp folder also holds about 1.34 million other `periapsis-*` folders from
  test runs across the repo; not this slice's to clean.)
- **Goal 6.** `DeployableEnginesFromDllTests`: the fan's shroud (`ShroudOpen`) stays shut for 2 s after staging, opens at speed 1 to 1.000 by 5 s, and the module
  lights the engine once the clip passes 0.55 (lit at 4 s), **0** exceptions [C]. Why the 2 s before the clip starts is not measured [H].
- Modhost tests with the corpus **82 of 82**. Quick tier: see the task doc. Builds `--no-incremental`: 0 warnings (sln and Godot).

## Guesses left in
- Every value-only stand-in marked [H] above; the particle system records and never simulates; `throttleSetting` as the requested throttle.

## Not done (next slice)
- Part effect events (EFFECTS nodes driving `EffectBehaviour`), so SmokeScreen's plumes run; drawing particles in the head.
- The coverage save (binary formatter) and ModuleManager's database root: owner decisions.
- Census: 1,056 distinct members still missing, each referenced by 1 or 2 DLLs.
