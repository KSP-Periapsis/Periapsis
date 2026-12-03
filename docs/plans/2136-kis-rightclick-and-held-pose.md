# 2136: right click on a mod window, and the held tool's pose

**Status:** implemented on branch `kis-rightclick-equip-drawn`; checked with the harness scenario `kis-equip` on a copy of the owner's game (real key and mouse events).

## Problems (owner playtest, person on EVA with the KIS backpack)

1. A right click on an item's slot did nothing (KIS opens the item's menu on `Event.current.button == 1`).
2. The equipped tool was drawn, but a quarter turn from where the hand holds it (it sat in the body in the standing pose and showed only when the idle animation moved the arms).

## Causes

1. `ExternalGuiLayer` sent only the left button to the mod: `Press`/`_GuiInput` ignored the right and middle buttons (the host already carried `ExternalGuiInput.Mouse`, plan 1953).
2. `ExternalInputForwarder.SendBones` sent each bone's rotation as a conjugation (`PF * m * PF^-1`) of the part-from-figure turn. The mod composes a held item with the bone's *frame* (bone world turn times `equipDir`), which is `PF * m`; positions were right (`PF * p`), rotations were off by `PF`, a 90 degree turn about the person's X, for every bone (hand, jetpack, helmet). Measured with the scenario: the drawn tool against the figure's bone times `equipDir` was 89.9 degrees off before, 0.5 to 0.7 after.

## Change

- `godot/Scripts/Ui/ExternalGuiLayer.cs`: `PressOther` sends a right or middle press as a `Press` with `Mouse` 1 or 2 (never a window drag), the release carries the same button.
- `godot/Scripts/ExternalInputForwarder.cs`: bone rotation `PF * m`.
- Harness: scenario `-harness kis-equip` (`godot/Scripts/Harness/Flight/KisEquipCheck.cs`): loads a game, gives the person's backpack an item (`NativeModuleProvider.KisFlightGiveItem`), opens it with the backpack key, right-clicks the slot with a real mouse event, presses Equip with a real left click, then the slot-1 key twice; close-ups from the front and the right side; checks that the tool is drawn and that its pose is bone times `equipDir` (`heldPoseIsBoneTimesEquipDir`). `-kis-item` picks the item (`KIS_wrench`, `KIS_electricScrewdriver`).
- `KIS_wrench` test `Kis_equipped_tool_follows_the_right_hand_bone...` now also asserts the held object's turn equals bone times `equipDir` and turns with the bone.

## Outcome

- Negative controls: right click handler disabled: `rightClickOpenedItemMenu` DOES NOT HOLD; bone rotation as before: `drawnVersusExpectedDegrees` 89.9.
- Quick tier: Data 1395, Sim 6342, ModHost 648 passed; `dotnet build godot/Periapsis.Godot.csproj --no-incremental`: 0 warnings.
- Not done: a pack item that is only `carriable` (the pylon, `equipSlot = jetpack`, `equipable = false`) has no equipped object in KIS in this state (`equipped` false, `equippedGameObj` null; KIS shows it as "Carried" with a Drop button), so nothing is drawn for it here; its pick-up flow was not exercised. Not compared with the original game's picture (none available): the tool points along the person's facing, slightly down.
