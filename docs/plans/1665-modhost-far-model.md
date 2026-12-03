# 1665: modhost: the aerodynamics mod's flight model hosted (meshes, colliders, airflow, vessel events)

Branch `1665-modhost-far` from `origin/experimental-native-modssupport` (ADR-020, experimental branch only), squashed onto it.
Task doc: `1665-modhost-far-model-task.md`. Follows plans 1652, 1659, 1660 and 1663 ("Not done": the aerodynamics mod's flight model).

## Goal
Breadth, no performance work: the aerodynamics mod (FAR) run from its DLL computes forces on a flying craft, reported beside our own aerodynamics.

## Sources
The mod's published source (its `BoundsRenderer`, `VehicleExposure`, `GeometryPartModule`, `FARVesselAero`, `VehicleAerodynamics` and
`VoxelizationThreadpool`), read for what each blocker waits on; the stand-ins and our own `.mu` reader. No decompiled source.

## Blockers found and what stands in [C: each measured in `FerramAerospaceFromDllTests`]
1. **Exposure `Awake`:** `BoundsRenderer.Get` adds itself to `FlightCamera.fetch.mainCamera.gameObject`; the flight camera had no camera. It now has one.
2. **Exposure `ResetParts`:** calls the part's private `CreateRendererLists` by reflection; the stand-in part has it (nothing to set up). Both exposure
   exceptions are gone (Kerbal X flight: 2 before, 0 after).
3. **Part meshes:** every model object with a drawn mesh carries a `MeshFilter` (or the skinned renderer's `sharedMesh`) holding the file's vertices,
   triangles of every submesh and bounds; a collision mesh becomes a `MeshCollider`, the file's box, sphere and capsule colliders their stand-ins.
4. **Part colliders:** the mod's geometry module skips a part with no `part.collider` and its vessel waits for every part. 14 of the Aeris 4A's 40 parts
   (small RCS blocks, fuel lines, the small gear bay, the surface antenna) have no collider our reader keeps [H: in a form the reader does not read];
   such a part gets a box round its drawn meshes. Measured: geometry modules ready 26/40 before, 40/40 after.
5. **Vessel load and modification events:** the mod builds its voxel model only from `onVesselStandardModification`, which it subscribes to in
   `OnLoadVessel`. Vessel modules now get `OnLoadVessel`/`OnUnloadVessel` on a load change, and a loaded vessel whose part count changed raises the
   event [P: the original raises it on part count changes]. Before: `_vehicleAero` null for the whole flight, `FixedUpdate` returned at its first line.
6. **Airflow:** the session gives the layer the controlled vessel's surface velocity, Mach and air density (`ExternalVesselState.SurfaceVelocity`, `Mach`,
   `AirDensity`, sampled with `JetThrust.AirAt`; the jet readout's air is cleared when no jet runs). The stand-in vessel's `srf_velocity`, `srfSpeed`, `mach`
   and `atmDensity` take them, and `Krakensbane.GetFrameVelocity` returns the surface velocity, because our floating origin moves with the craft and the
   parts' bodies stay still [H: the original's frame moves only above a speed threshold; a mod adding body and frame velocity reads the same sum].
7. **Voxel threads:** none needed: the mod's own pool (8 threads, a main-thread queue run from its own component) works on this runtime as it is.
8. **`NativeArray<T>` native backing:** not needed for this path (no pointer call was reached); not done.

## Outcome (2026-11-14)
`The_mod_voxelises_a_plane_and_computes_its_lift_and_drag`: the stock Aeris 4A held at 1,000 m, 100 m/s (Mach 0.298, 1.085 kg/m3), 5 degrees AoA, 300
steps of 0.02 s: the mod's voxel model built (250,000 voxels, 25 aero sections, 40 part modules, 12 wing models), **0 exceptions** from its code.

| | lift | drag |
|---|---|---|
| the mod (sum of its part modules' forces) | 38.8 kN | 4.1 kN |
| ours (sum of the per-part breakdown, split along the airflow in the body frame) | 164.0 kN | 38.7 kN |

Craft mass 19.36 t (weight 189.9 kN). **Not a like-for-like comparison yet [C: measured]:** the mod's total equals its 12 wing models' forces exactly, so its
voxel (body) sections applied no force; the cockpit's part module reads the airflow (local velocity 100 m/s) and has zero force. Its wing lift alone
(Cl 0.15 to 0.24 at this AoA) is about a quarter of ours, which is the known character of that mod against the stock model [H], but ours is not checked
here against the plane fixtures of plan 355 (the frame of our split is [P]). Nothing the mod computes is applied to our flight.

## Not done
- The body (voxel section) forces: why `FARAeroSection.FlightCalculateAeroForces` leaves the part modules' totals at zero (next: the section's
  part-module lookup on the worker, `RunOnMainThread`'s `SetProjectedArea`, or its use of the part's rigid body).
- The colliders our `.mu` reader does not keep (14 of 40 Aeris 4A parts; a box stands in).
- An aero hook in the core that applies the mod's forces (none; our aerodynamics flies the craft).
- `NativeArray<T>` on native memory (not reached by this path).
