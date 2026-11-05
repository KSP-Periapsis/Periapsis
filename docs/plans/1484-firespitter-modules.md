# Plan 1484: Firespitter module support (engine, propeller, alternator, wheel) and the wheel collider chunk

**Branch:** `1484-firespitter-modules`. **Task doc:** `1484-firespitter-modules-task.md`. **Builds on:** plans 1395 (module registry), 1464 (rotor spinner), 1472 (modded part visuals), 1477 (mod compatibility page).
**Provenance:** **[P]**. Keys from the shipped configs of the modded test copy (`KSP-modtest`, installed with CKAN); rules from the mod's published source read as text, https://github.com/snjo/Firespitter
(`Firespitter/engine/FS engine modules/FSengine.cs`, `engine/FSplanePropellerSpinner.cs`, `engine/FSalternator.cs`, `wheel/FSwheel.cs`, `wheel/FSwheelAlignment.cs`, `wheel/WheelList.cs`, `wheel/WheelClass.cs`); no binary was
opened and no decompiled code read. The wheel collider chunk layout is read from the model files and checked against Unity's own defaults (section 2.2).

## 1. Goal

Owner (2026-11-05): Firespitter is a top-ten non-visual mod, support its modules fully; "the Biplane Engine doesn't act like an engine, it is not stageable and not activateable"; "the biplane landing gear's wheel is turned wrong relative to its hub".
Before: all 38 Firespitter module names were inert (docs/43 said "left out by decision"). Order of work: the engine, the wheel, then the other modules by the number of parts that use them, as far as the budget of the task went.

## 2. Findings

### 2.1 The engine

