# 1690: SmokeScreen particles from a stack-fed engine in the native modhost

Branch `1690-modhost-smokescreen` from `origin/experimental-native-modssupport` (ADR-020, experimental branch only), squashed onto it.
Task doc: `1690-modhost-smokescreen-task.md`. Follows plan 1687 and 1688, whose Not done item was "SmokeScreen particles: still none" (the
engine got no thrust on the test craft). Touches neither autopilot code nor `NativeModuleProvider`'s autopilot path.

## Goal
A stock-style, stack-fed engine with SmokeScreen effects burns in flight, and SmokeScreen's particles are drawn in the head. Fix the feed in the
test craft, and anything in the host that stops the particles.

## Sources
The mod's own published configs (`B9_Aerospace/Parts/Engine_VS1/Engine_VS1.cfg`: LiquidFuel and Oxidizer propellants, the `running` group's
SmokeScreen shuriken models, the `FSVTOLrotator` module that makes the part a DLL part), the stock tank's config (`fuelTank`, LiquidFuel and
Oxidizer), the probe core's stack nodes. No decompiled source.

## Findings
- **Feed path [C for the sweep craft, by plan 1688's measurement; P for the rule].** The sweep surface-mounted every part on a 5 m ring around the
  probe core. Propellant moves along stack and fuel-line links only, so the VS1 never received the fuselage's fuel: 0 kN, 0 particles at full throttle.
  Stock behaviour is the same: a surface mount takes no fuel from another part.
- **The host is not the cause [C].** A stack-fed VS1 (a stock `fuelTank` stacked under the probe core, the VS1 stacked under the tank) lights on the
  stage press, thrusts (`IsThrusting` true, output 0.871 at full throttle), and SmokeScreen's clouds reach the provider: 2 clouds, 218 particles after
  3 s (`SmokeScreenEffectsTests.Stack_fed_vs1_engine_burns_and_its_plume_reaches_the_head`, 0 exceptions). The head draws the provider's clouds as
  before (plan 1633: `ModParticleNodes`); its gate (the cloud's part is a primary part with an instance id) is the same one the jet pod uses.
- **A part is a stand-in only with a DLL module [C].** The VS1 has no `B9` or SmokeScreen module of its own; its DLL module is Firespitter's
  `FSVTOLrotator`. The test needed the Firespitter folder loaded: without it the craft's world has no parts and nothing runs. The sweep already
  loads Firespitter (`PERIAPSIS_MODHOST_NATIVE_MODS` in plan 1687).

## Design
- `godot/Scripts/Harness/Editor/EditorCheck.ModParts.cs`: `PartSweepStackFed` (`B9_Engine_VS1`). A stack-fed part is not put on the ring: a stock
  `fuelTank` is attached to the probe core's `node_stack_bottom`, and the engine to that tank's `node_stack_bottom` (`EditorAssemblyDraft.Attach`, the
  node-mated call that computes the pose). The rest of the sweep is unchanged, so the throttle-up step and its `partsweep-throttle.png` now have fuel.
- `modhost/Tests/SmokeScreenEffectsTests.cs`: `Stack_fed_vs1_engine_burns_and_its_plume_reaches_the_head` (Install tier, `[ModCorpusFact]`): the
  craft above on the pad, throttle and a stage press, 3 s, asserts the engine lights, thrusts, is at power, and its particles reach the provider with
  no exception.

## Outcome (2026-11-15)
Test passes (see the task doc for the numbers). The sweep change compiles with the godot project (see the task doc for the warnings count).

## Not done
- **The harness screenshot of the particles in the head is not taken.** This machine has no double-precision Godot editor (`GODOT_BIN` is unset,
  no engine build is on disk), and building one needs SCons, a C++ toolchain (no MSVC found) and an llvm-mingw download, which this agent may not
  run without the owner's go-ahead. The owner's run is `-harness editor-part-mods -mods-part-sweep 1` with the plan's environment (see the task
  doc); its `partsweep-throttle.png` and `particlesThrottled` are the evidence still to read.
- The sweep itself was not rerun, so the number of particles in the sweep's throttle step is not measured here.
- Surface-mounted-engine control: the 0 kN result of plan 1688 is taken as the control; no new test was added for it.
