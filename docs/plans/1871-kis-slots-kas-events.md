# 1871: KIS container inventory opens with its slots; KAS docking-mode event found

**Status:** on branch `1871-kis-slots-kas-events` (from `1868-procparts-mass-shape`). Committed locally, not pushed, not merged. Both items of the brief are closed; their measurements are below.

## What was asked

Plan 1865 left two open items. (1) The KIS container parts (`KIS_Container1`, `KIS_Container2`) open a part window with 3 info lines and no inventory: the head draws no slots. (2) KSPDev logs `Cannot find event: ToggleVesselsDockModeEvent` on `KAS.W1` and `KAS.TB60`.

## Causes

**The shared cause of both: the stand-in `KSPEvent` lacked `guiActiveUncommand`.** Reading a method's attribute with a named argument the stand-in does not have throws. The event discovery (`BaseEventList.Declared<KSPEvent>`, `modhost/Stubs/Assembly-CSharp/PartModule.cs`) catches that per method and drops the method silently, so the button is absent from the part window and `part.Events[name]` returns null.

- KAS: `ToggleVesselsDockModeEvent` is a `[KSPEvent(guiActive = true, guiActiveUncommand = true, guiActiveUnfocused = true)]` public virtual method on `KASLinkSourceBase`. It is a base-class event, so the inherited lookup was not the problem; the named argument was. KSPDev's `PartModuleUtils.SetupEvent` (KSPDev_Utils, `PartModuleUtils.cs`) is where the message comes from: it calls `partModule.Events[eventFn.Method.Name]`.
- KIS: `ToggleInventoryEvent` (the part window's "open inventory" button) carries the same argument, so the container window had 0 buttons. That was the first symptom, and it is the reason the inventory never opened.

**The second cause, found once the button existed: the press threw, and the window's method failed on every frame.** Each missing member below was a stand-in gap, found in turn from the harness's press rows and `MissingMethodException`/`MissingFieldException`/`TypeLoadException` lines in the run log:

| member | where KIS reads it | stand-in fix |
|---|---|---|
| `ModulePartVariants.SelectedVariant` (get) | KSPDev `GetCurrentPartVariant`, from `KIS_IconViewer` when the inventory opens | property, null (no variant list kept) [H] |
| `EditorPartIcon.CreateMaterialArray(GameObject)` | `KISAPIv1.PartUtilsImpl.GetIconPrefab` | the model's renderers' materials |
| `ModulePartVariants.ApplyVariant(...)` (static) | `GetIconPrefab`, with a variant | no-op [H]: the icon keeps the model's shaders |
| `KerbalEVA.helmetTransform` | `ModuleKISInventory.GuiMain` (EVA branch; the method fails to bind as a whole) | field, null |
| `ProtoCrewMember.seat` (type `InternalSeat`, with `kerbalRef`) | `GuiMain` (pod portrait branch) | field, null (the portrait is absent) |
| `KerbalSeat` type | `Part.FindModuleImplementing<KerbalSeat>` in `ModuleKISInventory.UpdateContextMenu` (pod inventories) | `TypeLoadException` removed: empty `PartModule` subclass |

The field type of `ProtoCrewMember.seat` was read with `modsigs` (`docs/analysis-tools/modsigs`, member references only): `InternalSeat`, not `KerbalSeat` as first guessed. A second guess failed the harness before the right one was found.

**A third cause: `UIMasterController.IsUIShowing` was `false`.** KIS's `OnGUI` returns at once while it is false. Plan 1758 set it false so that KAS's OnGUI stayed quiet; the head draws the mods' windows itself, so it is now `true` (`modhost/Stubs/Assembly-CSharp/GameUi.cs`). This also lets KAS's `ControllerWinchRemote.OnGUI` run; it throws in its first frames (muted after 10), so its remaining effect is not checked.

## Fixes

- `modhost/Stubs/Assembly-CSharp/Attributes.cs`: `KSPEvent.guiActiveUncommand`.
- `modhost/Stubs/Assembly-CSharp/PartVariants.cs`: `ModulePartVariants.SelectedVariant`, static `ApplyVariant`.
- `modhost/Stubs/Assembly-CSharp/EditorPartList.cs`: `EditorPartIcon.CreateMaterialArray`.
- `modhost/Stubs/Assembly-CSharp/StockParts.cs`: `KerbalEVA.helmetTransform`.
- `modhost/Stubs/Assembly-CSharp/FlightComputers.cs`: `ProtoCrewMember.seat` (`InternalSeat`).
- `modhost/Stubs/Assembly-CSharp/StockModules.cs`: `KerbalSeat` (empty `PartModule`).
- `modhost/Stubs/Assembly-CSharp/GameUi.cs`: `UIMasterController.IsUIShowing` true.
- Harness (`godot/Scripts/Harness/Editor/EditorCheck.ModParts.cs`, `-mods-part-sweep`): after an inventory press, the window is pictured and the mod windows drawn are logged with their element kinds; every press logs its result and how many exceptions it raised (`part sweep press ...`).
- Tests (`modhost/Tests`): `KasFromDllTests.Kas_winch_and_telescopic_pipe_expose_the_docking_mode_event` (KAS, Install tier) and `KisInventoryFromDllTests.Kis_container_opens_its_inventory_from_the_part_button_without_exceptions` (KIS, Install tier, new file).

## Measured

- KAS, unit test (`Kas_winch_and_telescopic_pipe_expose_the_docking_mode_event`): before the fix `KAS_W1`'s events are `InstantLockConnectorEvent, GrabConnectorEvent, ReturnConnectorEvent, DetachConnectorEvent, ToggleExtendCableEvent, ToggleRetractCableEvent, ReleaseCableEvent, InstantStretchEvent, EjectConnectorEvent, autoEventAttach0`, and `ToggleVesselsDockModeEvent` is not found. After: found, on both `KAS_W1` and `KAS_TB60`; passes.
- KIS, harness `-harness editor-part-mods -mods-part-sweep -mods-part-list KIS_Container2,KAS_W1,KAS_TB60` (run 12, the final build, `KSP-modtest`, the 62-entry mod list, `PERIAPSIS_MODHOST_NATIVE=1`, `-mod-log info`, `--max-fps 30 --audio-driver Dummy`): the press `External:0:e:ToggleInventoryEvent` on `KIS_Container2` is accepted with 0 exceptions. The window drawn is `KIS.ModuleKISInventory 'ILC-18k Container' at (0,50) 608x294: Box x42, Texture x1, Button x2`: the slot grid, the icon area, `Set name`, the volume/mass/cost box and `Close`. Picture: `<scratchpad>/p1871-kis-container2-inventory.png` (the window is at the upper left, behind FAR's and MechJeb's windows).
- KIS, unit test (`Kis_container_opens_its_inventory_from_the_part_button_without_exceptions`): `showGui` false before the press, true after it, 0 exceptions while it opened. Passes.
- KAS presses in the same run: `OpenGuiEvent`, `ToggleExtendCableEvent`, `ReleaseCableEvent`, `EjectConnectorEvent` on `KAS_W1` are accepted; `ToggleExtendCableEvent` and `EjectConnectorEvent` raise one exception each (not this plan's; not re-measured).
- `KIS_Container1` is not opened in flight: its config has `internalAccess = false`, so KIS refuses the inventory from a craft's seat (its own rule, `ToggleInventoryEvent`). Its editor path was not run.
- Log check: `Cannot find event` appears in the Godot log in no run, before or after the fix. KSPDev's `HostedDebugLog` output does not reach `godot.log` in this harness, so the "about 20 per run" count from plan 1865 could not be re-read from it; the miss itself is shown by the unit test above.

## Checks

- Quick tier, `PERIAPSIS_KSP_INSTALL="<install>/Kerbal Space Program"`, `dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`: `Passed!` 1335 (Data), 246 (ModHost.Native), 6192 (Sim, 1 skipped). Zero failed; no `warning CS` in the log.
- Install tier, the two tests above (`PERIAPSIS_MOD_CORPUS=<KSP-modtest>`): `Passed!` 2 of 2.
- `dotnet build godot/Periapsis.Godot.csproj`: 0 warnings, 0 errors (after each change).

## Open

- The inventory of `KIS_Container1` in the editor is not measured (see above).
- Pre-existing, not this plan: `Event.get_modifiers` missing (KSPDev's keyboard formatter, 10 frames), `FARVesselAero.VesselUpdate` NRE, Kopernicus `SunFlare`/`ShadowMan` errors, and `KAS.ControllerWinchRemote.OnGUI` (muted after 10 frames).
- The item icons (`Texture` elements) draw as frames: a stand-in camera makes no picture, so an item in a slot shows its box, not its icon.
