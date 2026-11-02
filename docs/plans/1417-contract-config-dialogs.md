# Plan 1417: Contract Configurator story dialogs (follow-up E of plan 1394)

**Branch:** `1417-cc-dialogs`. **Task doc:** `1417-contract-config-dialogs-task.md`. **Kind:** `sim/` runtime on plans 1396 to 1415, a head window in `godot/`; `tests/`. **Fixes:** nothing in `known-bugs.md`.

## 0. Provenance

Public information only, read 2026-11-02, `[P]`. No DLL was opened. Wiki https://github.com/jrossignol/ContractConfigurator/wiki, page `DialogBox-Behaviour`: the `DIALOG_BOX` keys (`title`, `condition`, `parameter`, `position` LEFT/CENTER/RIGHT default LEFT, `width` 0 to 1 default 0.8 of the 4:3 screen width, `height`, `titleColor`), the conditions (`CONTRACT_ACCEPTED`, `CONTRACT_SUCCESS`, `CONTRACT_FAILED`, `VESSEL_PRELAUNCH`, `PARAMETER_COMPLETED`, `PARAMETER_FAILED`), the nodes `TEXT`, `IMAGE`, `INSTRUCTOR`, `KERBAL`, `BREAK` and the adviser and animation names. Boxes of one condition show in file order.
The modded copy (plan 1394, `[C]`): 29 `DIALOG_BOX` nodes in 17 contract files, all with `condition = PARAMETER_COMPLETED` and a `parameter`; blocks used are `INSTRUCTOR` (18, six adviser names, nine animations), `KERBAL` (10, empty), `TEXT`, and one `IMAGE`.

## 1. Built

| File | Holds |
|---|---|
| `sim/Contracts/Config/Runtime/ConfigDialogs.cs` | `ContractDialog` and `DialogBlock` (the sim's description of a dialog), the checks of a box (`Check`, `CheckBox`: unknown or missing keys, conditions, advisers, animations, nodes) and `Collect` (the boxes of a condition and parameter, text worked out at the time) |
| `ContractEngine.Config.cs` | `ConfigShowDialogs` raises the `Dialog` event once per condition and parameter (the save's `Fired` list remembers it, `dialog:<condition>:<parameter>`): at the accept, when a parameter completes or fails, on the contract's success or failure |
| `ConfigContractValidator.cs`, `ConfigTypeRegistry.cs` | a box with a mistake is a validator problem (`MissingKey` with the detail) and is never shown; `DialogBox` has a body; `url`, `characterName`, `animation` are text keys |
| `DemoFreePlaySession.Contracts.cs` | queues the dialogs, `TakeContractDialogs()` |
| `godot/Scripts/Ui/ContractDialogWindow.cs`, `Boot.ContractDialogs.cs` | the window (`UiKit.TitleBar`, `WindowStyle`, `FitToScreen`, Escape closes, OK) and a host that shows them one after another; pumped in the flight, space-centre and tracking-station ticks |
| `ConfigContractsCheck.cs` | the `config-contracts` scenario also shows a dialog (`cc-dialog.png`) and closes it |

## 2. Decisions `[H]`

- Advisers (animated 3D avatars of the original) and crew portraits are drawn as a tile with the initial and the name; an `IMAGE` is read from `<install>/GameData/<url>` (the `.noload` suffix is dropped), never from anywhere else.
- `VESSEL_PRELAUNCH` is accepted by the check but never fires (no pre-launch moment a contract can see). `height` and `showName` are read; `crewIndex`, `excludeName` are accepted and ignored (a `KERBAL` without `characterName` shows a generic portrait).
- A dialog is shown once and not saved; closing the game with one waiting loses it.

## 3. Results (modded copy with SCANsat, `ConfigContractValidator`)

| Measure | Before (main) | After |
|---|---|---|
| ready | 105 of 105 | 105 of 105 |
| playable | **69 of 105** | **84 of 105** |

The 14 AnomalySurveyor waypoint contracts and one more are now playable. Still without a body: OrbitGenerator, ReachSpecificOrbit, ChangeVesselOwnership, SpawnKerbal, SpawnVessel, CollectScience, Monolith.

## 4. Not done

Animated advisers and avatars, `VESSEL_PRELAUNCH`, `crewIndex`, `excludeName`, `height`, rich-text tags in `text`, a saved queue.
