# Plan 1794: Firespitter's engine pushes its craft, the propeller spins, the alternator charges (native host)

**Branch:** `mod-firespitter-native-4` (from `experimental-native-modssupport` at `d01f48c0`). **Follows:** plan 1791 (the engine lights and spools through its DLL; `docs/plans/1791-mod-firespitter-native.md` section 5 lists the gaps this plan takes).
**Status: partly done.** The force seam is in and its direction is fixed. The biplane does not roll on the runway yet, so the craft's motion is not shown.

## 1. Goal

From 1791's gaps: (1) the DLL engine's thrust must reach the sim, so the biplane accelerates on the runway and burns fuel; (2) the propeller must spin; (3) the alternator must charge; (4) an editor texture switch if time allows. Generic fixes only, no mod names in core.

## 2. Change

- `modhost/Stubs/UnityEngine.PhysicsModule/Physics.cs`: a stand-in `Rigidbody` sums the forces the mods apply to it (`AddForce`, `AddForceAtPosition`, the `ForceMode` overloads, `AddTorque`) instead of dropping them (kN and kN m, the original's units). Each body that received a force is queued once (`Rigidbody.PeriapsisTakePending`).
- `modhost/Runtime/NativeModuleProvider.cs`: `CollectPartLoads` takes the queued bodies after each step and sums, per vessel, the force and torque. The fix of this plan: the world-frame force and torque are taken through the inverse of the vessel's transform (`InverseTransformDirection`), and the lever is measured from the vessel's origin, so the sim reads them in the assembly frame the vessel's own rotation is built from. Before, a world vector was read as assembly axes: the thrust of a craft pitched 19 degrees on the pad was sent sideways to the nose.
- `sim/World/ExternalModules.cs`, `sim/Aero/DragOcclusion.cs`, `sim/Presentation/DemoFreePlaySession.ExternalModules.cs`, `sim/Presentation/DemoFreePlaySession.cs`, `sim/Physics/PhysicsIntegrator.cs`: the load reaches the integrator (acceleration and attitude torque), converted to the body frame as the aerodynamics are. Not gated by `ExternalModules.ReplaceAerodynamics`.
- `godot/Scripts/Harness/Harness.cs`: the launch report gains `speedEndMetresPerSecond`, `inventoryMassEndKg`, `partLoadEndForceN`, `partLoadEndForceBodyN` and `partLoadEndTorqueBodyNm`.
- `modhost/Tests/FirespitterFromDllTests.cs`: `Biplane_engine_thrust_accelerates_the_craft_and_burns_fuel`. It asserts the load and the fuel burn, not the speed.
- `sim/Docs/ModCompatibilityNotes.cs`: the Firespitter row (plan 1794 sentence). `docs/43` regenerated from the mod copy (`tools/modding-doc.ps1 -Mods <copy> -Write`): one line changed.

## 3. Measurements

Mod copy: `KSP-modtest` (robocopy, `registry.locked` left out) with the reference `PartDatabase.cfg`. Craft: `tools/bench/firespitter-biplane.craft`. Harness: `-harness launch -site runway -sun-elevation 80 -mods Firespitter`.

| Run | Result |
|---|---|
| Diagnostic probe, before the fix (`FS4_PROBE`, removed) | the engine's `thrustTransform` forward is `-part.up`, and the engine's up is the craft's nose (vessel `R * Z`); the force in the world equals `+part.up` and is the nose direction. The stand-in's `R * UpInVessel` equals the radial up (`(-0.986, 0, 0.166)` both), so the vessel frame is right. The force, read as assembly axes, was 19 degrees off the nose. |
| Launch, after the fix | body force `(0, -25000, 0)` N along the nose (body -Y, the SPH nose); body torque `(493.7, 0, 0)` N m. Altitude 2.17 m, pitch 19.5 degrees, speed 0 over 30 s, angular rate 0. |
| Stock Aeris 4A, runway, no mods (ground control) | speed 0, altitude 1.62 m, pitch 0.3 degrees, same kind of hold. |
| Kerbal X, pad launch, WIP vs baseline `d01f48c0` | identical: altitude 3886.9333 m, vertical speed 264.7454 m/s (both). |
| Kerbal X, pad-idle, WIP vs baseline | identical: altitude 13.7071 m. |
| Targeted tests (`PERIAPSIS_MOD_CORPUS` = mod copy), `FirespitterFromDllTests` | 2 passed, 0 failed. |

## 4. Not shown

- **The biplane does not roll.** Speed stays 0 with 25 kN in the nose direction. The stock Aeris 4A stays still in the same harness, so this looks like the ground contact (or the harness's hold), not the force path. Not resolved.
- **The picture disagrees with the sim's attitude.** The sim's radial up is 19 degrees from the roof, but the screenshot shows the craft as a tall dark spike on its gear. The drawn pose of the mod parts and the sim's pad attitude have not been reconciled. Open.
- **Propeller spin** (item 2) and **alternator** (item 3): not started in this plan. 1791's `targetRPM 0` is still unexplained.
- **Editor texture switch** (item 4): not started.
- **Orbit:** the provider is not stepped on rails, so no DLL thrust is applied while coasting (plan 1794 WIP, unchanged).
- **Aerodynamic loads** (`CollectAeroForces`) are summed in the world frame and read as assembly axes, the same way the force was before this fix. Not changed: no mod in the current set uses it, and it was not measured here.

## 5. Not verified

- The quick tier (`dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`) on this branch: see the hand-back.
- Warnings: the `godot/` project builds with 0 warnings.

## 6. Outcome

Partly done. The DLL engine's force reaches the sim in the nose direction (the frame fix measured above), stock numbers are unchanged, and the Firespitter row says so. The biplane does not yet roll on the runway, and the drawn pose does not match the sim's attitude; the next step is to find which of the two is wrong, and whether the ground hold is the harness's.

**Follow-up (branch `mod-firespitter-native-5`, measured 2026-11-18, same mod copy and `PartDatabase.cfg`):**

- **Not the harness, and not the sim's ground for a wheeled craft.** The stock Aeris 4A rolls: `-harness physics-rate -rate-script runway -site runway -craft "Ships/SPH/Aeris 4A.craft"` (20 s, 30 Hz) reaches 139.8 m/s, time to 100 m/s 14.38 s, heading drift 0.83 degrees. The `launch` run's "speed 0" at 30 s is the end of a flight: its trace has the Aeris lift off at about 11 s (2.6 to 20.9 m, pitch up to 25 degrees), then tumble to pitch -13 and roll -136 by 28.5 s. The launch scenario does not pitch, so this is the craft's own uncontrolled flight, not a hold.
- **The biplane's cause: its gear is not a wheel to the sim.** The load-time note reads `Module FSwheel is not supported and stays inert on 8 part(s)` (FSbiplaneGear and the other Firespitter landing gears). The sim builds its wheel contact elements only from parts whose wheel spec parses (`RebuildContactElements`), so the biplane has no contact element and rests on its hull points (`HullContacts`, static friction 1.2 with a stick anchor). Measured with `-harness launch -site runway -mods Firespitter` on `tools/bench/firespitter-biplane.craft`: pitch 12.4 degrees at 0.5 s (before the throttle), 19.4 at 4 to 6 s, 10 at 7 s, -42 at 8 s, -88 with roll -168 from 10 s to 30 s; altitude 2.17 m at the end; mass 1,519 kg; force 25,000 N along the nose. The biplane does not move, and tips over under its own thrust.
- **The drawn spike.** The end-state picture of the biplane is a tall dark shape standing on its gear. The sim attitude at the end is pitch -88 and roll -168, so nearly vertical and inverted: the drawn shape is not obviously wrong against it. The earlier "19 degrees from radial" was a mid-run value (4 to 6 s), not the picture's. Not compared part by part; open.
- **Fix, not done here:** the native host must give `FSwheel` a wheel contact (its wheel collider's radius, travel, spring and friction, and the gear's anchor in the vessel frame), so that `RebuildContactElements` builds elements for the Firespitter gear. That is a feature of its own (a backlog stub or plan 1796), not a harness change. The propeller (RPM 0) and the alternator were not started.
- **Screenshots** (sun at 80 degrees): `harness-launch.png` and `harness-physics-rate.png` of the runs above, in `C:\tmp\fs5-shots`.
