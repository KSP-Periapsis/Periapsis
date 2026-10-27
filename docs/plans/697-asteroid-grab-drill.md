# 697-asteroid-grab-drill.md - Grabbing an asteroid, holding it, drilling it, letting it go

**Status:** DONE (2026-10-27). **Branch:** `697-asteroid-grab-drill`. Owner pre-approved. Follows plan 688; evidence in [`docs/41`](../41-space-objects.md) (section 9 is new). No task doc: implemented directly.

## Goal

A craft can touch an asteroid, a grabbing unit grabs it as it grabs a vessel (range, speed and facing from the part config), the craft carries its mass, an asteroid drill mines it down to its threshold, a release gives it back, and all of it is saved.

## Change

- **Collision.** A rock stays on fixed rails; `ResolveRockContacts` treats it as a fixed sphere of its class radius (`[H]`, a bounding approximation of the seeded shape) against the craft's part boxes (`VesselPartCollision.TrySphereAgainstBoxes`, now also naming the deepest part and the normal).
- **Grab.** The deepest touched part is an armed, unlatched grabbing unit facing the rock (`captureMinFwdDot` 0.733) and closing at most `captureMaxRvel` 1 m/s: the rock becomes a `PotatoRoid` part under the claw (`HeldAsteroid`: `ModuleAsteroid`, `ModuleAsteroidInfo`, `ModuleAsteroidResource` as `KeptModules`, plus `periapsis*` keys for class, id and discovery clock), joined by plan 606's dock-style union; its mass is `currentMass` (the inventory carries it as dry mass). The rock's rails are put at the craft's time first (a lagging time joined the pair 29 m apart). `DockingMagnet.MergeTargetIntoHost` no longer drops a part's `KeptModules`.
- **Release.** Plan 606's release cuts the claw-to-rock edge; `ConvertReleasedRocks` turns the piece that is only a held rock into an asteroid vessel again (its identity, module state and mass, tracked, on the orbit it was let go on). `BuildDryMassByInstanceId` gives a held rock its own mass (the catalogue's 150 t is a placeholder).
- **Drill.** `ModuleAsteroidDrill` (`AsteroidDrillData`: Efficiency, PowerConsumption, ImpactRange, DirectAttach) in `AsteroidDrillSystem`: ore units a second = Efficiency x 1.0 x the rock's ore share `[H]`, charge = PowerConsumption a second `[H]`; the ore goes into the ore tanks, the rock loses the same mass, and the drill stops at `massThreshold` `[P]`. Action "Start/Stop asteroid harvester" (`ConverterKey.AsteroidDrill`, `id#a0`), part-window rows, primary vessel only. The rock's part mass follows through `ApplyPendingRockMass` in `RefreshLiveMass`.
- **Saved both ways.** The held rock is a part with its modules in the vessel's PART nodes (existing part save); a released rock is the asteroid `VESSEL` node again.
- **Godot.** `RenderPartSnapshot.RockSeed/RockRadiusMetres`; `VesselNodes.HeldRockBuilder` (from `AsteroidNodes.BuildHeld`) draws the held rock; `-harness asteroid-grab`. Also fixed `AsteroidNodes.UnpackNormalMap` (a decompressed normal map kept its mip chain and `SetData` refused it).

## Tests

`Asteroids697Tests` (19): grab conditions (armed, speed, facing, tank-not-claw contact, shielded), mass after grab (pair weighs what the two weighed), geometry of the join, release gives the asteroid back, drill arithmetic (ore units, equal mass, threshold stop, charge and room limits), drill on a held rock in a session, save/load of a held rock with its mined mass and a release after the load, a released asteroid round trip, `KeptModules` survive a dock. Harness `-harness asteroid-grab -site orbit`: `asteroid-grab-held.png`.

## Left

The asteroid sample experiment: `asteroidSample` is in `ScienceDefs` (base 60, cap 70) but no part carries it (docs/33), so it needs an EVA rule of ours. Comets, contracts (`ARM`, `Sentinel`), the sentinel telescope, drill heat, a rock that is more than a sphere for contact, and the rates `[H]` until `Q-ast-spawn`.
