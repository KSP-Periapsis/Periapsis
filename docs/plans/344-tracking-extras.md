# Plan 344: rename and retype vessels in the tracking station, crew loss by game mode

**Status:** IMPLEMENTED (2026-10-18), branch `344-tracking-extras`. Godot head plus shared `sim/` (Unity is frozen, ADR-017). Builds on plan 334 (tracking station, crew missing timer).

## Goal

1. Rename the selected vessel in the info panel: click the name or the Rename button to edit in place; Enter or a click away saves, Escape cancels.
2. Change the vessel type with a selector under the name (Ship, Probe, Rover, Lander, Station, Base, Plane, Relay, Debris, the save format's `type` names). The list pill, the filters' counts and the map colour update at once. Both are saved.
3. Crew loss depends on the game's mode. Sandbox (the default, today's only mode): crew of a terminated or destroyed vessel are back in the roster at once. Career and science: they go missing and return after `CrewRoster.RespawnDelaySeconds` (plan 334). The same rule for crew killed in crashes.

## Findings

- The mode is `GameInfo.Mode` (`mode` in `game.json`, default `"Sandbox"`; `GameFolder.CreateGame(name, mode)`). Nothing read it. The session had no link to the game folder.
- The save's vessel `type` was read only for `EVA` and `Flag`; a craft wrote none. Debris is a name suffix (`-debris`), not a type.
- There is no rename or retype anywhere in flight today (only `World.RenameVessel`, used for key-named vessels), so there is no flight rename to share fields with; both use `World.RenameVessel` / `World.SetVesselType` through the session.
- Crew died through three `Roster.SetStatus(name, CrewStatus.Lost)` sites in `World` (`LoseAllCrew`, all parts destroyed, destroyed parts when a vessel splits). `Lost` is no longer written by the game (a save's `Dead` still reads as Lost).

## Design

- `sim/Save/GameModeRules`: `IsSandbox`, `CrewReturnsAtOnce(mode)` (sandbox, a blank or missing mode: true; any other: false). `GameFolder.ReadMode(slug)` (sandbox when no slug or no game).
- `World.CrewReturnsAtOnce` (default true) and one private `LoseCrewMember(name)` that the three sites call: Available at once, or `SetMissing(name, UT + RespawnDelaySeconds)`. `DemoFreePlaySession.GameMode` (string, default Sandbox) sets it; `Boot` reads the active game's mode when the session is built and again when the station is built. `RemoveVessel` (terminate) follows the same rule; Recover always returns crew at once. `VesselRemovalRecord.CrewReturnedAtOnce` carries it to the message ("N crew back in the roster" / "N crew missing") and the terminate confirm says which.
- `WorldVessel.TypeName` (null = never set), `FlightVesselSnapshot.TypeName`; `FlightSave` reads the `type` key for a craft and `World.BuildVesselNode` writes it when set (EVA and Flag keep their kind). `VesselTypes` (Choices, Canonical, Effective, CleanName) is the shared list: a craft's type is its given one, else Debris by name, else Ship. `VesselListEntry.TypeName` carries the effective type; `TrackingStationModel.ClassOf` follows it (a retyped piece is Debris or Craft whatever its name), `TypeText` is the pill and info word, the row signature includes the type.
- `DemoFreePlaySession.RenameVesselTo` / `SetVesselTypeTo` (craft only, shared refusals in `TrackingStationRules.Rename` / `Retype`). A rename trims, replaces control characters, cuts to 48 characters, refuses blank; renaming a debris piece so that its name stops saying debris first writes its type down so it stays debris. The controlled vessel's flight state takes the new name.
- Godot: `TrackingStationView` has the clickable name (pointing hand, tooltip), a `LineEdit` in the kit's field style, a Rename button, and a "Vessel type" selector of nine toggle buttons in a flow container (shown only for a craft). A click outside the field saves (kit buttons take no focus, so the field never loses it by itself: the view's `_Input` checks the click). Escape in the field is accepted there, so it does not leave the station. The controller renames or retypes through the session, moves the selection to the vessel's new key, autosaves ("tracking station") and rebuilds the list. The map's marker colour follows the type.

## Out of scope

Retyping a person or a flag; per-type icons or per-type filters (the five class filters stay; the pill and the info show the type); asteroid types; Unity.

## File changes

`sim/Save/GameModeRules.cs` (new), `GameFolder.cs`, `FlightSave.cs`, `FlightVesselSnapshot.cs`; `sim/World/World.cs`; `sim/Presentation/VesselTypes.cs`, `DemoFreePlaySession.Rename.cs` (new), `DemoFreePlaySession.VesselList.cs`, `DemoFreePlaySession.Remove.cs`, `TrackingStationModel.cs`, `TrackingStationRules.cs`; `godot/Scripts/Boot.cs`, `Tracking/Boot.Tracking.cs`, `Tracking/TrackingStationView.cs`, `Tracking/TrackingStationController.cs`, `Tracking/TrackingCheck.cs`, `Map/MapView.Station.cs`; tests `TrackingExtras344Tests`, `TrackingStation334Tests`, `WorldCrewTests`; `godot/README.md`.

## Verification

Unit tests (`TrackingExtras344Tests`): mode rule, `ReadMode`, terminate and crash crew in Sandbox, Career and Science, the respawn clock after a crash, rename (trim, blank, long, controlled vessel), debris keeps its class through a rename and moves with a retype (counts), signature, rules, the type through a save and `FlightResume`, the confirm and message texts. Harness `tracking`: sandbox terminate (crew available, no return time, no `inactiveTimeEnd`), rename by a real click on the name then Enter, by the Rename button then a real click on a filter button, Escape cancel that stays in the station, retype to Base (row pill, info, lit button), to Debris (counts move, the Debris filter lists it, filter labels), to Probe (counts as before, autosave has `type = Probe`), a flag shows no editor, then `game.json` set to Career and read: the confirm says missing, the crew go missing with UT + 43,200 s and the save carries it. Both window sizes (1600x900, 1280x720) pass, no clipped or overlapping panel.
