# Plan 2132: a KIS container's inventory in the editor (the SEQ-9's Inventory button, drop a part on KIS's window)

**Status:** implemented on branch `kis-editor-container` (from `experimental-native-modssupport` at da24a386), committed, not pushed, not merged. Owner pre-approved.

## Problem (owner playtest, full modded install, VAB)

The SEQ-9 Container Module (stock `cargoContainer`; KIS's `MM-StockParts.cfg` adds a `ModuleKISInventory`, maxVolume 650, 3 x 4 slots) showed only the stock inventory panel
("0 of 9 slots, volume 0 of 650"), and its "+ MODULES" section listed `ModuleKISInventory` but there was no way to open its inventory. The owner wants to put the KIS-only
pylon base (`kis_concreteBase1`, no `ModuleCargoPart`, which the stock grid correctly refuses) into it before launch.

## Causes

1. **The "650" is not KIS's.** The stock panel reads `ModuleInventoryPart.packedVolumeLimit` of the part's own config (`Squad/Parts/Cargo/CargoContainers/cargoContainer.cfg`:
   `InventorySlots = 9`, `packedVolumeLimit = 650`); KIS's `maxVolume = 650` is the same number on purpose. No code change; `InventoryData446Tests` now pins that a mod's inventory
   module never feeds the stock limit (negative control: a part with only the mod's module has no stock inventory).
2. **No button.** KIS's own part-menu entry is `ModuleKISInventory.ToggleInventoryEvent` (`[KSPEvent(guiActive, guiActiveEditor, ...)]`, label "Inventory"; probed with a
   throwaway test on the editor ship's part: `active=True, guiActiveEditor=True`). The editor part window showed DLL *fields* only (plan 1615/1616), never the modules' *events*,
   so the entry was never listed. (The flight window lists events since plan 1612.) The "+ MODULES" note ("not supported and stays inert", plan 663) is the data layer's text
   for a module it does not port; the native host runs the module (it is on the editor ship's stand-in part, started in the Editor state).
3. **No drop.** KIS's editor drag (`KISAddonPickup.OnDragReleased` over its window) reads the engine's selected part; our editor carries the part in the head's hand, so the
   release never reached KIS.

## Fix

- `sim/World/ExternalModules.cs`: `IExternalModuleProvider.EditorEvents(partId)`, `EditorInvokeEvent(partId, id)`, `EditorInventoryPartOfWindow(owner, windowId)`,
  `EditorPutIntoInventory(partId, item, out error)` (defaults: none / refused) and their static wrappers (the put merges the saved nodes into the craft's kept nodes as plan 1931's add does).
- `modhost/Runtime/NativeModuleProvider.cs`: the four methods on the **live** editor ship part (plan 1626's stand-in, not a throwaway one): events are those with
  `guiActiveEditor` (id = module position : `e` : name); the put asks the module what KIS's drop asks (`GetFreeSlot`, `VolumeAvailableFor(Part)`), then `AddItem(Part, 1, -1)`
  (first free slot; plan 1931's call) and returns the saved nodes. A window the player had open stays open when the part's saved state changes and its stand-in is rebuilt
  (`SupplyEditorCraft` reopens it with the module's own event), so the item shows in the open window.
- `sim/Presentation/PartWindowModel.Editor.cs` / `.Servos.cs`: the editor part window gets one button per provider editor event (`editor.ext.event:<id>`); a press runs the module's handler (the craft does not change).
- `godot/Scripts/Ui/ExternalGuiLayer.cs` (`HandDrop`), `godot/Scripts/Hub/Boot.ModScenes.cs`, `godot/Scripts/Editor/VesselEditor.cs` (`DropHandOnInventory`): a press on a mod window with a
  single part in hand goes to the container whose KIS window it is; taken (the part leaves the hand, kept nodes set, craft marked changed) or refused with a note ("Inventory: the inventory is full"), the part then stays in hand.
- Persistence is KIS's own: its `ModuleKISInventory` MODULE node with an `ITEM` node in the craft file (plan 1931); in flight the container's KIS inventory holds it.

## Tests

- `modhost/Tests/KisEditorContainerTests.cs` (Install tier, `PERIAPSIS_MOD_CORPUS`): the button is listed and opens KIS's window; refusals (unknown event, unknown part, a part with no inventory, a window id that is not the container's, another mod's window);
  the drop puts `kis_concreteBase1` in slot 0, the saved node carries `ITEM`, the rebuilt craft reads it back and the window is open again; a full container (12 slots) refuses the 13th.
- `tests/Periapsis.Sim.Tests/ExternalEditorItemTests.cs`: the part window row exists only with a provider, a press reaches it with the entry id and leaves the draft's version alone, a refusal comes back as the reason.
- `tests/Periapsis.Data.Tests/InventoryData446Tests.cs`: the stock volume is the stock module's own.
- Harness `-harness editor-part-mods -mods-kis-editor-ui 1` (`EditorCheck.ModParts.cs`): SEQ-9 on a probe core, Inventory button in the part window, press, KIS window, pylon base released on it, window still open, craft saved, launched, the flight container holds it. Pictures `kisui-1..3`.

## Open

- The EVA take-out of this particular item through KIS's window was not re-driven (plans 1953 to 1967 drive it for the wrench; the flight inventory holds the item).
- Only a single part in hand goes in (a branch or subassembly refuses); a part picked off the craft and released on the window is deleted from the craft and stored.
- A symmetry twin of the container is not given the item (the put is for the window's own part).

## Outcome (follow-up: window place, volume, mass)

Owner playtest: the KIS window jumped up and to the left when the item went in, and its volume stayed "0 L / 650 L". Causes and fixes:

- **Window place.** KIS's window id is the module's instance id, and the rebuilt craft has a new module, so the host's memory of the player's drag (kept per owner and window id) did not apply and the new window was placed at its first-show home. `SupplyEditorCraft` now reads the open window's place from the last pass before it removes the part and gives it to the new module's window id (`GuiRecorder.CarryPlace`), so the reopened window is drawn at the exact place (x, y; the size is the layout's and is unchanged). Without the carry the window returned to 0,50 (the test's negative control).
- **Volume.** KIS takes an item's volume from the bounds of `Mesh.CombineMeshes` of the part's meshes; our `CombineMeshes` set the vertices but not the bounds, so every part without a volume override measured 0 L. It recalculates the bounds now: the pylon base reads 409 L (0.9 x 0.5 x 0.9 m, as the original's bounds give).
- **Mass and cost.** Already right with KIS's own code: with one item the info box reads 450 kg and 300 cost (the container's 150 kg plus the item's 300 kg), and `PartScale` (the editor's and the launch's part mass) is 0.45 t against 0.15 t without it. A 750 kg reading is the container with two such items.
- Tests: `KisEditorContainerTests.The_reopened_window_keeps_its_rect_and_shows_the_items_volume_and_mass` (window dragged, item dropped, rect equal; volume 0 before and 380 to 420 L after; mass and cost; `PartScale` with and without the item); harness `-mods-kis-editor-ui 1` drags the window and checks the rect and the volume text after the rebuild.
