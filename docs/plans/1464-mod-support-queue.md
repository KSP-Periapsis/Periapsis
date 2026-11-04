# Plan 1464: mod support queue (hover assist, rotor spinner, intake door, resource display)

**Branch:** `1464-mod-support-queue`. **Task doc:** `1464-mod-support-queue-task.md`. **Builds on:** plans 1395 (module registry), 1403 (state drivers), 1447 and 1452 (look constraints, per-nozzle glow), 1400 to 1402 (SCANsat). **Stub:** `backlog/mod-support-queue.md`.
**Provenance:** **[P]**. Keys from the shipped configs of the modded test copy; rules from the mods' published source read as text (owner permission of 2026-11-02, no binary opened):
`WBIHoverController` and `WBIPropSpinner` from https://github.com/Angel-125/KerbalActuators (`KerbalActuators/Controllers/WBIHoverController.cs`, `WBIPropSpinner.cs`), `AnimatedIntake` from
https://github.com/ChrisAdderley/AnimatedIntakes (`AnimatedIntake.cs`), `SCANresourceDisplay` from https://github.com/S-C-A-N/SCANsat (`SCAN_PartModules/SCANresourceDisplay.cs`, `SCAN_UI/UI_Framework/SCANuiUtil.cs`).

## 1. What was chosen, ranked by gameplay impact

| Module | Parts | Decision |
|---|---|---|
| `WBIHoverController` | 5 (lift fans, VTOL) | **Built.** The only one that changes how a craft flies. |
| `WBIPropSpinner` | 5 | **Built.** Visible on every lift fan and propeller; a head node, cosmetic. |
| `SCANresourceDisplay` | 5 | **Built.** A readout the player reads from orbit and on the ground. |
| `AnimatedIntake` | 1 | **Accepted, nothing to follow**: the clip plays when the intake is switched off; this project's intakes have no off switch, so the door stays open. |
| `ModuleMultiJettison` | 8 | Not built: cosmetic (20 kg of aeroshell panels) and needs a generic debris spawn. |
| WBI sample arm and crane (`WBIServoManager` and four controllers) | 2 | Not built: the mod's own servo plugin for two demo parts. |
| legacy NF Electrical reactors | 10 | Not built: hidden in the original (`category = none`). |

## 2. Design

**Registry additions** (`data/Parts/Modules/AeronauticsModules.cs`): four `ModuleBehaviourDefinition`s. Three contract additions: `Create(module, part)` (a module that reads a sibling module of its part),
`PropSpins(module)` with `ModuleBehaviourRegistry.PropSpinsOf(part)` (`PropSpinSpec`, `data/Parts/PartGlowData.cs`), and runtime values: `IModuleBehaviour.InvokeRuntime` / `IModuleStepContext.RuntimeValue`, numbers
the session keeps per part, module and key while the game runs (not saved).

**Hover** (`sim/Presentation/DemoFreePlaySession.Hover.cs`, `StampEngineSpool`). The published rule: while hover is on, every physics step the part's engine runs at full thrust when `vessel.verticalSpeed` is below the target and at zero
otherwise; the engine ignores the main throttle. In the session: the switch is a module flag (saved with the vessel), the target a runtime value (the original does not save it either; turning hover on resets it to 0). `HoverTargetsOf` lists the holding parts;
`StampEngineSpool` gives each such engine the throttle `HoverControllerDefinition.Throttle(climb, target)` instead of the vessel throttle and no longer skips an engine without spool keys; the engine's own acceleration and deceleration rates smooth the on and off into an average, as in the original.
Three places that read the main throttle as "the craft is under thrust" also ask `HoverEngineActive()`: the powered step at zero throttle (as for a throttle-locked booster), the stand-still hold of a landed craft and the pad-deck lift-off branch. Without the last two a hovering craft on the pad was pinned to the ground (found by the end-to-end test: thrust 60 kN applied, climb rate 0).
Part window actions: toggle, vertical speed + and -, kill (only while on); the step is `verticalSpeedIncrements`.

**Rotors** (`PartSpinNodes`, `PropSpinRules`). The session writes two scalars for each part with a rotor (`ModuleScalarIds.EngineRunning`, `EngineThrust`: the engine activated and not held; the engine's output while it burns). The head's node under the part model reads them each frame and runs the published rule
(`PropSpinRules.Next`, pure and tested): spool toward 1 while running with `rotorSpoolTime`, the rotor turns `rotorRPM * 60` degrees a second times the spool (the source's factor, not real RPM), at a thrust share of `minThrustRotorBlur` percent the blades hide, the blurred transform shows, the rotor turns `blurredRotorFactor` times faster and the disc at `blurredRotorRPM`. The turn is done in the model's authored axes and carried back through the import frame (`GodotFrames.ModelBasis`), as `PartLookNodes` does. A part with rotors is not flattened (`FlattenTemplate`).

**Resource display** (`ScanResourceDisplayDefinition`). One row per module node, `<Resource> [Surface]`: "Too high" above the part's own `ModuleResourceScanner` limit for that resource (else the `SCANsat` module's `max_alt`, else 0) unless landed; "No data" where the high- and low-resolution resource scans do not cover the spot; the abundance with two decimals (`P2`) where the high-resolution scan covers it; a five-point band ("10-15%", "0%" for none) where only the low one does.
`ScanReadout` gained `Landed`, `CoveredHere` and `AbundanceHere`; the session gives the display a readout landed too (the other scanners get none landed).

## 3. Gaps `[H]`

- Hover acts on the part the player clicked; the original also drives the symmetry counterparts from a part window click. A thruster group that mixes a hovering engine with an ordinary one gives both the group's throttle. `updateThrottle` (the main throttle follows) is not read (no shipped part sets it). The original hides the entries when `guiVisible = false` (all shipped parts); here they are listed, there is no other control.
- Rotors: no reverse-thrust toggle or tilt clip, no slow turn to a neutral angle after a stop, mirrored blade variants (`mirrorBladesName`) not read.
- Intake door: no intake switch exists, so no clip plays; `LoopAnimationName` not read (no part sets it).
- Resource display: the mod's settings (hide zero resources, biome lock, the stock scanner's disable switch) are not read.

## 4. Outcome

- **Census** (modded copy `ksp-nf`, install-tier test `AeronauticsModuleTests`): parts with an unsupported module **20 of 928** (33 before), module names **11** (15 before); left: `FissionGenerator`, `FissionReactor`, `ModuleCoreHeatNoCatchup`, `ModuleUpdateOverride`, `RadioactiveStorageContainer` (the hidden legacy reactors), `ModuleMultiJettison`, `WBILightController`, `WBIMagnetController`, `WBIRotationController`, `WBIServoManager`, `WBITranslationController`. Parts with a spinner 5, a resource display 5, a hover controller 5.
- **Hover end to end** (a pod and a 60 kN fan on the pad, main throttle 0, target +4 m/s): the climb rate over the last 5 s of a 15 s run: mean 3.97, min 3.51, max 4.44; without hover and throttle the craft stays down; kill sets the target to 0 and switching hover off drops the engine (climb below -1 m/s after 2 s).
- **Rotors** (harness `glow`, `PERIAPSIS_GLOW_SECONDS=12`, `PERIAPSIS_QUALITY=0`, `--max-fps 30 --audio-driver Dummy`, temp saves and settings, modded copy, a pod and `nfa-liftfan-25-1`): 2 rotors built, none moved before the stage (`spinMovedAtRest` false), both turned after it and both showed the blurred disc.
- Tests and build: see the task doc.
