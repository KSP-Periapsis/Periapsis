# Plan 2137: KIS container accepts items beyond its volume cap

**Branch:** `2137-kis-volume-limit` (on `experimental-native-modssupport`). **Status:** implemented, committed, not pushed.

## Problem

The owner's SEQ-9 container (Kerbal Inventory System, `cargoContainer`, cap 650 L) showed `Volume: 2,456 L / 650 L`. KIS's own
DLL refuses an item that does not fit, so the native host let items in that KIS would refuse.

## Root cause (measured)

KIS declares its volume rule as a non-public method, `ModuleKISInventory.VolumeAvailableFor(Part)` (and `VolumeAvailableFor(KIS_Item)`).
The host looked it up with `BindingFlags.Public` only, so the lookup returned null. Every check of the form
`GetMethod(...)?.Invoke(...) is false` then never fired, and the refusal went through to `AddItem`.

Several host paths also call `AddItem(Part, int, int)` with no check at all.

Probe on the install (`PERIAPSIS_MOD_CORPUS=KSP-modtest`, cargo container in flight, `KisInventoryFromDllTests.PROBE_volume_measure`, since removed):

| Measurement | Value |
|---|---|
| Public-only `VolumeAvailableFor` lookup | null (not found) |
| Non-public lookup, `VolumeAvailableFor(RadialDrill)` | `False` (KIS refuses) |
| Non-public lookup, `VolumeAvailableFor(kis_concreteBase1)` | `True` |
| Plain `AddItem(RadialDrill)` into the 650 L container | accepted: contents 2,637.4 L of 650 L |

The host paths that called `AddItem` with no volume check: `EditorAddItem` (the editor's default-item add),
`KisFlightGiveItem` (a flight item moved in from another container), `AddToKisInventory` (a person's backpack), and the editor
drop `EditorPutIntoInventory`, whose check was the silently skipped one.

The earlier comment on `AddToKisInventory` said KIS's own add "checks the slots but not the volume cap". That is correct
for `AddItem` itself, but KIS's volume rule exists and the host had not been asking it.

## Fix

- `NativeModuleProvider.KisVolumeAllows(PartModule inventory, Part prefab)` (`NativeModuleProvider.WorldChanges.cs`): calls
  KIS's own `VolumeAvailableFor(Part)` with `Public | NonPublic | Instance`. A module without the rule refuses (fails closed).
- Every host add of an item asks it first: `AddToKisInventory`, `EditorPutIntoInventory`, `EditorAddItem`, `KisFlightGiveItem`.
- `AddToKisInventory` keeps its existing post-add total check as a backstop (the carriable-part rule of plan 2119 is unchanged).
- `RestoreItem` (putting back an item that was just taken out of its slot) is not changed: it refills space the item already had.

No hand-written volume rule is added: the cap and the item volume are KIS's.

## Outcome

Tests (all in `modhost/Tests/KisInventoryFromDllTests.cs`, install tier, `PERIAPSIS_MOD_CORPUS`):

- `Kis_container_refuses_an_item_over_its_cap_by_kis_own_rule_and_the_bypass_shows_the_overfill` (new): KIS's rule refuses the drill
  and takes the base; the host's add refuses the drill with the contents at 0 L; the negative control is a plain `AddItem`, which puts
  the drill in and reaches 2,637 L of 650 L.
- The existing 18 KIS inventory and editor container tests still pass (`Kis_backpack_takes_the_carriable_pylon...`,
  `Kis_backpack_takes_a_stock_item...`, `A_full_inventory_refuses_the_dropped_part`, the reopened-window volume test).

Before and after, on the cargo container's volume read through the host:

| | Before | After |
|---|---|---|
| Drill (2,637 L) into 650 L container | accepted, 2,637 L / 650 L | refused, 0 / 650 L |
| Base (~400 L) into empty container | accepted | accepted |

Quick tier (`dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`): Data 1395 passed, ModHost 643 passed (8 skipped),
Sim 6342 passed (1 skipped), 0 failed.

Build, `--no-incremental`: `Periapsis.sln` 0 warnings, 0 errors; `godot/Periapsis.Godot.csproj` 0 warnings, 0 errors.

Harness: `-harness loaded-idle -load-game modtest` on a copy of the owner's `modtest` save (`C:/tmp/w2137-saves/modtest`), with the
KIS cut list, `--max-fps 30`, `--audio-driver Dummy`, temp saves and settings. Load 47.6 s, 523 frames, 0 failures, 0 slowed frames,
0 frames over 50 ms, working set 5,938 MiB. It shows the load runs with the fix; it does not read the container's volume, so it is not
a before/after measure of the cap. Picture: `C:/tmp/w2137-run1/loaded-idle.png`, report `C:/tmp/w2137-run1/loaded-idle.json`.

## Not done

- The save the owner made already holds the overfilled contents (2,456 L). The fix stops new items going over the cap; it does not
  remove items already in the save. Those stay until the owner removes them.
- The item icons are drawn as plain grey shapes. Hypothesis, not measured: KIS's item icon is a render of the part's meshes by our
  camera rasteriser (`UnityEngine.CameraRaster`), and the rendering does not bind the part's textures, so every item shows as a flat
  silhouette. Verifying that needs a render of one item with and without its material texture. Not changed in this plan.
- The probe test used to measure this (`PROBE_volume_measure`) was removed before the commit.
