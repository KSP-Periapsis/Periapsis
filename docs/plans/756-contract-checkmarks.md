# 756 - Every requirement of a station or outpost contract is a line with its own checkmark

**Status:** DONE (2026-10-30, uncommitted to main; branch `756-contract-checkmarks`). Owner report 2026-10-29, approved. Follows the original's behaviour.

**Fixes:** the known-bugs entry "Contracts: a station or base contract shows one checkmark, only when everything is met in orbit" (deleted from `known-bugs.md`).

## Problem
A station or base contract (crew seats, docking port, power, antenna, a resource amount, the orbit or place) showed one checkmark that ticked only when everything was met at the target. A resource line also did not tick until the vessel's type was changed from ship to station, because the contract only evaluated the resource beside a vessel that already met the whole build. The vessel's type could be set only in the tracking station; the original also does it in flight from a command part's window.

## Solution
- **A line per requirement, read live** (`MissionControlModel.ParameterOf`, the same condition rows as plan 486): the build shows "Vessel type: station" (or base), "Crew capacity: N", one line for each of antenna, docking port and power, and the place line ("In orbit of X" / "Landed at X", last). Each ticks from the vessel the player flies, so everything about the craft ticks on the pad and only the place line waits for the flight. A vessel that existed when the contract was accepted ticks none of them (a new vessel is asked for); a completed parameter keeps all its lines ticked.
- **Companions** (a part, a resource amount, a crew trait asked of the vessel, in every type that has them: station, outpost, satellite) are lines with their own mark, ticked from what the vessel holds, whatever its type or place. The old "lacks it" note is not shown for a line that holds, and the build's note is replaced by its lines.
- **Completion is unchanged**: all lines hold at once on one new vessel at the target (`ContractEngine.EvaluateVessels`). The three build checks are public (`BuildPlaceMet`, `BuildTypeMet`, `BuildCrewMet`) so the screen and the engine read the same rules.
- **Rename vessel in flight**: a command part's window (any part with `ModuleCommand`, on the controlled craft) offers "Rename vessel" (`ActionRenameVessel`); the session calls the head's `RenameVesselPrompt`, which opens the shared `RenameDialog` with the name box and the type list (`VesselTypes.Choices`, `UiKit`/`UiTheme`). OK calls `DemoFreePlaySession.RenameAndRetype` (name and type, checked first, nothing changes on a refusal) and autosaves; the name and `type` are in the vessel's save node. A rename keeps the contracts' memory of which vessels were there at the accept (`ContractEngine.VesselRenamed`), or a renamed old vessel would count as new.

## Files
`sim/Contracts/ContractEngine.Parameters.cs`, `sim/Presentation/MissionControlModel.cs`, `PartActions.cs`, `DemoFreePlaySession.Rename.cs`; `godot/Scripts/Ui/RenameDialog.cs`, `Boot.cs`, `Boot.Vessels.cs`, harness `Boot/MissionControlCheck.Panel486.cs` (`BuildStationLineSteps`); tests `Contracts756Tests`.

## Outcome
`Contracts756Tests` (7): on the pad the type, seats and capability lines tick and only the orbit waits; each line ticks alone; a ship-typed vessel with the fuel aboard ticks the fuel line but not the type line; a part and a crew-trait line tick live; a rename and retype in flight completes the contract and the name and type are in the save; a rename moves the accept-time memory. `-harness mission-control` (1600x900) passes with the new steps: partial checkmarks on the pad (`station-lines-pad.png`), the rename dialog (`rename-vessel-dialog.png`), the type line ticking after the retype (`station-lines-retyped.png`).

Not done: the Mission Control window's detail view shows the new lines without live ticks (only the flight and hub trackers read a live vessel).
