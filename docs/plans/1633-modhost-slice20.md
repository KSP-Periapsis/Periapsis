# 1633: modhost native DLL layer, slice 20 (SmokeScreen's own loop and its particles drawn, prefabs, B9PartSwitch, two DLLs whole)

**Status:** done on the experimental branch `experimental-native-modssupport` (never merged to `main`).
**Branch:** `1633-modhost-slice20`, squashed onto `experimental-native-modssupport`.
**ADR:** ADR-020 (branch scope). **Task doc:** `1633-modhost-slice20-task.md`. **Builds on:** plan 1631 ("Not done (next slice)").

## Goal
1. SmokeScreen's own per-frame loop reaches its emitter; recorded particles drawn cheaply in the Godot head.
2. Kerbal Actuators' prop spinner "stops" after its blurred-rotor switch: check it, and show it in the head.
3. A mod window title that does not fit at 6 px is cut with an ellipsis.
4. Census: missing members, largest mods first; at least two more DLLs whole; a ninth mod running from its DLL.

## Provenance (unchanged from 1610)
Mod DLL metadata (`modsigs`, the census), the mods' own config and data files, the engine vendor's public script reference, ModuleManager's published
post-load contract. Values were measured by running the mods' own code from the outside (call counters in the stand-ins, toggling one input at a time).
No original or engine-vendor assembly was opened; no decompiled source was read; no mod's method body was read.

## Design and findings
- **Why SmokeScreen never emitted (goal 1).** A call counter in the particle stand-in showed **0** `Emit`/`GetParticles`/`SetParticles` calls in 3 s of
  burn, and calling the manager's and the effect's `FixedUpdate`/`Update`/`LateUpdate` by hand changed nothing. Inputs tried one at a time: `LateUpdate`
  (not sent before; now sent after `Update` and the frame's coroutines, script reference order) and `Renderer.isVisible` true: no change; a `Rigidbody` on
  the part: **128 Emit, 151 Get/SetParticles** [C]. A flight part now has a rigid body (velocity zero: the world origin moves with the active vessel [H]).
  `LateUpdate` is kept (it is the engine's documented message, and nothing sent it) [P]; `isVisible` stays false.
- **Two more faults the smoke exposed.** All particles sat 48 m from the part: the .mu file root of the small B9 jet pod is at (48, 0, -4), and the layer
  kept it; the root now sits at the part's origin, as the head's model builder does [P]. Particles never moved or died (128 at full power grew to 204 at
  idle): the stand-in system now ages its particles, drops dead ones and moves them by their velocity (plus a force over lifetime) each frame [P]. After:
  107 particles at full power, 3.0 to 42.2 m below the part (an exhaust stream), sizes 0.65 to 1.43 m, alpha 0.00 to 0.06 (SmokeScreen's own values) [C].
- **To the head.** `IExternalModuleProvider.Particles()` returns one `ExternalParticleCloud` per system holding particles (positions in the part's model
  frame, size, colour with life fade), the same list until the next step, at most 512 particles a cloud (newest kept). The provider reads each cloud's two
  transforms once (affine: origin plus three axis images), not per particle. Godot `ModParticleNodes`: one `MultiMesh` per cloud under its part's holder
  (instances made once, the shared puff shader of our own smoke), rewritten only when the list changes (a frame between steps, or with nothing emitting, is
  one reference compare). Only the controlled vessel's clouds are drawn [H].
- **Goal 2: correct behaviour, the head already shows it.** The spinner switched at 1.98 s; from then the blur object `Spinner` shows, all 8 blades hide,
  and `Propeller01` (which carries both) turned 9,312 deg more [C]. The "stop" in slice 19 was the part leaving the craft at 3.94 s (sim vessel 3 parts to 2:
  the turboprop at the bottom of a craft standing on the pad) [C], not the switch. The head's port `PartSpinNodes` draws the blur from our engine's state
  with the DLL layer on: harness `glow` with `PERIAPSIS_MODHOST_NATIVE_MODS=WildBlueIndustries`: `spinRotors` 2, `spinBlurredMax` 2, turned 351 deg, 0 exceptions.
- **Goal 3.** `ExternalGuiLayer.FitTitle`: shrink to 6 px as before, then cut characters and append "…" until it fits; the answer is cached per title and
  width (it was measured every frame).
- **Census (goal 4).** `Stubs/Assembly-CSharp/PartVariants.cs`: `AttachRules`, `SymmetryMethod`, `ConstructionEventType`, `IModuleInfo` (no members [H]: a
  member a mod lacks would stop its class loading), `BaseEventDetails`, `PartVariant`, `ModulePartVariants`, the variant button/selector, `LaunchClamp`,
  `ModuleProceduralFairing` and `FairingPanel`, `CModuleLinkedMesh`, `KSP.UI.Tooltip`, `TooltipController_TitleAndText`, and part members (`attachRules`,
  `symMethod`, `mpb`, `SimulationResources`, `RemoveModule`, `RemoveResource`). Elsewhere: `BaseEventList.Send`, `advancedTweakable`, `BaseField.FieldInfo`,
  `PartModule.OnWillBeCopied`/`OnWasCopied`/`moduleIsEnabled`, `PartModuleList.Remove`, `ConfigNode.ParseQuaternionD`/`WriteQuaternion(QuaternionD)`/
  `ParseMatrix4x4`/`WriteMatrix4x4` (row order [H]), `KSPUtil.ParseQuaternion`, three variant/editor events, `PartUpgradeHandler.Upgrade`/`GetUpgrade` (null)
  /`IsUnlocked` (true) [H], `UrlDir.UrlIdentifier`/`GetDirectory`, `TextureInfo.texture`/`normalMap`; engine: `MaterialPropertyBlock`, `Renderer.SetPropertyBlock`,
  `Material.HasProperty(int)`/`enableInstancing`, `Light.cookie`, `Mesh` list setters and tangents, `Graphics.DrawMeshInstanced` (draws nothing),
  `Transform.TransformVector`, `Component.SendMessage`, `ISerializationCallbackReceiver`.
- **Ninth mod: B9PartSwitch (fuel switch on `B9_Aero_HL_Extension_A`).** Why: the most used part-switching mod, and its DLL was 52 references short. Four
  layer faults stood between it and running, each measured by its own exception:
  - **Prefabs.** With no prefab its switch had 0 subtypes. A part definition now gets a prefab once per world: same DLL modules, loaded while the scene
    reads as the loading screen and with no definition entry yet (with the entry set its load threw), then inactive [P: the original's loader compiles
    prefabs at load]. An instance copies its prefab's serialized fields (`Runtime/SerializedCopy.cs`: the public serialization rules; callbacks around the
    copy) before loading its own nodes [P].
  - **`ModuleManagerPostLoad`.** Its tank types were never loaded ("Fatal exception while loading fields"). The layer calls every public static
    `ModuleManagerPostLoad()` of the mods' types once after the loading addons (our sim applies the patches, so ModuleManager's own step does not run).
  - **`BaseEventList` and `BaseActionList` are lists.** The test host died with an access violation in B9's group setup: it calls `List<BaseEvent>`'s
    enumerator on the event list. Firespitter, Kerbal Actuators and RasterPropMonitor do the same for events or actions (modsigs) [C]. Both now derive from
    `List<T>`. The census cannot see this (the reference is into the core library).
  - **`EditorLogic.RootPart` is static** (B9 binds the static getter) [C]. The census compares names and signatures, not the static flag.
  - `AssetBase.GetPrefab<T>` gives an inactive object carrying a `T` for a component type [H].

## Outcome (2026-11-13)
- **Census, 27 of 27 corpus DLLs load.** Game refs 9,385 to **9,483 of 10,397**; types 3,307 to **3,316 of 3,348**; methods 19,812 of 21,172 to
  **20,070 of 21,306** (more types load, so more methods are compiled); distinct missing 1,012 to **914**. Whole now: **B9PartSwitch 534 of 534** refs
  (200/200 types, 1,226/1,226 methods), **Restock 320 of 320** (34/34, 168/169).
- **Goal 1.** `SmokeScreenEffectsTests`: 107 particles recorded by the mod's own loop in 3 s; one cloud for the head, 107 particles, 3.0 to 42.2 m from the
  part [C]. Harness `glow` (`fx.craft`: pod, tank, small B9 jet pod; `PERIAPSIS_MODHOST_NATIVE_MODS=B9AnimationModules,SmokeScreen`, `PERIAPSIS_FRAME_PROF=1`):
  1 cloud, up to **307** particles drawn, 0 exceptions; `mod-particles` **0.079 ms a frame** mean (worst 0.52 ms) over the run, after reading the
  transforms once a cloud (0.486 ms before that change). Negative control without SmokeScreen: 0 particles. Picture `glow-full.png`: SmokeScreen's smoke is
  faint (its alpha is at most 0.06) and hard to tell from our own exhaust trail at that view [C by eye]. The run's own glow checks fail (the scenario's
  glow expectations are for stock engines); not caused here.
