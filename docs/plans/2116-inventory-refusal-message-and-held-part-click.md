# 2116: a refused store says how much, and a part held on the cursor goes into a slot on a click

**Branch:** `2116-mod-part-into-container`. (The branch name is from the first report; the scope changed, see Problem.)

## Problem

Owner report, 2026-11-30, editor with KAS and KIS: moving the KAS GP-20 Pylon (`KAS.PortPylon`, packed volume 325) into a SEQ-9 container (limit 650) did nothing. The first reading was a mod-part cargo bug;
the owner then found it works, and the earlier failure was the way the part was moved. Four things came out of it:

1. A part clicked so it sits on the cursor (from the parts list, or picked off the craft), then a click on a slot of an open container window did nothing and said nothing. Only press-and-drag worked.
   The slot is a GUI button: it takes the click, so the placement controller's own left click (which commits a part in hand) never saw it.
2. The refusal text of a store that does not fit was the bare "not enough volume" / "too heavy for this container".
3. The part info card (the parts-list tile and the placed-part hover) listed no volume.

No mod-part storage change: a mod cargo part is read through the same `ModuleCargoPart` and `InventoryCatalogue` path as a stock one (not changed).

## Cause

1. `PartWindow` slot buttons ran a drop only through the drag handlers; a plain `Pressed` was wired for flight windows only, never for the editor.
2. `EditorInventory.RefusalText` carries no numbers.
3. `PartInfoLines.AddModule` had no case for `ModuleCargoPart` or `ModuleInventoryPart`.

## Change

- `PartWindow.HandDrop` (editor slot press) calls `EditorPartWindows.HandIntoSlot`: the held part (name from `EditorPlacementController.Hand`) goes through the same `editor.inv.addto:<slot>:<part>` action the drag runs, so the same rules and refusals apply
  (locked, slot taken by another item, volume, mass, no free slot). Stored: `VesselEditor` empties the hand (`Placement.Discard()`, which for a part picked off the craft leaves it gone from the craft) and notes "Stored in the container.". Refused: the reason goes to
  `InventoryRefused` (the status line, "Inventory: ...") and the part stays in hand. A held branch (more than one part, `EditorPlacementController.HandPartCount`) is refused with a sentence of its own (`#PERI_inv_r_branch`).
- `EditorInventory.AddRefusalText` is the one message of a refused add, for the drag, the list click and the held-part click: "Not enough volume: GP-20 Pylon needs 325 L, 180 L free", "Too heavy: X needs 40 kg, 10 kg left"; slot refusals keep the short words. Keys `#PERI_inv_r_volume_n`, `#PERI_inv_r_mass_n`, `#PERI_inv_r_branch` in all seven languages.
- `PartInfoLines`: a storable cargo part shows "Packed volume N L" and "Stackable N" when it stacks; a container shows "Inventory slots", "Volume limit N L" and "Mass limit N t" when set (keys `#PERI_pi_packed`, `_stackable`, `_slots`, `_vol_limit`, `_mass_limit`).

## Outcome

- Quick tier: Data 1393 passed, Sim 6278 passed, ModHost.Native 570 passed (8 skipped); `godot/Periapsis.Godot.csproj` builds with 0 warnings.
- New/changed tests: `InventoryEditorFlight447Tests` (volume message with numbers), `PartInfoLines554Tests` (cargo and container lines).
- Harness `-harness editor-inventory` (stock install, step 4b): `passed: true`, no failures. A catalogue kit in hand clicked on a slot holding a different item is refused ("that slot is taken"), stays in hand; a kit in hand clicked on a free slot is stored and the hand empties; the stored kit is dragged out again.
- Not checked: the GP-20 itself in the modded install (the harness uses stock items; the path is the same code).

## Open

- Picking a part off the craft and clicking a slot uses the same hand path (the part is detached from the craft when picked up; storing discards it, Escape/right click still restores it). Not run in the harness.
- Mass wording assumes the container's `massLimit` is in tonnes as the existing inventory code reads it.
