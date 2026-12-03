# 1673: modhost: the aerodynamics mod's body forces, its editor analysis, and an opt-in hook that flies a craft on them

Branch `1673-far-forces` from `origin/experimental-native-modssupport` (ADR-020, experimental branch only), squashed onto it.
Task doc: `1673-modhost-far-forces-task.md`. Follows plan 1665 (its Outcome and "Not done").

## Goal
Breadth, no performance work. (1) Find why the aerodynamics mod's (FAR's) voxel body sections apply zero force and fix it; compare its lift and drag with
ours for the Aeris 4A at 1,000 m, 100 m/s, AoA 0/5/10, split the same way, ours checked against plan 355. (2) Fix the null reference in its editor
analysis `EditorGUI.FixedUpdate`. (3) An opt-in core hook (default off) that flies the controlled vessel on a hosted aerodynamics mod's forces, shown
in a short flight harness run. (4) The census before and after.

## Sources
The mod's published source at its release tag `v0.16.2.0_Maskell` (the corpus's `FAR.version` is 0.16.2.0): `FARAeroSection`, `FARAeroPartModule`,
`FlightForceContext`, `ModularFlightIntegratorRegisterer`, `FARVesselAero`, `GeometryPartModule`, `FARWingAerodynamicModel`, `EditorGUI`; the
flight-integrator mod's published source (`ModularFlightIntegrator`). No decompiled source.

## Findings and changes
1. **Body sections applied no force [C]:** a section's force reaches its part module, whose `ApplyForces` multiplies it by `part.dragScalar` (along the
   flow) and `part.bodyLiftScalar` (across it). Those are set per step by the flight integrator, through the flight-integrator mod's
   `UpdateAerodynamics` override, which the aerodynamics mod hooks (dynamic pressure x pseudo-Reynolds factor; dynamic pressure x body-lift multiplier).
   The stand-in integrator's steps were all no-ops, so both stayed 0. The wing models compute their own dynamic pressure, which is why only they had
   force. Now the stand-in `FlightIntegrator.FixedUpdate` runs the per-part airflow step through the virtual `UpdateAerodynamics` (the mod's subclass
   routes it to the hook), and the base `UpdateAerodynamics` is the stock-shaped airflow (part velocity plus the frame velocity, `0.0005 rho v^2` kPa).
   No force is applied and no heat integrated there.
2. **Editor analysis null reference [C]:** after each completed voxel update the analysis calls the engineer's report's private
   `UpdateDesignConcern`, looked up by name when the report is ready; the stand-in report had no such method, so the delegate was null. The stand-in has it
   now (no-op). Measured with a negative control: renamed, the new test throws the same `NullReferenceException` in `EditorGUI.FixedUpdate`.
3. **Hook (opt-in, default off):** `ExternalModules.ReplaceAerodynamics` (set by `PERIAPSIS_MODHOST_NATIVE_AERO=1` in `NativeModuleProvider.InstallIfEnabled`);
   `IExternalModuleProvider.TakeAeroForces(vesselKey)` returns an `ExternalAeroForces` (force and torque about the assembly origin, assembly frame, N and N m,
   and the dynamic pressure it was computed at). The provider sums the forces and torques the mods put on each stepped vessel's parts after a tick
   (`Part.AddForce`/`AddForceAtPosition`/`AddTorque`, taken off the parts) and converts kN to N. The session maps the load to the CoM-relative body frame
   (force through `AssemblyToBodyPosition`; the torque negated after the map, the map being a reflection; moved to the centre of mass) and hands it to the
   sampler through `VesselDragOcclusion.ExternalAero`; `VesselAeroSampler.Sample` then returns it scaled by the step's dynamic pressure over the load's
   instead of our sample (`ExternalAeroLoad`). `LastExternalAero`/`ExternalAeroApplied` tell whether a step flew on it. A step without a load (model not
   built yet) keeps ours.
