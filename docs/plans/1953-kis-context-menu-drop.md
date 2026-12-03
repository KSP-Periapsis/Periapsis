# 1953: KIS item drop through the inventory's own context menu

**Status:** partly done. The GUI right click reaches KIS's inventory and opens its item menu through the mod's own code. The menu does not offer Drop for an item that sits in a container, so the drop itself is not yet driven; the pad-deck landing check and the plan 1951 surface reading for the wrench are not measured. Branch `1953-kis-context-menu-drop`, committed, not pushed.

## Problem

Plans 1934, 1937, 1942 and 1943 drive a KIS item drop from the harness by calling `KIS_Item.Drop(Part)` directly (`-mods-kis-drop`). This plan makes the harness press the player's path instead: the inventory window, a right click on the item's slot, the menu's Drop; then the same check as plan 1943 (the item comes to rest on the pad deck).

## IL token scan of KIS's inventory GUI (done, `modhost/Tests/KisInventoryGuiIlTests.cs`, a diagnostic)

- `ModuleKISInventory.OnGUI` calls `GUILayout.Window` (the inventory window, title `ContainerInventoryWindowTitle`), and the item menu is a second `GUILayout.Window` (title `ItemActionMenuWindowTitle`, "Action").
- The inventory's window function `GuiMain` calls `GuiInventory`, which calls `GuiHandleUsedSlot` and `GuiHandleEmptySlot`. Both read `Event.current` (`get_type`, `get_button`, `get_mousePosition`): a slot is a rectangle hit test on the event, not a `GUI.Button`. `GuiHandleUsedSlot` also draws the icon (`GUI.DrawTexture`) and a label.
- `GuiContextMenu` calls `GUILayout.Button` for the menu's options and `KIS_Item.Drop`/`KIS_Item.Use`; its captions are the fields `DropCarriedItemContextBtn`, `EquipItemContextBtn`, `SplitItemsContextBtn`, `UnequipItemContextMenuBtn`, and `NoActionItemContextMsg` (shown when there is nothing to offer).

## Mod host gap fixed: a mouse press reaches a window's controls

The stand-in GUI answered only clicks on keys. A slot's hit test reads `Event.current`, which the stand-in never set to a mouse down.

- `sim/World/ExternalGui.cs`: `ExternalGuiInputKind.Press` (window-local A, B; `Mouse` 0 left, 1 right; `Text` "up" for a mouse up). `ExternalGuiInput` gains an optional `Mouse`.
- `modhost/Stubs/UnityEngine.IMGUIModule/GuiRecorder.cs`: `Press` queues it; the window that matches (owner and window id) sees it as `Event.current` (`MouseDown` or `MouseUp`, button, window-local position) for its function, then `Repaint`. A press no window took is dropped at the end of the pass.
- `modhost/Runtime/NativeModuleProvider.cs` `GuiInput`: the `Press` case.
- Test: `modhost/Tests/GuiPressTests.cs` (2 tests, pass): the press is the event of the window it names and of no other; an untaken press is dropped.

## Harness (`godot/Scripts/Harness/Editor/EditorCheck.ModParts.cs`, `-mods-kis-gui` with `-mods-kis-drop <slot>`)

The inventory is opened with its toggle, its drop is armed (the EVA transform every container item needs, and the load hook that makes the dropped part), then each textured slot of the inventory window (in reading order, up to 12) gets a right button down and up, and the window is read for a button with the menu's caption. If one appears, it is clicked; `KisFlightGuiDropDone` takes the part KIS made. The rest (the 10 s read-back, the pad check, the close-up) is shared with the direct drop. `KisFlightContextFields` and the "elements after candidate 0" line are diagnostics.

`KisFlightOpenWindow`, `KisFlightArmGuiDrop`, `KisFlightGuiDropDone`, `KisFlightInventoryText`, `KisFlightContextFields` are in `modhost/Runtime/NativeModuleProvider.KisFlight.cs`.

## Measurements (harness, install `KSP-modtest`, the 1891 list plus KIS, `PERIAPSIS_MODHOST_NATIVE=1`, `--max-fps 30 --audio-driver Dummy`, `PERIAPSIS_QUALITY=0`, fresh saves per run)

Runs 1 to 3 in `C:\tmp\p1953-runs` (deleted before the hand-back).

| run | what changed | result |
|---|---|---|
| 1 | first GUI path (down only) | refused: no Drop button after right clicks on 3 slot candidates |
| 2 | a mouse up after each mouse down | the same refusal; a window "Action" (1 element) appears after candidate 0 |
| 3 | state and element diagnostics | the "Action" window reads "No action" (KIS's `NoActionItemContextMsg`); `contextItem` = `KIS_wrench`, `contextClick` = False |

What run 3 shows: the right click on the wrench's slot does open KIS's item menu, through the stand-in (the Press path works). KIS then offers no action for an item that sits in the container, so no Drop button is drawn. The item's own menu options (Equip, Use, Split, Drop) need the item to be carried by the kerbal, which the harness does not do.

Not measured: the 10 s landing on the pad deck, and the plan 1951 surface line for the wrench and the craft. The run had no dropped part (`close-up: no sim vessel named last-dropped`), so the close-up block that prints the surface reading for every vessel was not reached. The loop itself is in place (`surface check, vessel <i>`).

Exceptions: the digest counted one, a MechJeb `DrawGUI` null reference (MechJeb is out of scope for this plan). No KIS exception.

## Next steps

1. Find the carried-item path the menu offers Drop on: either equip the wrench to the kerbal through the same menu (`EquipItemContextBtn`), then right click the carried-item slot (`CarriedItemContextCaption`), or drive the drag-out path (`KISAddonPickup.Drop` from `OnDragReleased`). Decide from an IL scan of `ModuleKISInventory`'s equip path, not from guesses.
2. Rerun `-mods-kis-gui` and read the 10 s landing and the surface lines for the wrench and the craft.

## Checks

- `dotnet build Periapsis.sln --no-incremental`: 0 warnings, 0 errors.
- `dotnet build godot/Periapsis.Godot.csproj --no-incremental`: 0 warnings, 0 errors.
- Quick tier: 372 + 1347 + 6214 passed in the three projects. One Sim timing test (`SolarPanelShadeTests`, "well under a millisecond") failed once while the harness ran beside it and passed when run alone (22 of 22).
- `GuiPressTests` (2) and `KisInventoryFromDllTests` (2), `ProtoPartSnapshotLoadTests`, `KisInventoryGuiIlTests` (diagnostic): pass.
