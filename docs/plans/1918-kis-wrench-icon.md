# 1918: KIS wrench icon (slot 0 draws nothing)

**Status:** done for the harness. The cause is in the harness's item placement, not in the mod host or the wrench. The harness now places items from slot 1; with that, all three items draw. Committed on `1918-kis-wrench-icon` (from `origin/experimental-native-modssupport`), not pushed, not merged.

## What was asked

In the KIS inventory (plans 1901 and 1914), slot 0 (`KIS_wrench`) drew no icon: no icon camera rendered for it and no wrench renderer sat on layer 22. Find why the wrench's icon is never built or drawn and fix it in `modhost/`.

## Finding: it is slot 0, not the wrench

Harness: `-harness editor-part-mods -mods-part-sweep 1 -mods-part-list KIS_Container2 -mods-kis-items <order>`, native host on, `PERIAPSIS_MODHOST_NATIVE_MODS` and `-mods` set to the same 58 GameData folders of `KSP-modtest` (all but `Squad` and `SquadExpansion`; the list is recorded here, plan 1914 said 57), `--max-fps 30 --audio-driver Dummy`, fresh `-saves` and `-content-settings` per run.

| run | order | result |
|---|---|---|
| 1 | wrench, screwdriver, guide | slot 0 (wrench) empty; slots 1 and 2 drawn |
| 2 | guide, screwdriver, wrench | slot 0 (guide) empty; the wrench in slot 2 drawn (brightness 0.84) |
| 3 | wrench, screwdriver, guide (diagnostic) | the slot-0 item is not in the inventory's `items` dictionary at all (keys 1 and 2 only), in either of the two inventories |
| 4 | same, key log after each move | `MoveItem(…, 0)` leaves the dictionary empty; `MoveItem(…, 1)` and `(…, 2)` store their items |
| 5 | same, `GetFreeSlot()` before and after each move | `GetFreeSlot()` is 0 throughout, so KIS thinks slot 0 is free and 0-based |
| 6 (final) | wrench, screwdriver, guide placed at slots 1, 2, 3 | 4 textures, 4 with pixels, 3 slots with a texture (slots 1, 2, 3), brightness 0.84, 0.89, 0.80 |

So an item placed at key 0 is lost in the inventory, whatever the item is. The wrench is not special.

## Cause: KIS `MoveItem` with a target of 0, on a harness-built item

Token walk of `KIS.ModuleKISInventory.MoveItem` (IL metadata and opcodes only, no decompiler output; a scratch reader outside the repo, `C:\tmp\p1918-runs\iltok`):

```
ldarg.0 ldfld inventory; stloc.0          // old = item.inventory
callvirt KIS_Item::OnMove(old, new)
ldarg.0 callvirt KIS_Item::get_slot; stloc.1   // oldSlot = item.slot
ldarg.1 ldfld items; ldarg.2 ldarg.0 callvirt Dictionary::Add        // new.items.Add(slot, item)
ldarg.0 ldfld inventory ldfld items ldloc.1 callvirt Dictionary::Remove   // old.items.Remove(oldSlot)
...
```

`MoveItem` first adds the item at the target slot, then removes the item's old slot from its old inventory. The harness builds the item through `KIS_Item`'s constructor with the target inventory, so `item.inventory` already is the target inventory, and a new item's slot is 0. A move to slot 0 therefore adds key 0 and removes key 0 from the same dictionary. For slots 1 and up the removal of key 0 finds nothing, so the item stays.

No stand-in is at fault: the dictionary is the runtime's own `Dictionary<int, KIS_Item>`, and `GetFreeSlot` agrees that slot 0 is free.

## Fix

`godot/Scripts/Harness/Editor/EditorCheck.ModParts.cs`: the harness places item *k* at slot *k + 1* (a comment says why). Only the harness's `DebugAddKisItems` path is changed; the mod host is unchanged. The harness-only path of plan 1901 is the one that builds the item this way; the game's own pick-up path was not exercised, and it may not construct its items with the target inventory already set [H].

Diagnostics made for this plan were removed again before the commit (the viewer dump, the key-log and `GetFreeSlot` notes).

## Open

- Whether the game's own placement can hit the same loss at slot 0 is not measured. It depends on how KIS builds an item before `MoveItem` in the game; that needs a shipped-game reading.
- The icon framing and the small size of the items are unchanged (plan 1914).

## Checks

- `dotnet build godot/Periapsis.Godot.csproj --no-incremental`: 0 warnings, 0 errors (after the diagnostics were removed).
- Targeted test: none. The change is in a harness placement loop that needs the KIS install and a running editor; run 6 is the check (`kisInventory` above, screenshot `<scratchpad>/p1918-kis.png`).
- Quick tier (`dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`, `PERIAPSIS_KSP_INSTALL` set): see the report.