4. **Two flight-from-editor gaps found by the harness [C]:** (a) the flight's parts were made while the scene flags still read the editor, so the mod's
   geometry modules started their editor mesh pass and were never ready (0 of 40); `EndSceneBeforeFlightParts` now sets the flight's scene flags (the
   flight globals become ready when the scene starts, as before). (b) A vessel module added to a vessel already seen loaded now gets `OnLoadVessel`
   (`NativeWorld.EnsureVesselModules`); the load-change report alone missed it.
5. **Units [C]:** the original's forces are kN; read as N, the plane first flew on 0.3 kN of "lift".

## Outcome (2026-11-14)
Comparison (`The_mod_voxelises_a_plane_and_computes_its_lift_and_drag`, 1,000 m, 100 m/s, Mach 0.298, 1.085 kg/m3; drag along the airflow, lift along the
craft's up axis made square to it, both forces in the sim's inertial frame):

| AoA | mod lift kN | mod drag kN | mod body (non-wing) lift kN | our lift kN | our drag kN | mod / ours lift |
|---|---|---|---|---|---|---|
| 0 | 7.7 | 1.75 | 0.3 | 30.7 | 21.10 | 0.25 |
| 5 | 42.3 | 4.80 | 3.5 | 164.0 | 38.71 | 0.26 |
| 10 | 75.9 | 14.68 | 6.9 | 293.2 | 79.21 | 0.26 |

Plan 1665 had the mod's lift at AoA 5 as 38.8 kN, all of it the wings' (body sections 0); now 42.3 kN with 3.5 kN from the body sections. Ours split the same
way at plan 355's reference point (160 m/s, 500 m, AoA 3): 213.9 kN against the reference reading 210.6 kN, ratio 1.015 [C], so the split's frame is right
and the gap is the models': the mod's lift is about a quarter of ours at every angle, its drag an eighth to a fifth [H: the known character of that mod
against the stock model; not checked against the original game running the mod].

Hook (`With_the_hook_on_the_plane_flies_on_the_mods_forces`, released at 1,000 m, 200 m/s, 5 degrees, assist on, full throttle, 10 s): 500/500 steps on
the mod's load with the hook on, 0/500 off. On the mod's forces it trims near AoA -1 and sinks (1,000 m to 469 m, vertical -123 m/s after 10 s, the mod's
drag rising to 168 kN at 389 m/s); on ours it climbs (1,000 m to 1,104 m and 1,308 m in two runs: the second pass starts from the first's engine state). Harness `editor-part-mods -mods-aero-fly` (Aeris 4A from the hangar, held at 1,000 m, 200 m/s, 5 degrees until the mod's load flew 50 ticks,
then 8 s gliding, engine off): passed (final build); 50 held ticks (about 3 s to build the voxel model), **237/237** released ticks on the mod's load, the
mod's lift 34 to 39 kN and drag 7 kN at AoA 0.1 to 0.3 (it trims there), 995 m to 785 m in 6 s. `aero-fly.png`. Before the two flight-from-editor fixes the
same run had 0/236 (the mod's model never built: 0 of 40 geometry modules ready). Harness `-mods-aero-windows`: passed, exit 0, `flightDataRows` 34,
**0** null references (plan 1665: one in `EditorGUI.FixedUpdate`).

Census (`ModLoadCensusTests`, the corpus): before and after identical: 63/63 DLLs, types 7,695/7,900, methods 66,054/67,964, stand-in refs 24,273/27,911,
distinct missing 3,399 (the new members are reached by reflection or are overrides, not metadata references).

## Not done
- Control authority on the mod's model: the stick and stability assist do not reach the mod's control surfaces (the stand-in vessel's `ctrlState` gets
  only the throttle), and with the hook on our own control surfaces are not sampled either, so the craft holds its attitude by reaction wheels alone and
  settles where the mod's pitching moment is zero (near AoA 0 to -1 on the Aeris 4A).
- The load is computed once per tick from the state at its start and scaled by dynamic pressure through the substeps; angle-of-attack changes within a
  tick are not followed.
- Every mod's part forces count as aerodynamic in the hook [H: only the aerodynamics mod adds any among the corpus mods this layer runs].
- The colliders our `.mu` reader does not keep (plan 1665, unchanged); `NativeArray<T>` on native memory (not reached).