- **Goal 2.** See Design: the blur shows and spins [C]; head harness `spinBlurredMax` 2.
- **Goal 3.** Harness `science -science-script scansat`: 8 of 8 checks, 0 exceptions; the tool strip's title reads "SCAN_Tool…" (`science-scansat-flight.png`) [C by eye].
- **Goal 4.** `B9PartSwitchFromDllTests`: 4 subtypes loaded, start `Structural`, `SwitchSubtype("MonoPropellant")` switches and the part holds
  MonoPropellant; **0 exceptions out of the mod's code**. It logs two errors itself: its tooltip prefab cannot be built from the layer's empty prefab [H],
  and three tank types are defined twice in the corpus (B9PartSwitch's and Mk2 Expansion's files) [C].
- **Tests.** Modhost with the corpus **91 of 91** (90 of 91 in the full run; the one failure was the expected call order, which the prefab adds two wakes and
  two loads to; fixed and rerun). Quick tier (`Tier!=Install&Tier!=Slow`): ModHost **35 of 35**, Data **1,329 of 1,329**, Sim **6,067 of 6,068** (1 skipped).
  Owner direction during the slice: mod-support performance is not to be measured or tuned yet; the ms figures above were taken before it arrived. Builds `--no-incremental`: 0 warnings, 0 errors (sln and Godot).

## Guesses left in
- Values marked [H] above: rigid body velocity, which vessel's clouds are drawn, the matrix text order, the empty `IModuleInfo`, upgrade answers,
  `GetPrefab<T>`, which enum values the variant types take.

## Not done (next slice)
- B9PartSwitch's tooltip prefab (needs a structure the game's UI prefab has); B9 in the editor (no variant switching reaches the layer).
- Census: 914 distinct members missing (Contract Configurator, RasterPropMonitor, SystemHeat, Firespitter the largest; Firespitter needs a new
  `UnityEngine.VehiclesModule` stand-in for its wheels).
- The census should flag static/instance mismatches and core-library calls made on a stand-in type that is not that type (both found by hand here).
- Mod particles in world space do not trail behind a moving craft (the world origin moves with it) [H].
