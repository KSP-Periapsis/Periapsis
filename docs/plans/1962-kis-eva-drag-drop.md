# 1962: the KIS player drop path for an EVA kerbal (drag, release, menu)

**Status:** the drag and the release into a kerbal's inventory work through KIS's own GUI. The menu's Drop is not offered for the wrench: KIS offers Drop only for a carriable item, and the wrench is not one. The wrench is dropped through KIS's own `KIS_Item.Drop` call instead (the call the menu's Drop makes), and the landing and surface numbers are measured. Branch `1962-kis-eva-drag-drop` (from `origin/experimental-native-modssupport`), committed, not pushed.

## Goal

Plan 1959 gave an EVA kerbal a KIS inventory of `invType` 2 and a Drop caption, and the GUI drop was refused at the window step. This plan drives the player's path through KIS's GUI: a left press on a container's slot (KIS's pick-up), a left release over an empty slot of the kerbal's window, then the kerbal's menu. It then measures the drop's landing (plan 1943: the item rests on the pad deck after 10 s) and the plan 1951 surface lines.

## What the IL says (install `KSP-modtest`, read only)

- **Pick-up.** A left button down on a used slot calls `KISAddonPickup.Pickup(item)`, which sets the statics `draggedItem` and `draggedPart` (the item's part prefab).
- **Release over a slot.** `ModuleKISInventory.GuiHandleEmptySlot` acts on a `MouseUp` with button 0 inside an empty slot's rectangle while `draggedPart` is set, and calls `PutDraggedItemIntoEmptySlot`. That method needs `invType == 2` (a kerbal), flight, and a `ModuleKISItem` on the dragged part; it then moves the dragged item into the slot (`MoveItem`).
- **Release in flight.** `KISAddonPickup.Update` sends the release (`OnDragReleased`) only on `Input.GetMouseButtonUp`, which the stand-in never reports. So the drop into a slot goes through the window's own `MouseUp`, and the statics stay set afterwards (cleared here, see below).
- **Window id.** `ModuleKISInventory.OnGUI` draws its window with `Object.GetInstanceID()` of the module, so the container's and the kerbal's windows are told apart by it.
- **Drop in the menu.** `GuiContextMenu` shows Drop only when the item's `carriable` flag is set and the inventory's `invType` is 2. `Kis_carriable_writers` (new diagnostic, install tier) finds one writer of `carriable` in the whole KIS assembly: `KIS_Item.SetPrefabModule`, which copies the prefab module's flag. Nothing in KIS sets it on a part's module, so it comes from config only. The wrench's config (`GameData/KIS/Parts/wrench/part.cfg`) sets none, so the wrench is not carriable. This is KIS's rule, not a stand-in gap. The carriable configs in the install are `container1` and `concreteBase1`.

## Stand-in gaps fixed

1. **The kerbal's window never drew: `GuiMain` threw.** For an `invType` 2 inventory `GuiMain` reads `get_kerbalModule().helmetTransform`. The stand-in kerbal part had no `KerbalEVA` module, so `kerbalModule` was null and the window function threw on every frame. The stock config names `MODULE { name = KerbalEVA }`, but the native provider runs only DLL modules (`ResolveModule`), so it was skipped. Fix (`modhost/Runtime/NativeModuleProvider.cs`, `CreatePart`): for a `kerbalEVA` part with `ModuleKISInventory` resolvable (KIS loaded), `StandInStockModules` gets `KerbalEVA`, so the stock module runs as the stub class (`helmetTransform` null: no helmet). No other part changes.
2. **The kerbal's window has no textured slots.** An empty kerbal slot draws a 50 x 50 `Box` and no texture (the container's slots draw an item's icon texture). The harness's slot finder takes textured elements 12 to 96 px and, now, 50 x 50 boxes (`EditorCheck.ModParts.cs`, `SlotsOf`).
3. **The pick-up's hand statics stay set after a GUI release.** KIS clears them in its own release path, which the stand-in does not drive. `KisFlightClearHand` (`NativeModuleProvider.KisFlight.cs`) clears `draggedItem` and `draggedPart` after the harness's release.

## Harness (`godot/Scripts/Harness/Editor/EditorCheck.ModParts.cs`, `-mods-kis-gui`)

The GUI block is rewritten around the drag:

1. The person goes outside (`GoEva`, plan 1958) and the kerbal's KIS inventory is read (plan 1959).
2. The container's window is opened, its slots are read, and a left press (Mouse 0) is made on slot 0. The check reads the item in hand: `KIS_wrench`.
3. The kerbal's window is opened, its slots are read, and a left release (MouseUp, Mouse 0) is made over its slot 0. The check reads the kerbal's items (`KIS_wrench`) and the container's (the wrench gone). The hand statics are cleared.
4. The kerbal's drop is armed (`KisFlightArmGuiDrop`: the EVA transform of its items, the load hook of the part KIS makes), then the kerbal's slot 0 is right-clicked until a context menu with a Drop button draws.
5. **The menu draws Equip for the wrench and no Drop** (not carriable, see above). The menu refusal is recorded, and the item is dropped by `KIS_Item.Drop(Part)` directly (`KisFlightDrop`, the call the menu's Drop makes). The drop's source is the kerbal (`KisFlightDroppedOffset`, `KisFlightDroppedRotation`, `SpawnDroppedPart` on the kerbal's sim vessel).

Diagnostics added (read only): `KisFlightInventoryWindowId`, `KisFlightKerbalId`, `KisFlightInHand`, `KisFlightShowGui`, `KisFlightItemFlags`; the harness lines "pre-EVA ...", "kerbal item flags", "release over kerbal slot 0", "kerbal window elements". `Kis_carriable_writers` is the IL scan.

## Measurement (run 10, `C:\tmp\p1962-runs\run10`, deleted before the hand-back)

Scenario: `-harness editor-part-mods -mods-part-sweep 1 -mods-part-list KIS_Container2 -mods-kis-items KIS_wrench,KIS_electricScrewdriver,KIS_guide -mods-kis-gui -mods-kis-drop 0 -mods-skip-presses -sun-elevation 70`, install `<install>` (the KSP-modtest copy, read only), the mod list is the 51 mod folders of its `GameData` (the exact 55-name plan 1891 list is not recorded in `docs/`), `PERIAPSIS_MODHOST_NATIVE=1` and `PERIAPSIS_MODHOST_NATIVE_MODS` the same list, `PERIAPSIS_QUALITY=0`, `--max-fps 30 --audio-driver Dummy`, fresh `-saves` and `-content-settings`.

- Container press picks up `KIS_wrench`; release over the kerbal's slot 0 puts it in the kerbal's inventory (`kerbal items [0=KIS_wrench]`).
- Menu: Equip only, no Drop (not carriable). Refusal recorded; direct `KIS_Item.Drop` made the part `KIS.wrench` at 0.03 m from its kerbal.
- Surface lines (harness, plan 1951 readout):
  - wrench: 0.105 m above the surface it rests on (pad deck 5.850 m above the drawn ground; the wrench reads 5.955 m above the drawn ground). Expected about 0 m; within the 0.1 m rest.
  - craft `P1931 KIS` (vessel 1): 0.994 m above its surface. Expected about 1.6 m (plan 1951's 7.48 m minus the 5.85 m deck); **not matched**: 0.6 m short. Not chased in this plan.
  - kerbal (vessel 0): 0.705 m.
- 10 s read-back: the wrench's height stays 5.955 m above the drawn ground at every 0.5 s from 0 to 10 s, speed 0 m/s, `rails or landed`. It rests on the pad deck (plan 1943 check passes).
- Exceptions: 44 in the digest, the same count as before the drop (MechJeb, DynamicBatteryStorage and the like; none from `ModuleKISInventory` after the fix).

## Not done

- The menu's Drop for the wrench: blocked by KIS's carriable rule (the wrench is not carriable in its config). The player's world drop for a non-carriable item goes through the in-flight release (`OnDragReleased` from the mouse-up Update), which the stand-in does not send. That is the next step if the owner wants the wrench dropped by the menu.
- The craft's 0.994 m against 1.6 m: not explained in this plan.
- Pick-back (plan 1937) is not run for the kerbal's drop.

## Checks

- `dotnet build Periapsis.sln --no-incremental`: 0 warnings, 0 errors.
- `dotnet build godot/Periapsis.Godot.csproj --no-incremental`: 0 warnings, 0 errors.
- Quick tier and modhost tests: see the hand-back.
- New test: `Kis_carriable_writers` (diagnostic, install tier; it prints, it does not assert).
