# Plan 1799: a mod's wheel collider is the sim's wheel (the Firespitter biplane gear rolls)

**Branch:** `mod-dll-wheels` (from `experimental-native-modssupport` at `613b3c04`; squashed into it). **Follows:** plans 1791, 1794 (the engine's force reaches the sim; the biplane does not roll, its gear `FSwheel` is inert) and the 1794 follow-up, which names this fix.
**Provenance:** the mod's wheel module is run from its own DLL (`FSwheel`, Firespitter); its behaviour is not re-implemented. The stand-in `UnityEngine.WheelCollider` (plan 1634) keeps what the mod writes. The collider chunk (tag 29) layout is read from the model files of the modded copy, and the biplane gear's numbers are checked against the file (section 3). No decompiled code was read.

## 1. Goal

From 1794: the biplane's gear is a Firespitter wheel, the sim builds wheel contact only from parts with a stock wheel spec, so the biplane rests on its hull points and cannot roll. Generic fix, no mod names in core: a part whose wheel is a mod module's own `WheelCollider` gets a wheel contact at that collider. Its radius, travel, spring, damper and torques come from the collider each step; the sim's existing contact model (`GroundContactDynamics`) does the rest, and the collider gets back whether the wheel touches and its spin.

## 2. Change

- **Model reader** (`data/Model/MuMeshExtractor.cs`, `data/Model/ModelExtract.cs`, `data/Parts/WheelColliderPose.cs`, `data/Scene/ScenePrimitiveCollider.cs`): the object loop keeps tag 29's 19 floats (`SceneWheelCollider`: mass, radius, travel, centre, spring (stiffness, damper, target), forward and sideways friction) on the object (`ObjectNode.WheelCollider`). Tags 26 to 30 are kept raw by that loop, so the floats are decoded from the raw payload (`WheelColliderPayload`). The byte walker `MuReader` still skips the chunk (unchanged).
- **Spec from the collider** (`data/Parts/WheelColliderSpec.cs`, new): `TryFind` walks a model's object tree for the first collider and carries its own down (-Y) through every transform above it. `Build` makes the `WheelSpec`: radius, travel, `SuspensionAxisLocal`, and the stock defaults for the rated load and spring ratio, which a collider does not carry.
- **Hook** (`data/Parts/WheelPartData.cs`): `TryParseWheel` falls back to `ColliderWheelSource` when a part has no stock `ModuleWheelBase`. The source is set by the native host only (null by default: stock behaviour unchanged).
- **Native host** (`modhost/Runtime/NativeModuleProvider.cs`): `ColliderWheelOf(definition)` gives the spec of a part that has a module a loaded DLL supplies and a model with a collider (cached per definition). `TakeWheelDrives(vessel)` reports each such part's collider (radius, travel, spring, damper, motor and brake torque). `ReportWheelContacts(vessel, ...)` writes the sim's ground contact and spin (rpm) back to the collider. The mod's wheel throttle (`ctrlState.wheelThrottle`) is the craft's throttle.
- **Stand-in** (`modhost/Stubs/UnityEngine.VehiclesModule/WheelCollider.cs`, `modhost/Runtime/NativeWorld.cs`): the collider is built from the file's numbers (`mass`, `radius`, `suspensionDistance`, `center`, `suspensionSpring`, friction curves). `rpm` and `isGrounded` answer the sim's report once it has one (the ground cast before). `ColliderOf` (the part's aerodynamic shape) takes a non-wheel collider first.
- **Sim** (`sim/World/ExternalModules.cs`: `TakeWheelDrives`, `ReportWheelContacts`, `ExternalWheelDrive`, `ExternalWheelContact`, `ExternalVesselState.WheelBrake`; `sim/Presentation/DemoFreePlaySession.cs` `TryApplyGroundContact`; `sim/Presentation/DemoFreePlaySession.ExternalModules.cs` `ExternalWheelDrives`, `WithExternalWheels`, `ReportExternalWheels`). Before the contact step, a mod wheel's element takes the live radius and travel, the spring and damper (N/m, N s/m), a drive torque curve whose value is the mod's motor torque divided by the throttle (the step multiplies by the throttle, so the product is the mod's torque), and brakes at the mod's brake torque (a braked mod wheel makes the step's brake held). After the step the spin is the rolling speed along the element's heading over its radius. Stock wheels (no collider from the layer) are not touched.
- **Harness** (`godot/Scripts/Harness/Flight/PhysicsRateCheck.cs`): two scripts, `runway-brake` (launch keys, then at 30 m/s the throttle cut and the brake held) and `runway-coast` (the control: the same without the brake). The report gains `lastSpeed`, `brakeAt` and `stoppedAt`.
- **Docs:** `sim/Docs/ModCompatibilityNotes.cs` (the Firespitter row), and `docs/43-mod-compatibility.md` regenerated from the mod copy (`tools/modding-doc.ps1 -Mods C:\tmp\fs6-modtest -Write`: one line).

## 3. Measurements

Mod copy: `KSP-modtest`, robocopy without `registry.locked` (12,473 files, the reference `PartDatabase.cfg` copied in). Craft: `tools/bench/firespitter-biplane.craft`. Harness: `-harness physics-rate -rate-script <script> -site runway -physics-hz 30 -mods Firespitter -install <copy>`, `--max-fps 30 --audio-driver Dummy`, temp saves and settings.

| Check | Result |
|---|---|
| Collider payload, biplane gear (`FSbiplaneGear`) | radius 0.55, travel 0.055 (as the file's Unity values), down along the part's -Z (`z < -0.99`) |
| Biplane, runway, full throttle (`runway`, 16 s) | rolls: `maxSpeed` 36 m/s; 22.6 m/s at 14 s in the picture run; no bounce, height above wheels 0.07 m; no lift-off (not expected at this speed) |
| Biplane, brake (`runway-brake`, 45 s) | at 30.7 m/s the throttle off and the brake held at 15.08 s; below 0.5 m/s at 17.88 s |
| Biplane, control (`runway-coast`, 45 s) | the same throttle cut with no brake: 15.11 s and 17.91 s. **So the brake key has no measured effect** (see 4) |
| Stock Aeris 4A, runway, reference install (`-rate-seconds 20`) | baseline (`613b3c04`): 139.8 m/s and 14.26 s to 100 m/s, then 131.8 m/s and 15.72 s. This branch: 141.1 and 14.27, then 131.6 and 15.68, then 134.9 and 15.22. **The Aeris run varies by about 7 % in max speed and 1.5 s in time to 100 on the same build**; the two builds are in the same range |
| Kerbal X, pad-idle (reference install) | altitude 13.7071 m before and after, both builds |
| Quick tier (`dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`) | Data 1,324 passed, Sim 6,187 passed (1 skipped), ModHost 109 passed; three `Passed!` lines |
| Unit tests | `WheelColliderSpecTests` (4: radius, travel, name, the quarter turn's down, no collider, fallbacks) in the Data project; install-backed `FirespitterWheelFromDllTests` (the biplane gear's spec, the stock path, a stock part gets none; `PERIAPSIS_MOD_CORPUS`) passes |
| Warnings | 0 for `Periapsis.sln --no-incremental`, `godot/Periapsis.Godot.csproj --no-incremental` and `modhost/Periapsis.ModHost.csproj --no-incremental` |

Picture: `C:\tmp\fs6-shots\biplane-roll-14s.png` (sun 80 degrees, `-shot-after 12`): the biplane on the runway's centre line, the speed readout at its time, the runway markings streaming past. The craft's own wheel spin is not visible at this scale, and the wheel mesh's roll is the mod's own (from `rpm`), not checked.

## 4. Not done, not right, open

- **The brake key does not reach the mod.** The wheel throttle is the craft's throttle; the brake is not passed to `FSwheel` (the stand-in's `FlightCtrlState` has no brake field the mod is known to read). The 30 to 0 m/s stop in 2.8 s (about 1.1 g average, above the 0.8 friction the contact uses) happens with the throttle cut alone, so it comes from a brake torque the mod sets at zero throttle, and that deceleration is **not explained**. Open: find which control `FSwheel` reads for its brake, and measure the mod's own `brakeTorque` and the gear's normal load in that run.
- **Steering** of a mod wheel is not passed (its `steerAngle` is not read); the biplane gear does not steer. **Mesh roll** is the mod's own (from `rpm`); the sim's stock wheel roll does not apply to these parts (no `ModuleWheelBase` wheel transform), not checked in a picture.
- **One collider per part**: the first in depth-first order (`TryFind`). The stock damage, deploy and breakage rules of a wheel (`WheelSpec` stress and impact limits) take the stock defaults.
- **Spring and damper** are the mod's (live). The spec's own ratios (28 and 2) feed only the element's build, not the live contact. Not compared with the mod's numbers in a run.
- **Data-layer boot report**: `Module FSwheel is not supported and stays inert on 8 part(s)` still prints (the report does not consult the native layer), which is now wrong for the gear. Cosmetic; not changed.
- **Propeller** (`FSplanePropellerSpinner`, RPM 0) and **alternator** (`FSalternator`): not started.
- **Cost**: the first `TryParseWheel` of a part without a stock wheel module asks the layer whether a loaded DLL supplies one of its modules (cached per definition); the collider's tree is read once per part.

## 5. Outcome

Done for the biplane gear's rolling (the fix the 1794 follow-up named): the gear is a wheel to the sim, and the biplane rolls on the runway at full throttle (36 m/s by 16 s). The stock Aeris and Kerbal X checks show no change beyond the run-to-run spread, and the tests and builds are clean. Not done: the brake (the stop is real and unexplained, and the brake key has no measured effect), steering, the propeller and the alternator. The Firespitter row in `docs/43` and `sim/Docs/ModCompatibilityNotes.cs` says so.
