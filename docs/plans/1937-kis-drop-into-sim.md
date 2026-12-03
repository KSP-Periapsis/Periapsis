# 1937: KIS flight drop into the sim, pick-back, the refused drop

**Status:** done for the harness path (drop, item in the world, pick-back, 3 items again, 0 KIS exceptions). Continues plan 1934 (its items 1 to 3 were the open list). Committed on `1937-kis-drop-into-sim` (from `origin/experimental-native-modssupport`), not pushed. The GUI context-menu path and the refusal rollback are not exercised (see Open).

## What 1934 left, and what this plan did

1934 stopped at `ProtoPartSnapshot.parentIdx` in KIS's `CreatePart`. Each harness run found one more stand-in gap, in order. This plan closed the path and went on to the sim bridge.

| run | stop | fix |
|---|---|---|
| 1937 run 1 | the drop found no container: `KIS_Container2` was not in the catalogue (the `-mods` argument is the enabled set, see below) | `-mods` added to the harness command (no code change) |
| 1937 run 2 | the drop ran; the pick-back did nothing (the item was added after its consume, which threw) | `Part.PromoteToPhysicalPart`, `Component.SendMessage(string, object, SendMessageOptions)` and the other members the consume path needs (below) |
| 1937 run 3 | the consume threw `NullReferenceException` in `KISAPIv1.PartNodeUtilsImpl.GetResources` (the stand-in part had no `partConfig`) and `Vessel.AutoRename(Vessel, string)` was missing | the drop's stand-in part takes the loader's `AvailablePart`; `AutoRename` takes `(Vessel, string)` |
| 1937 run 4 | item back in slot 0; 1 exception, a MechJeb window (not KIS) | (none) |
| 1937 run 5 | item back, 0 exceptions in the whole run; the container's vessel list held the dropped part twice | every entry of the dropped part is removed from the list (below) |
| 1937 run 6 | the list is clean after the drop (the container's vessel: 2 parts); the picture is taken with the window and the HUD hidden | (none) |

`-mods` note: the harness's catalogue reads the enabled set given by `-mods` (`ModRelaunch.ModsArgument`); `PERIAPSIS_MODHOST_NATIVE_MODS` only chooses which mods the native layer runs. Both carry the 1891 list plus `KIS`.

## Item 1: `ProtoPartSnapshot` and the load hook (done)

`modhost/Stubs/Assembly-CSharp/MissionControl.cs`: the fields `KIS_Shared.CreatePart` stores on a dropped item's snapshot (`parentIdx`, `rotation`, `stageIndex`, `defaultInverseStage`, `seqOverride`, `inStageIndex`, `attachMode`, `attached`, `flagURL`) with the stock types. [H]: the defaults (-1 for `seqOverride` and `inStageIndex`).

`ProtoPartSnapshot.Load(Vessel, bool)` answers with `ProtoPartSnapshot.LoadHook`, a static set by the native host for the length of one drop (`KisFlightDrop`). The hook makes a full stand-in part of the item's definition on the container's vessel (`MakeDroppedPart`: `NativePartHost.Create`, the same path as a flight part). With no hook it returns null.

## Item 2: the bridge to a sim vessel (done)

The harness (`godot/Scripts/Harness/Editor/EditorCheck.ModParts.cs`, `-mods-kis-drop`) spawns the dropped item as a sim probe with `DemoFreePlaySession.SpawnStrandedPart(name, item part, "Kerbin", 0, pad latitude, pad longitude + 0.0008)`, about 8 m east of the pad (on the ground, drawn and simulated). The pick-back removes it with `RemoveVessel(index, VesselRemoval.Terminate)`, the vessel found by its `AssemblyParts` instance id.

The stand-in part is removed from the container's vessel list after the drop (the item is not part of the craft; the sim probe is the item). Its host is kept until KIS consumes the part, and `KisFlightSettle` removes any host KIS did not consume.

## Item 3: the pick-back (done)

`KISAddonPickup.draggedPart` is set and `ModuleKISInventory.PutDraggedItemIntoEmptySlot()` runs. That method is void: it hands the part to `AsyncConsumePartFromScene`, whose callback adds the item to the slot a few frames later. So the pick-back's own result is "done" at once, and the count is read after 5 s. Measured: `items 2 -> 2 (at once)`, then 3 items after 5 s (run 5, run 6).

## Item 4: a refused drop keeps the item (done, the rollback not exercised)

KIS's `KIS_Item.Drop` removes one from the stack (`StackRemove`) before `KIS_Shared.CreatePart`, so a refused create lost the item (1934: 3 before, 2 after). Two changes:

- The create no longer fails in the flight path (items 1 to 3 of this plan), so the normal path does not lose the item.
- A refusal is rolled back: `RestoreItem` sets the quantity back while the item is in its slot, or adds it again from the part's prefab. Not exercised by any run (no run was refused); [H] until a run refuses.

## Exceptions made visible

`KisFlightDrop` and `KisFlightPickBack` no longer catch `TargetInvocationException` and report it as a string: the inner exception is rethrown through `ExceptionDispatchInfo` into `EngineRuntime.Guard`, which logs it into the digest with its trace. The info line counts the drop's own exceptions (`exceptions N`).

## Stand-in members added (`modhost/Stubs`)

- `Part`: `started`, `PromoteToPhysicalPart()` (sets `started`, `State` ACTIVE), `Unpack()`, `setParent(Part)`, `disconnect(bool)` (the parent link). `State` already existed.
- `Vessel`: `Initialize(bool)` (true), `static AutoRename(Vessel, string)` (the name as given). [H]
- `StageManager.RecalculateVesselStaging(Vessel)` (0). [H]
- `UnityEngine.SendMessageOptions` and `Component.SendMessage(string, object, SendMessageOptions)`: calls each behaviour's method that takes the value's type (KIS's `OnKISAction`).

The lone-part coroutine (`WaitAndMakeLonePart`) and the consume coroutine (`AsyncConsumePartFromScene`) were read from the KIS IL (`docs/analysis-tools/modil`, `--type`), listing every member reference; no decompiled source was read.

## Measured (run 6, the final run)

Scenario: `editor-part-mods -mods-part-sweep 1 -mods-part-list KIS_Container2 -mods-kis-items KIS_wrench,KIS_electricScrewdriver,KIS_guide -mods-kis-drop 0 -sun-elevation 70`, the 1891 list plus `KIS` (both `-mods` and `PERIAPSIS_MODHOST_NATIVE_MODS`), `PERIAPSIS_MODHOST_NATIVE=1`, `PERIAPSIS_HARNESS_STALL_S=600`, `--max-fps 30 --audio-driver Dummy`, install `KSP-modtest` (read only), fresh `-saves` and `-content-settings` per run.

| step | result |
|---|---|
| items before the drop | 3: KIS_wrench, KIS_electricScrewdriver, KIS_guide |
| drop of slot 0 (KIS_wrench) | done; exceptions in the drop 0; the stand-in part 0.03 m from the container |
| sim probe spawned | `KIS_wrench_stranded_…`, sim vessels 1 -> 2 (parts per vessel [2, 1]) |
| items after the drop | 2 |
| pick-back | done; items read after 5 s: 3 (KIS_wrench back in slot 0) |
| sim probe removed | `RemoveVessel` Terminate, sim vessels 2 -> 1 |
| container's vessel list after the settle | [probeCoreOcto.v2, KIS.Container2] (the dropped part gone) |
| exceptions in the whole run (digest) | 0 |

Picture: `p1937-drop.png` (run 6, the window and the HUD hidden, sun high at 70 degrees elevation) shows the pad and the craft. The probe is a small object beside the craft's base; at this scale it is only a few pixels and was not checked closer. Copy: `scratchpad/p1937-drop.png`.

## Checks

- `dotnet build` with `--no-incremental`, 0 warnings and 0 errors: `modhost/Runtime`, `modhost/Tests`, `sim`, `godot`.
- Targeted: `dotnet test modhost/Tests … --filter "Kis|ProtoPartSnapshotLoadTests"` with `PERIAPSIS_MOD_CORPUS` set to the install: 4 passed (2 install-tier KIS tests, 2 snapshot tests).
- Quick tier: see Outcome.

## Open

- The GUI context-menu drop (`GuiContextMenu`) is not driven; it needs the same `evaTransform` set at item creation (1934's note, [H]).
- The refusal rollback is not exercised by a run.
- The pick-back is read after 5 s; KIS's animation or the consume's wait decides how long the item takes to come back. A longer wait was not measured.
- Other mods' exceptions in the same run (FAR's `FixedUpdate` NRE, MechJeb's window NRE in run 4) are not KIS's and were not chased here.
- The sim probe is spawned on the ground next to the pad, not at the drop's stand-in position (the stand-in position is 0.03 m from the container); the sim has no per-part drop path.

## Outcome

- Goal met on the harness path (run 6): drop, the item in the world (a sim probe, drawn and simulated), pick-back, 3 items again, 0 exceptions in the whole run (digest 0). Runs 1 to 6 are in `C:\tmp\p1937-runs` (deleted before the hand-back).
- Quick tier (`PERIAPSIS_KSP_INSTALL` set, `--filter "Tier!=Install&Tier!=Slow"`): ModHost 347 passed, 7 skipped; Data 1335 passed; Sim 6210 passed, 1 skipped; 0 failed. Three `Passed!` lines.
- 0 warnings (`--no-incremental`): modhost, modhost tests, sim, godot.
- Not measured: the refusal rollback (item 4's second half), the GUI context-menu drop, and a longer pick-back wait. See Open.
