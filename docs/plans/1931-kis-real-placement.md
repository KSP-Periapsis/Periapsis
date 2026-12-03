# 1931: KIS items placed the way the game places them (editor add, save, load)

**Status:** done for the editor add, the craft save and the reload; the flight pick-up flow is not exercised (see Open). Committed on `1931-kis-real-placement` (from `origin/experimental-native-modssupport`, at 0844f59a), not pushed, not merged.

## What was asked

KIS items had only been put into inventories by the harness-only `DebugAddKisItems` (reflection: `KIS_Item`'s constructor and `ModuleKISInventory.MoveItem`). Find which KIS entry points the game's own inventory flows call, drive the editor add through them, check that items land in the slot picked (slot 0 included, see plan 1918), that they show icons, and that they survive saving the craft and loading it back, with KIS's own save nodes in the `.craft`.

## The game's flows (modil, IL token walk of `KIS.dll`; no decompiled source)

- **Editor, drag a part from the scene into a container** (`KISAddonPickup.OnDragReleased` → `TryPutDraggedPartIntoInventory` → `ModuleKISInventory.PutDraggedItemIntoEmptySlot()` → `GetFreeSlot`, then `PutDraggedItemIntoEmptySlot(int slot)` → `KIS_Shared.OnPartReady` → `AddItem(Part, 1, slot)`). A scene part is consumed through `ConsumePartFromScene` (a coroutine).
- **Editor default items** (`EditorDefaultItemsAdder.AddItems`, on the pod seat's default items): `AddItem(avail.partPrefab, 1, -1)`. This is KIS's own call from a prefab, with the slot chosen by `GetFreeSlot`.
- **`AddItem(Part, int amount, int slot)`**: if the slot is taken or out of range it takes `GetFreeSlot`; otherwise it adds `items[slot] = CreateItemFromScenePart(part, this, amount)` and `EnableIcon` when the GUI is shown. It does not remove anything, so slot 0 is kept.
- **`MoveItem(item, inventory, slot)`** (the path plan 1918 used): adds the item at the target slot, then removes the item's old slot from its old inventory. A harness-built item has old slot 0 in its own inventory, so a placement at slot 0 removed itself. This was the cause of the slot-0 loss; `AddItem` does not have it.
- **Flight pick-up** (`KISAddonPickup.CreateAttach` / `CreateDrop`, `KIS_Item.Equip` / `Drop`) builds parts with `KIS_Shared.CreatePart`; that path is not exercised here (see Open).

## Saving and loading

`ModuleKISInventory.OnSave` writes the items into a MODULE node of the craft. The craft writer already keeps a part's unknown MODULE nodes (`EditorAssemblyDraft` `KeptModules`, plan 663) and the loader reads them back, so the only missing piece was to produce the nodes in the editor. The editor's existing seam for mod module state (plan 1616, `EditorSetField`) builds a throwaway editor part from the craft's kept nodes, runs the change, and saves each module. This plan uses the same seam for the add.

## Fix

- `sim/World/ExternalModules.cs`: `IExternalModuleProvider.EditorAddItem` (default: refused) and `EditorItems` (default: none); the static `ExternalModules.AddEditorItem` and `EditorItems`. The merge of the saved nodes with the kept ones moved into `MergeSavedNodes` (shared with `SetEditorField`, same behaviour).
- `modhost/Runtime/NativeModuleProvider.cs`: `EditorAddItem` makes the item's prefab (once per definition), then on a throwaway container part loaded from the craft's kept nodes calls the container's `AddItem(Part, int, int)` with the item's prefab, and returns the saved nodes (`SavedEditorNodes`, the save loop of `EditorSetField` moved out unchanged). `EditorItems` reads KIS's `items` dictionary of a throwaway part (read only). `DebugAddKisItems` is removed.
- `modhost/Runtime/NativeWorld.cs` (`PrefabOf`): the prefab's `partInfo` is the loader's entry of the part (the one the prefab is registered on) once its modules are loaded, not the empty `AvailablePart` the module load used. Found by run 2: KIS's `CheckItemStackable` reads `partConfig` from the prefab's `partInfo`, which was null (NullReferenceException in `GetResources`). [H]: the original's loader gives a prefab its entry after compiling it (the comment there says so); the entry is the stock one.
- `modhost/Stubs/Assembly-CSharp/MissionControl.cs`: `AttachNodeSnapshot` (new stub class) and the `ProtoPartSnapshot` members KIS's `PartSnapshot` uses (`attachNodes`, `srfAttachNode`, `symLinks`, `symLinkIdxs`). Without them KIS's method could not be compiled (TypeLoadException in run 2). [H]: the element types are the stock ones.
- `godot/Scripts/Harness/Editor/EditorCheck.ModParts.cs`: before the launch, each KIS container gets the items slot by slot (`-mods-kis-items` order, so slot 0 first) through `ExternalModules.AddEditorItem`, the kept nodes go on the craft's entry (`SetKeptModules`), the craft is saved (`P1931 KIS.craft`), read back with `EditorCraftFiles.Load`, and the items it holds are read with `EditorItems`. The flight then loads the craft and the existing icon count (`kisInventory`) measures the inventory. The flight-time placement (`DebugAddKisItems`) is gone.
- Test: `tests/Periapsis.Sim.Tests/ExternalEditorItemTests.cs` (3 facts): no provider refuses; the add replaces the container's old inventory node and keeps the others; items are read through the provider.

## Measured

Harness: `-harness editor-part-mods -mods-part-sweep 1 -mods-part-list KIS_Container2 -mods-kis-items KIS_wrench,KIS_electricScrewdriver,KIS_guide`, `PERIAPSIS_MODHOST_NATIVE=1`, `PERIAPSIS_MODHOST_NATIVE_MODS` and `-mods` set to the 57 GameData folders of `KSP-modtest` (all but `Squad` and `SquadExpansion`), `--max-fps 30 --audio-driver Dummy`, `PERIAPSIS_HARNESS_STALL_S=600`, fresh `-saves` and `-content-settings` per run, runs under `C:\tmp\p1931-runs`.

| run | change | result |
|---|---|---|
| 1 | editor add through `AddItem(Part, 1, slot)` | all three refused: NullReferenceException in KISAPI `GetResources` (the prefab's `partInfo.partConfig` null) |
| 2 | prefab `partInfo` set to the loader's entry | refused: TypeLoadException `AttachNodeSnapshot` (missing stub) |
| 3 (final) | `AttachNodeSnapshot` and the `ProtoPartSnapshot` members added | **the three items added in the editor at slots 0, 1, 2**; the craft saved with `ModuleKISInventory` (3 ITEM nodes); read back: `0=KIS_wrench, 1=KIS_electricScrewdriver, 2=KIS_guide`; flight inventory: 40 slot boxes, 4 textures, 4 with pixels, 3 slots with a texture, per slot [1,1,1,0,...]; `passed` true |

Exceptions: the report's exception groups (`KSPBurst.ModuleManagerPostLoad`, `CCK.PartsFilter.CheckPart`) are not KIS and were in run 1 too; no KIS exception in run 3. Run 3 logs three warnings `Module on part prefab [Part:KIS.wrench|electricScrewdriver|guide] is setup improperly ... Drop it!` (new; not an exception; the text is the stock game's, the cause is not traced [H]).

Screenshot (the KIS inventory after the flight loads the craft): `<scratchpad>/p1931-kis.png`.

Editor-side icons were not measured: the editor's own KIS window is not drawn from the throwaway part; the icons are measured in the flight, where the craft's items are loaded.

## Open

- **Flight pick-up flow not exercised.** `KISAddonPickup.CreateAttach` / `CreateDrop` / `KIS_Item.Drop` / `Equip` go through `KIS_Shared.CreatePart` (a part made from an item for the scene). The head offers no pick-up from a KIS container in the harness; not measured. What it needs: a harness action that takes the item out of the flight container (`KIS_Item.Drop` or the pick-up addon's `CreateDrop`) and a check that the part appears on the vessel.
- The editor's own KIS window is not checked with the items in it (see above).
- The three "setup improperly ... Drop it!" warnings (new, see Measured).
- The stub element types of `ProtoPartSnapshot.attachNodes` etc. are [H].

## Checks

- `dotnet build godot/Periapsis.Godot.csproj`: 0 warnings, 0 errors (run 3 build).
- Targeted: `dotnet test tests/Periapsis.Sim.Tests/Periapsis.Sim.Tests.csproj --filter "FullyQualifiedName~ExternalEditorItemTests|FullyQualifiedName~ExternalPartScaleTests"`: 7 passed, no warnings.
- Harness: run 3 above (`passed` true).
- Quick tier: see the report.
