# 1956: KIS drop of a carried item through the inventory menu

**Status:** not done. The menu's Drop cannot be reached from a container's item, and the carrying path (a kerbal's inventory) needs an EVA kerbal as part of the harness scene, which the `-mods-kis-gui` flight does not have. The 10 s landing and the plan 1951 surface reading for the wrench and the craft are not measured. Branch `1956-kis-carried-item-drop`, committed, not pushed.

## Goal

The harness drops a KIS item the way a player does, through the inventory window's context menu, and the dropped wrench comes to rest on the pad deck. Plan 1953 got as far as opening the item's menu; this plan finds what the menu offers for an item the player can drop.

## What the IL shows (diagnostic, `modhost/Tests/KisInventoryGuiIlTests.cs`)

Two new diagnostic facts were added to `KisInventoryGuiIlTests`: `Kis_carried_item_path_calls` (every method of the inventory, item and pick-up that touches equip, carry or drag members, with its calls and fields) and `Kis_method_control_flow` (an instruction walk of the named methods, selected by the `PERIAPSIS_IL_METHODS` variable, with calls and fields by name and branches by target).

`ModuleKISInventory.GuiContextMenu`, read from the branch structure:

- The menu is drawn for a `contextItem` that is not null. Its **Equip** button (`EquipItemContextBtn`, `KIS_Item.Equip`) needs three things: the item's `equipable` flag, the item's quantity equal to 1, and the **inventory's own `invType` equal to 2**. A further check requires the active vessel's part vessel to be the inventory's vessel. A container's inventory is not `invType` 2, so Equip is never offered for a container's item. This is why 1953's run 3 read "No action".
- The **Drop** button (`DropCarriedItemContextBtn`, `KIS_Item.Drop`) needs the item's `carriable` flag and the **inventory's `invType` equal to 2**. It does not test the item's carried state. The plan 1953 note "Drop only for a carried item" is therefore approximate: Drop is offered for a carriable item in a kerbal-type inventory.
- Unequip is offered for an equipped item. Split needs a quantity above 1. Use needs `usableFrom*` flags for the inventory type.
- `GuiHandleUsedSlot` draws the carried and equipped captions (`CarriedItemContextCaption`, `EquippedItemContextCaption`) and a left mouse down on a slot calls `KISAddonPickup.Pickup` (the drag), so a left press starts a drag, not a menu.
- `invType` is not in any KIS part config (`GameData/KIS`); it is set by the module's code. The stock-part patch (`Patches/MM-StockParts.cfg`) gives inventories to cargo and solar parts, not to kerbals.

## What this means for the harness

The player path for dropping a container's wrench through the menu is therefore:

1. The wrench must be in an inventory whose `invType` is 2 (a kerbal's inventory). The only route from a container to a kerbal's inventory in KIS's own GUI is the drag (left press on the slot, release over the kerbal's slot), which the stand-in already answers (the press path of plan 1953) but whose release, `KISAddonPickup.OnDragReleased`, starts a placement pointer when the release is not over an inventory.
2. The kerbal must be the scene's kerbal on EVA, so that the kerbal's inventory exists and is drawn. The `eva` harness scenario (`godot/Scripts/Harness/Eva/`) has a kerbal outside a craft, but it is not combined with the `-mods-kis-gui` container flight, and this plan did not verify that the EVA kerbal carries a KIS inventory in the stand-in.
3. Then the menu's Drop on the kerbal's slot calls `KIS_Item.Drop`, which reads the item's EVA transform (`KisFlightDrop` already sets one from the container part when it is missing; from a kerbal it would be the kerbal's own).

Equip (the carry in the hand) is not an option from the container, and it additionally needs the active vessel to be the inventory's vessel.

## Not done, and why

- No Godot run was made for this plan. Plan 1953's run 3 already shows the container's "No action" reading, and the IL shows the gate that produces it, so a run would only reproduce that. The landing and surface measurements need a dropped part, which needs step 1 or 2 above.
- No stand-in gap was found and fixed. The press path (plan 1953) and the stand-in's kerbal inventory are the two places a fix would go; the second is unverified.

## Next steps

1. Decide the carrier: an EVA kerbal in the `-mods-kis-gui` scene (combine the `eva` scenario's kerbal with the KIS container flight), or the drag path into a kerbal's inventory (`KISAddonPickup.OnDragReleased` and the placement pointer).
2. Verify the EVA kerbal has a KIS inventory with `invType` 2 in the stand-in (an IL-free read of the module's fields in the harness), before writing the harness step.
3. Then drop from the kerbal's slot through the menu (the `-mods-kis-gui` loop already finds a Drop button by its caption), and read the 10 s landing and the plan 1951 "above surface" line for the wrench (expected about 0 m) and the craft (about 1.6 m).

## Checks

- `dotnet build modhost/Tests/Periapsis.ModHost.Native.Tests.csproj --no-incremental`: 0 warnings, 0 errors.
- `Kis_carried_item_path_calls` and `Kis_method_control_flow` (diagnostics, `[KisCorpusFact]`): pass with the install's KIS DLL.
