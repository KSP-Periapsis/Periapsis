# 1970: KIS release drops the wrench (placement click and aim)

**Status:** partly done, **the drop is not reached in a harness run**. Branch `1970-kis-release-drop-fires` (from `origin/experimental-native-modssupport`), committed, not pushed. Follow-up of plan 1967.

## Goal

Plan 1967 made the stand-in Input report the mouse button, and `-mods-kis-gui` releases the wrench over open ground, but KIS keeps it in hand. This plan finds why KIS does not drop it, fixes the stand-in, and measures the landing (1943), the pick-back (1937) and the craft's surface height (1951).

## What the IL shows (KIS's own code, read from IL tokens only)

`KISAddonPickup.Update` (flight):
- The release branch runs only when `KISAddonPickup.draggedPart` is non-null and `Input.GetMouseButtonUp(0)` is true. A release in the same frame as a part click is postponed (`KISAddonCursor.partClickedFrame`).
- `OnDragReleased` tries `TryPutDraggedPartIntoInventory` (needs a hovered part; false for a world release), then calls `KISAddonPickup.Drop(item)`.
- `KISAddonPickup.Drop` does not drop the item at once. It runs `CheckMass`/`CheckItemMass` and then `KISAddonPointer.StartPointer`. The item is put down by a second click where the pointer's ray meets the ground (`OnPointerClick` in `UpdatePointer`), with a distance check from the kerbal.
- `UpdateHoverDetect` casts `Camera.ScreenPointToRay(Input.mousePosition)` through `Physics.Raycast`.
- `KISAddonPickup.Pickup(item)` sets `draggedPart` from `availablePart.partPrefab`. The stand-in sets the prefab when an item is added to an inventory, so the `draggedPart` gate should pass (not verified at runtime).

So the world release starts placement; it does not drop. "Keeps it in hand" was the placement phase.

## Cause in the stand-in

The stand-in's `Camera.main` and the flight camera's `mainCamera` stay at the world origin (`Camera.Pos` reads `transform.position`, never set by the flight). `Physics.PeriapsisGround` (`NativeModuleProvider.CastAtGround`) answers only for a ray that reaches the ground plane under the nearest vessel, so a ray from the origin misses the pad.

## Changes (uncommitted until the commit below)

- `modhost/Runtime/NativeModuleProvider.KisFlight.cs`: `PlacementCameraPose` (pure: one metre above the point, looking down the local vertical) and `KisFlightAimPlacement` (sets `Camera.main` and the flight camera to that pose; returns the screen centre).
- `godot/Scripts/Harness/Editor/EditorCheck.ModParts.cs` (`-mods-kis-gui`): after the world release, `KisFlightAimPlacement` and a centre press with no window (the second click), then 0.5 s, then `KisFlightGuiDropDone` and the 10 s read-back. The GUI path takes the sweep's 1500 s budget.
- `modhost/Tests/InputMouseTests.cs`: `Placement_camera_is_one_metre_above_the_part_and_looks_down_the_local_vertical` (the pose and the zero-vertical fallback).

## Harness runs (`-mods-kis-gui`, install `KSP-modtest` read only, the standard `-mods` list of `modhost/README.md`, `PERIAPSIS_MODHOST_NATIVE=1`, `PERIAPSIS_QUALITY=0`, `--max-fps 30 --audio-driver Dummy`, fresh `-saves`/`-content-settings` under the run folder)

| run | change | result |
|---|---|---|
| r1 | baseline (plan 1967 code) | stopped at **step 1965 of 1969**, 193 s into that step; "did not finish in time" (the stall limit was 90 s, `EditorCheck.cs`) |
| r2 | placement click added, GUI budget 1500 s | same stop, step 1965, 193 s |
| r3 | as r2, `-harness-stall 900` (`PERIAPSIS_HARNESS_STALL_S=900`) | no stop line; still in step 1965 when stopped by hand after about 15 min; no report |

So the slow step is **1965 of 1969**, after the sweep's last screenshot (`editor-part-mods-stack.png`). The step blocks for more than 15 minutes (not a budget overrun, not measured to its end). Nothing in the log names the call it is blocked in. Step 1965's identity was not found.

Consequence: the second click, the drop, the 10 s landing, the pick-back and the surface height were **not reached**. No measurements.

Also seen, not chased: `PartDatabase.cfg not loaded from KSP-modtest` ("most parts will have no drag data") and many mod exceptions during load.

## Not done

- Identify harness step 1965 and what blocks it (a call in the sweep's last steps, or the report write).
- Confirm at runtime that the centre press places the wrench on the pad through `OnPointerClick`.
- Measure: 1943 landing (the wrench rests on the pad deck after 10 s), 1937 pick-back, 1951 height (root against the lowest part; hypothesis: the root sits about 0.6 m above it).

## Checks

- `dotnet build Periapsis.sln --no-incremental`: 0 warnings, 0 errors.
- `dotnet build godot/Periapsis.Godot.csproj --no-incremental`: 0 warnings, 0 errors.
- Quick tier (`dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`): ModHost 403 passed (7 skipped), Data 1347 passed, Sim 6216 passed (1 skipped); 0 failed.
- `InputMouseTests`: 3 of 3 passed.
- Full modhost suite with `PERIAPSIS_MOD_CORPUS`: not run in this plan.
