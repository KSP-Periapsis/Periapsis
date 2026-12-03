# 2146-kis-grab-into-slot.md — A part grabbed from the ground with G goes into a crew slot it is released over

**Status:** DONE for hold-and-drag (the G grab carried to a slot and released there). The click-then-click form is stock KIS behaviour and is not changed (see Open).
**Branch:** `2146-kis-grab-into-slot` (from `experimental-native-modssupport`)
**From:** owner report on plan 2139: G-grab an item (screwdriver) from the ground, click a free slot in an open KIS window, KIS says "too far away".

## Cause

Two separate things were measured.

1. **The release over a window never reached the mod (the fix).** KIS puts a carried part into a slot in `ModuleKISInventory.GuiHandleEmptySlot`, which
   needs an IMGUI `MouseUp` (button 0) inside the slot's rect with `KISAddonPickup.draggedPart` set. The head's `ExternalGuiLayer.ReleasePress` sent that
   up only when the press had been sent to a mod window (`_pressSent`). A press that began in the world (the G grab on the ground part) was never sent, and
   the viewport routes a release to the control that took the press, so nothing reached the layer's `_GuiInput` either. The engine's GUI sees every mouse
   up wherever the press began. So the up over the slot was lost, `WaitAndStopDrag` cleared `draggedPart` one fixed update later, and the item was never put
   in. Measured (run14, before): part in hand set while held, then `guiPressLog` empty, person items empty.
2. **A click, not a drag, starts KIS's placement pointer (not changed).** A G press and release on the part is a press then a release in later frames:
   `KISAddonPickup.Update` calls `OnDragReleased`, `hoverInventoryGui()` is false in the world, so KIS `Drop`s the carried part into its placement pointer
   and clears `draggedPart` (IL of `OnDragReleased`, `Drop`). `KISAddonPointer.UpdatePointer` has no over-GUI test: the press on the slot is a placement
   click, 6.035 m from the person, and KIS prints "Too far from target: 6.035m > 3.00m". The IL of `UpdateKey`, `UpdatePointer`, `UpdateHoverDetect`,
   `StartPointer`, `LockUI` (it takes the `KISpointer` input lock only) and `OnGUI` was read; nothing in them ignores a press over a window, and with
   `draggedPart` cleared the slot's `GuiHandleEmptySlot` could not take the item on the following up either. The host returns what Unity returns here
   (`Input.GetMouseButtonDown` true over a window), so this is KIS's own logic, not a host difference.

## Fix

`godot/Scripts/Ui/ExternalGuiLayer.cs` `_Input`: a left button up with no press sent by the layer, over a (non-screen) mod window, is sent to the mod as a
mouse up in that window (the same `ExternalGuiInput` a sent press's release uses). A press the layer sent still releases through `_GuiInput`/`ReleasePress`
(no double send). Only a window takes it: a release elsewhere reaches the mods' Update through the physical buttons (plan 2139).

No change to KIS and no per-mod port.

## Harness

`-harness kis-drop -kis-sequence grab [-kis-hold 1]` (`godot/Scripts/Harness/Flight/KisDropCheck.cs`): the item leaves the container with KIS's own Drop, is
put on the ground 1.2 m beside the person (`KisFlightMoveDropped`; KIS had made it inside the container, so the container hid it from the hover), G is held with
the pointer on it (a pixel whose ray meets its thin collider, `KisFlightDroppedScreenPoint`), the button is pressed (G still held), and with `-kis-hold`
kept down while the pointer glides to the person's first slot and is released there. Without `-kis-hold` the press is released on the item and the
pointer then clicks the slot (the click form). `-kis-sequence ground` is the same end state reached by dragging out of the container and releasing on the
ground. `KisFlightHoverWhy` and `-kis-il "Type::Method;..."` are diagnostics (the IL reader of plan 2139).

Two harness errors found on the way, not product bugs: the "over a window" test counted KIS's screen-wide cursor window (1000000 x 1000000) so the head
reported the pointer over UI everywhere and no ray was cast; and G was released before the press.

## Results (install `KSP-modtest`, read only; `PERIAPSIS_MODHOST_NATIVE=1`, `--max-fps 30 --audio-driver Dummy`, fresh `-saves`)

| Run | Sequence | Part in hand while held | Person items after | Messages | `guiPressLog` |
|---|---|---|---|---|---|
| run14 (before) | grab + hold | set | empty | none | empty (no up reached the mod) |
| run16 (after) | grab + hold | set | `0=KIS_electricScrewdriver` | none | `up button 0 window ... before [part in hand set]` |
| run17 | grab, click, click slot | none (pointer running) | empty | `Too far from target: 6.035m > 3.00m` | down/up on the person's window |

Run folders: `C:\tmp\p2146\run14`, `run16`, `run17` (`1-windows.png`, `1b-ground.png`, `2-before-place.png`, `3-after-release.png`, `kis-drop.json`).

## Follow-up (click then click, owner's flow with a KAS socket on the ground)

`modhost/Runtime/NativeModuleProvider.KisCarryClick.cs`: a left press on a mod window while KIS's placement pointer carries a grabbed part stops the pointer
(KIS's own `StopPointer`) and picks the part up again (KIS's own `Pickup(Part)`, so its drag icon and lock are set), so the release after it is a hold-and-drag
release and the window's slot handler stores the part, with KIS's own volume and mass rules. Without it the press was a placement click and the slot found no
dragged part. A click off every window is unchanged (the pointer places the part). Test: `KisCarryClickTests` (fails with the call removed at "the press on the
window went to KIS's placement pointer"). Harness: `-harness kis-drop -kis-sequence grab -kis-source person -kis-item KAS.JS1 -kis-pitch 22` (`-kis-target ground`
for the world click). Two host faults found on the way, both the dotted/underscore name of a KAS part (`KAS.JS1` is listed as `KAS_JS1`): the harness's give
found no prefab, and the listed entry got no icon prefab, so opening an inventory holding a KAS part threw in KIS's icon viewer.

## Open

- Click then click (run17) still ends in KIS's placement pointer and "Too far from target". That follows from KIS's own `OnDragReleased` and
  `UpdatePointer` (above). Making a click over a window go to a slot would take a change to what KIS does with a carried part, which this host does not
  do. If the owner's flow is a click and not a hold, say so and decide whether the host should stop delivering a press over a mod window to the mods'
  Update (that would end the placement click but still leave the slot unable to take the item, because `draggedPart` is already cleared).