`FSengine` is its own engine, not a stock one: a force along a thrust transform of `maxThrust * throttle * throttleThrust(throttle) * RPM/maxRPM * atmosphericThrust(density) * velocityLimit(speed)`; the rotor speed RPM is the module's own state, rising by
`powerProduction` a second while the engine is ignited and fed (so the biplane engine winds up in 15 s by itself) and falling by `engineBrake + throttle * powerDrain` otherwise; fuel is taken at `fuelConsumption(thrust share) * maxThrust * ratio` units a second per `resources` row.
Mapped to a stock `ModuleEngines` (the registry's `StockEquivalents`, as plan 1395 did for the curved solar panel), so staging, activation, the part window, fuel, intake air, flame-out, effects and saves are the stock systems' and none was touched. The mapping:

| Firespitter | Stock node |
|---|---|
| `maxThrust`, `thrustTransformName` | `maxThrust`, `thrustVectorTransformName` |
| `resources` rows | `PROPELLANT` rows (the mass fuel first, `IntakeAir` flagged `ignoreForIsp` as on the stock jets) |
| fuel rate at full thrust `fuelConsumption(1) * ratio` | the Isp that gives it: `1 / (rate * ratio * density * g0)` (12,361 s on the biplane engine: the stock jets are 12,000) |
| `velocityLimit` (m/s) | `velCurve` (Mach: keys over 340) |
| `atmosphericThrust` (kg/m3) | `atmCurve` (density ratio: keys over 1.225) |
| `powerProduction`, `engineBrake`, `powerDrain` over `maxRPM` | three `periapsisFs*` rates, read into `StockEngineSpec.Rpm` (`RpmSpoolSpec`) |
| `throttleThrust` | `periapsisFsThrottleCurve` node |

The rotor model is in `DemoFreePlaySession.StampEngineSpool` (a branch for an engine with `Rpm`): the rotor share is kept per part (`_engineRpm`), the engine's output fraction (`_engineSpool`, what the part window, the alternator and the hover assist read) is
`FsRpm.ThrustShare(rpm, throttle, curve) * limit`, the fuel follows the throttle alone. `HasLockedEngineActive` includes a rotor engine so the powered path runs at zero throttle (the rotor winds up on the pad). A fresh launch's first activation starts cold; a resume under throttle starts wound up.
`FSalternator` is the stock `ModuleAlternator` at `chargeRate * 50` a second (the module asks for `chargeRate` every fixed update, 50 a second at the original's step), driven by the rotor share (`EngineThrustFractions`).
`FSplanePropellerSpinner` is a `PropSpinSpec` with `Firespitter = true`: the rotor transform turns about its Z at `rotationSpeed` (the engine's `maxRPM` for a `FSengine`) times the engine's rotor share (`@engineRpm`, a new module scalar; a part with another engine spools toward running over `spinUpTime`),
the blur copies (or the disc) show above `rotorDiscFadeInStart` of full RPM (`PropSpinRules.NextFirespitter`, pure and tested); the head (`PartSpinNodes`) shows every transform of the blur name.

### 2.2 The wheel: a reader fault, not a Firespitter fault

The model reader took the wheel collider chunk (tag 29) for 84 bytes. It is 80: the four bytes after it are the object's own close marker (tag 1), exactly as plan 403 found for the camera chunk. Hand-checked on the biplane gear, then counted: in **24 of 24** collider chunks of the 2,509 files of the
modded copy the 84-byte span ended in the word 1, and the payload read as 19 floats fits (mass 0.1, radius 0.55, suspension distance 0.055, centre 0, then two friction curves that are Unity's own defaults, 1, 20000, 2, 10000, 1). With the close marker swallowed the object kept no end, so the objects after the collider (its siblings) were read as
its children: **6 models were mis-nested** (stock GearSmall, GearLarge, GearFree, one rover wheel; a landing leg of one pack; the Firespitter biplane gear). That is what plan 236's "the whole visible model hangs under the wheel collider" was (it answered with the `WheelColliderPose` hack, which is now a no-op and says so),
and it is the owner's report: the biplane gear's `Wheel` mesh is a sibling of `wheelCollider` under the hub `Rim`, but was drawn as the collider's child, so the collider's half turn about (1, 0, 1) turned the tyre 90 degrees away from the hub (the hub's axle is its local Z, so is the tyre's: coaxial once the tree is right).
Fixed in `MuReader`, `MuMeshExtractor`, `MuTextureTable` (80 bytes) and `docs/02` section 8.8 (the table row, with the correction and the count). The stock gear models draw as before (`SmallGearBay` photographed: flush in its bay, strut and wheel).

The wheel module maps to the stock wheel modules (`FsWheelDefinition`): `ModuleWheelBase` (free, or motorised with a torque curve from `motorTorque` at rest to 0 at `maxSpeed`), `ModuleWheelSuspension`, `ModuleWheelBrakes`, `ModuleWheelDeployment` when the config names a clip. The radius, the travel and **the direction the suspension acts**
come from the model's collider (`FirespitterWheelGeometry`, read with the other model data in `PartModelData.Build`): the collider's own `-Y` carried through its parents is the part's `-Z` on the biplane gear (its model hangs down Z), so the contact element's axis, the consensus down and the runway spawn use `WheelLocalDown` instead of a fixed part `-Y`
(`WheelSpec.SuspensionAxisLocal`; stock wheels keep `-Y`). The mesh rolls about its own Z (`WheelSpec.SpinAboutZ`) at `rotationAdjustment / 6` of the true roll (`SpinScale`: the module turns `RPM * dt * rotationAdjustment` degrees, a true roll is `6 * RPM * dt`).

## 3. Gaps `[H]`

- Engine: the tweakable `maxThrottle` slider, the idle fuel burn at zero throttle (0.0001 of the full rate; not drawn), the speed of sound taken as 340 m/s in the key conversion (the jets' Mach is the real one), the engine sound (`FSengineSounds`), the in-flight `GUI` popup.
- Electric variants (`resources = ElectricCharge`) map to an engine whose propellant is the charge at the published draw; not run in flight here (the biplane test is the petrol engine).
- Propeller: the windmill turn of an unpowered propeller in flight, `thrustRPM`, the deploy-animation lock.
- Wheel: the Unity friction and spring numbers (`forwards*`, `sideways*`, `suspensionSpring`) have no stock counterpart (the small stock gear's ratios 60 and 2 and a 10 t rated load are used), no brake light, no tyre smoke, `numberOfWheels` above 1 not read, the motor's torque unit is taken as kN m.
- The harness craft is hand-written (`tools/bench/firespitter-biplane.craft`): cockpit, tail fuselage, engine, a pair of gear (one mirrored); the gear's attach orientation is chosen so the part's `-Z` is down; the Firespitter parts' attach rules were not exercised in the editor.

## 4. What is left, by parts that use the module (modded copy, 83 Firespitter parts)

| Module | Parts | State |
|---|---|---|
| `FSplanePropellerSpinner` | 16 | **built** |
| `FSwheel` | 8 | **built** |
| `FSengine` | 5 | **built** |
| `FSalternator` | 3 | **built** |
| `FSwheelAlignment` | 7 | accepted (editor guide) |
| `FSengineMenuCleaner` 2, `FSpartDirectionGuide` 2, `FSinfoPopup` 1, `FSinputVisualizer` 1, `FSmaintenanceInfo` 1, `FSradarAltitude` 1 | 8 | accepted (window, guide or row; nothing to follow) |
| `FStextureSwitch` | 18 | not built: texture variants of the biplane and fighter parts (visual; would ride the B9/variant machinery) |
| `FSengineSounds` | 13 | not built: engage, idle and power sounds (map to part `EFFECTS`/sound roles) |
| `FSpropellerAtmosphericNerf` | 8 | not built: scales thrust of the stock-engine propellers with density |
| `FSswitchEngineThrustTransform` | 8 | not built: swaps the thrust transform (reverse thrust, VTOL) |
| `FSbuoyancy` | 6 | not built: the floats' lift in water |
| `FSengineHandCrank` 5, `FSpartTurner` 5 | 10 | not built: starter crank; a turning part (steer, nozzle) |
| `FSwing` 4, `FSliftSurface` 4 | 8 | not built: the module's own lift model (the biplane wings use the stock `ModuleLiftingSurface`, which works) |
| `FSpropellerTweak` | 4 | not built: propeller length and pitch sliders |
| `FSengineBladed` 3, `FSanimateGeneric` 3 | 6 | not built |
| `FSVTOLrotator` 2, `FScopterThrottle` 2, `FSfuelSwitch` 2, `FSmeshSwitch` 2 | 8 | not built |
| 1 part each: `FSairBrake`, `FSanimateManually`, `FSexternalLandingGearControl`, `FSgroundParticles`, `FSmimickRotation`, `FSmoveCraftAtLaunch`, `FSmultiAxisEngine`, `FSrotorTrim`, `FSrudder`, `FStextureSwitch2`, `FStrimAdjustment` | 11 | not built |

Parts with an unsupported module in the pack: **59 of 83 before, 57 after** (the fighter, bomber and Apache gear and the copter rotors still carry `FSpartTurner`, `FSexternalLandingGearControl`, `FSengineSounds` and the texture switch). Next by weight: `FStextureSwitch` (18 parts, owner-visible), `FSengineSounds` (13), the lift modules (the fighter and bomber wings, 8).

## 5. Verification

Pure tests (`FirespitterModuleTests`, 15): the mapping of the biplane engine's own keys (thrust, Isp 12,361 s and the published fuel flow 0.04125 units/s, the velocity and density curves in the stock axes), the rotor's rise (15 s, 10 s gives two thirds), brake and drain, starved rise, thrust share, the charge engine,
the spinner's rates and swap (duplicated blades and a separate disc), the alternator's 0.5 EC/s, the wheel's kind, brakes, motor, clip, spin axis and scale and the pose, the collider payload, curve strings with tangents.
`FirespitterFlightTests`: down axis through a parent chain, the spec taking its geometry (pure); on the modded copy (`PERIAPSIS_MOD_CORPUS`, tier Slow) the biplane gear's tree and collider numbers, the pack leaving the unsupported report, and a session flight: the stage activates the engine, the rotor reads 0.4667 after 7 s, no thrust before the throttle, 6253 N at half throttle (worked out by hand 6000 N at 60 m/s: 25 kN times the 0.25 thrust share times the speed curve's 0.96; the 4 % is the real Mach of the air against the 340 m/s of the key conversion), 0.1032 units of fuel burned in 10 s against the published 0.1044.
Install tier: no stock wheel collider has children. The session flight puts the craft level in the air each tick: the runway deck is the head's, a bare session leaves the craft on the terrain where it falls onto it and breaks, which is why the rolling is measured by the harness.

## 6. Outcome

- **Harness** `-harness firespitter -site runway -craft tools/bench/firespitter-biplane.craft -install <modded copy>` (`PERIAPSIS_QUALITY=0`, `PERIAPSIS_HUD=off`, `--max-fps 30 --audio-driver Dummy`, temp saves and settings): 0 problems. Engine activated by the stage at 1 s; rotor share 0.468 at 8 s (worked out 0.467) and 1.0 at 17 s; no thrust before the throttle;
  propeller turned 17,857 degrees, blur copies shown; at half throttle the biplane rolled 64 m to 13.9 m/s on its gear; the wheel mesh turned 2,893 degrees (2,216 from the roll and the module's scale: the sim's spin of the free wheel runs about 30 % over the roll, not this plan's); liquid fuel 70 to 69.856.
  Pictures: `firespitter-gear-rest.png` and `firespitter-gear-roll.png` (the gear from the side: tyre and red hub coaxial), `firespitter-prop.png` (blades and blur disc), `firespitter-craft.png`; before the reader fix the gear picture shows the tyre turned away from the hub (the owner's report).
- **Tests and build:** quick tier Data 1,244 and Sim 5,606 passed (1 skipped), 0 warnings (`dotnet build Periapsis.sln --no-incremental` and the Godot project); full Data suite with the install 1,677 passed; Sim tests of gears, wheels, legs, models, hulls, contacts, landing, runway, rovers and planes with the install 659 passed (2 skipped); on the modded copy
  the Firespitter, `ModCompatibilityDocTests`, `ModdingSurfaceDocTests`, `AeronauticsModuleTests`, wheel and gear tests 241 passed. With `PERIAPSIS_MOD_CORPUS` set two `PatchOracle669Tests` fail (they compare patch output with the ModuleManager cache, which this plan does not touch).
