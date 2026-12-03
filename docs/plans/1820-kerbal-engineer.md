# 1820: Kerbal Engineer Redux logs NullReferenceExceptions as Info lines

**Status:** done on branch `1820-kerbal-engineer` (from `1815-mod-log-census`), not pushed. Three fixes, one commit each.

## Problem

With `PERIAPSIS_MOD_LOG=info` (plan 1815), Kerbal Engineer Redux 1.1.9.5 (`KerbalEngineer.dll`) logged its own caught exceptions as Info lines: 733 in the tour and 278 in the editor part sweep (the 1815 census had 755 and 265). Every one is a `NullReferenceException` raised in a mod method that catches and logs it, so the readouts were not known to be failing.

## Throw sites (full stacks, both runs)

The exception stack shows only the mod's own frames, because each throw is a direct dereference in the top method. Counts are per logged exception.

| Run | Top frame (deepest) | Caller | Count | What it reads |
|---|---|---|---|---|
| tour | `Flight.Readouts.Rendezvous.RendezvousProcessor.Update()` | `TrackingStation.DisplayStackTS.Update()` | 486 | `PlanetariumCamera.fetch.target` (null fetch, then null target) |
| tour | `Flight.FlightEngineerCore.UpdateModules()` | `Update` (loop over `UpdatableModules`) | 183 | the simulation processor's update, inlined into the loop (see below) |
| tour | `Flight.Readouts.Vessel.SimulationProcessor.Update()` | `FlightEngineerCore.UpdateModules()` | 64 | `ActiveVessel.mainBody.gravParameter` |
| editor | `Editor.BuildOverlayPartInfo.Update()` | Unity | 272 | `EditorPanels.Instance.IsMouseOver()` |
| editor | `Flight.Readouts.Vessel.SimulationProcessor.Update()` | `FlightEngineerCore.UpdateModules()` | 6 | as above |

Upstream source for the call sites is `jrbudda/KerbalEngineer` (master; read for call sites only). The `SimulationProcessor.Update` frame appears as `UpdateModules` in 183 cases: the same null, inlined by the JIT once the call was hot (the editor has no `UpdateModules` frames, and the counts are consistent with one cause).

## Stand-in members they relied on

1. `FlightGlobals.activeVessel` is the constructor's placeholder vessel, and it had no `mainBody` until a craft was mirrored. The hub and the tracking station keep it active, so the mod's flight code ran with a body-less active vessel.
2. `PlanetariumCamera.fetch` was never assigned in the runtime (the setter was `internal`, so the host could not set it), and the camera had no target. The game's map camera always has a target.
3. `EditorPanels.Instance` returned `null` by design (the comment said the pointer is never over the panels). The game has the panels in the editor, and a mod calls `IsMouseOver()` on the instance every frame.

## Fixes

- **Commit `5f192000`: the placeholder vessel takes the home body** once bodies are mirrored (`NativeWorld.MirrorBodies`). Removes the `SimulationProcessor` throws.
- **Commit `894d96e1`: the map camera exists and starts on the home body** (`NativeWorld` constructor and `MirrorBodies`; the stub's `PlanetariumCamera.fetch` setter is public, as `Planetarium.fetch`'s is). Removes the `RendezvousProcessor` throws. The head does not mirror the map's focus, so the home body is the start state, not the player's pick.
- **Commit `430438bf`: the editor panels exist; the pointer is never over them** (stub `EditorPanels.Instance` creates one instance; `IsMouseOver` stays false). Removes the `BuildOverlayPartInfo` throws.

All three are generic stand-in fixes; no mod name is in core code (ADR-019). Tests: `modhost/Tests/StandInSceneDefaultsTests.cs` (3 tests: the placeholder vessel's body after the mirror, the map camera and its home-body target, the editor panels instance).

## Measured

| Run | Before | After |
|---|---|---|
| tour (`-harness tour`, all 57 non-stock mods, `PERIAPSIS_MOD_LOG=info`) | 733 KER exceptions | 0 KER exceptions; harness `passed: true` |
| editor (`-harness editor-part-mods -mods-part-sweep`) | 278 KER exceptions | 0 KER exceptions; exit 0 |

Other mods' exception types in the tour are unchanged, with one exception: `ArgumentOutOfRangeException` 48 to 60 (not investigated; the three fixes do not touch its path, and the count may come from other mods running further now that the KER throws are gone).

## Readouts checked (screenshots, `-harness editor-part-mods -mods-flight-computers`)

Run at 1600x900 with `PERIAPSIS_MODHOST_NATIVE_MODS=MechJeb2,KerbalEngineer`. The scenario's check failed only on the alarm clock window, because KerbalAlarmClock is not in this install's GameData; the KER readouts were drawn.

- **Flight, orbit (KER `DisplayStack` against MechJeb's Orbit Info, both on the Kerbal X on the pad):** apoapsis height 78.5 m against 78.5061 m; periapsis height -598,435.2 m against -598.435 km; time to periapsis 4m 36s against 4m 35.8s. Match.
- **Flight, delta-v (KER `DeltaV (Current/Total)`):** `0 m/s / 3,639 m/s`. Our stage stack (MechJeb-side panel) reads Stage 7 301 m/s, Stage 6 350, Stage 5 419, Stage 4 3015, Stage 2 2553, the others 0 (sum 6,638). **Not matched; open.** The current-stage value is 0 where our stage stack has a burnable top stage. The stand-in `currentStage` is mirrored from the sim (`NativeModuleProvider.cs`), so the cause is not yet found.
- **Editor (KER stage table, assembly building):** S2 Δv 2,553 m/s, S4 3,015, S5 419, S6 350, S7 301; the total 6,639 m/s. Our stage list shows "Stage 5 dV 2553" (the same stage as KER's S2) and "Total dV 6496 m/s": the stage matches, the total is 143 m/s (2.2 %) lower. Within the 10 % rule of AGENTS.md, but the difference is worth a look.
- **TWR:** KER S2 shows `0.96 (2.01)` and our stage list shows `TWR 1.7` for the same stage. KER's thrust 250 kN over its wet mass 15,245 kg gives 1.67, which is our number; the two columns use different masses and are not reconciled. **Not matched by definition; open.**

## Tests and builds

- `dotnet build Periapsis.sln --no-incremental`: 0 warnings, 0 errors (after the three fixes).
- `dotnet build godot/Periapsis.Godot.csproj --no-incremental`: 0 warnings, 0 errors (after the three fixes).
- Quick tier (`--filter "Tier!=Install&Tier!=Slow"`) with `PERIAPSIS_KSP_INSTALL` at the reference install: Data 1335 passed, ModHost.Native 134 passed, Sim 6188 passed and 1 skipped; 0 failed. The first quick-tier run used the modded install copy and failed 6 `ChuteWobble329Tests` (install-dependent, the copy is not the reference), so it was rerun against the reference install.

## Open

1. Flight delta-v: KER's current-stage value reads 0 m/s in flight where our stage stack has Stage 7 at 301 m/s (total 3,639 against 6,638). Not traced.
2. TWR convention: KER's `0.96 (2.01)` against our `1.7` for the same stage. Not traced.
3. Editor total delta-v: 6,639 (KER) against 6,496 (ours).
4. `ArgumentOutOfRangeException` count rose from 48 to 60 in the tour (not investigated).
