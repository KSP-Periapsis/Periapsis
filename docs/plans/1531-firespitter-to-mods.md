# Plan 1531: Firespitter into `mods/Firespitter/Sim`

**Status:** done (pending merge). **Branch:** 1531-firespitter-to-mods. **Stub:** `backlog/mods-folder-restructure.md` (what is left). **Follows:** plan 1522 (registry), plan 1525 (second slice: `ClimbHold`, `ReadsScanWhenLanded`, `HiddenObjects`, `ModuleNotes`).

## Problem
Firespitter (plan 1484) sat in `data/Parts/Modules/FirespitterModules.cs` and `data/Parts/FirespitterWheelGeometry.cs`, and the core named it: `FsRpm` (rotor keys, `NextRpm`, `ThrustShare`) in `DemoEngineModule` and `DemoFreePlaySession`; `FsWheelDefinition` keys in `WheelPartData`; `FirespitterWheelGeometry.Resolve` in `PartModelData`; `PropSpinSpec.Firespitter` and `PropSpinRules.NextFirespitter`; its rows in `ModdingSurfaceDoc`.

## Decision (no behaviour change)
- **Generic core hooks.** `EngineRotor` (`data/Parts/Modules`, was `FsRpm`): the rotor model of an engine whose rotor speed is its own state; the key names are now `periapsisRotor*` (what a mod's adapted engine node writes, `DemoEngineModule` reads into `StockEngineSpec.Rpm`). `WheelModelKeys` and `WheelModelGeometry` (`data/Parts/WheelModelGeometry.cs`): the keys a mapped stock wheel carries so its radius, travel, down direction and mesh roll come from the model (`periapsisWheelCollider`, `periapsisModelGeometry`, `periapsisSpinAxisZ`, `periapsisSpinScale`). `PropSpinSpec.Firespitter` is `FollowsEngineRotor`, `NextFirespitter` is `NextFollowingRotor`.
- **Model-reading hook.** `IPeriapsisMod.ResolvePartModels(parts, installRoot)` (aggregated by `ModPlugins.ResolvePartModels`) replaces the session's call of `FirespitterWheelGeometry.Resolve` in `PartModelData`; the mod's reader hands the numbers to `PartDefinition.SetWheelModelGeometry`.
- **Moved to `mods/Firespitter/Sim`** (assembly `Periapsis.Mod.Firespitter`, namespace `Periapsis.Mod.Firespitter`, in `Periapsis.sln` folder `mods` and `mods/Mods.props`): `FirespitterModules.cs` (engine, propeller spinner, alternator, wheel, editor aids, `FsCurve`), `FirespitterWheelGeometry.cs`, `FirespitterMod.cs` (`IPeriapsisMod`: `Modules`, `ResolvePartModels`, the eleven `ModuleNotes` rows that left `ModdingSurfaceDoc`). The built-in registry no longer lists `FirespitterModules.All`; `ModPlugins` adds it.
- Comments in `sim/` and `godot/` that named Firespitter now describe the capability.

## Not in this slice
The `firespitter` harness (`godot/Scripts/Harness/Flight/FirespitterCheck.cs`) stays in the head: it reads `VesselNodes`, `OrbitCamera` and the `Boot` wiring, so a `mods/Firespitter/Head` project needs the `Head/` project mechanism (listed in the stub) first. The `ModCompatibilityNotes` rows are unchanged.

## Outcome
Quick tier: Data 1302 passed (4 skipped, install tier), Sim 5767 passed (3 skipped), two `Passed!` lines. Targeted with `PERIAPSIS_KSP_INSTALL` and `PERIAPSIS_MOD_CORPUS` (Firespitter, Aeronautics, DMagic, mod registry, modding surface, mod compatibility, ScanSat, module behaviour, wheel collider, prop spin, mod part model, hover, launch clamp): Data 22 and Sim 94 passed, 0 skipped (the generated block of `docs/42` is unchanged). `Periapsis.sln` and `godot/Periapsis.Godot.csproj` build at 0 warnings.
Harness `-harness firespitter -site runway -craft tools/bench/firespitter-biplane.craft -install <modded copy>` on this branch and on an `origin/main` worktree: the JSON differs only in timing fields and in the propeller's accumulated turn by 0.4 degrees of 10,693 (one sample fewer on the branch, 139 against 140, wall-clock sampling); every flight number (rotor shares, thrust, speed, distance, wheel turn, fuel, engine readouts) is identical.
