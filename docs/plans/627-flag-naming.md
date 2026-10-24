# Plan 627: naming a flag (and renaming any vessel)

**Owner request (2026-10-24):** when placing a flag we must be able to name it; the tracking station must let the player rename every vessel (the original offers a rename button for the selected object).

## What the install says
The original's flag dialog is four dictionary strings: `#autoLOC_226963` "Site Name:", `#autoLOC_226969` "Plaque Text:", `#autoLOC_226975` "OK", `#autoLOC_226976` "Cancel". Cancel exists, so Cancel and Escape plant nothing. The default name is not in the install's data: "Flag N" stays ([H]).

## What changed
- `DemoFreePlaySession.RequestPlantFlag()` is what the flag key, the Crew panel button and the person's part menu call. With a head dialog registered (`FlagNamePrompt`) it asks first and plants nothing; with none it plants the default name (tests, headless). `PlantFlag` never keeps a blank name (the default stands in) and caps the plaque at `MaxPlaqueLength` (240).
- `RenameVesselTo` takes any vessel kind; `EditFlag(index, name, plaque)` renames a flag and sets its plaque (`World.SetPlaqueText`); a blank name is refused. Name and plaque were already saved (`PERIAPSIS_PLAQUE`); they now round-trip from the dialog.
- One shared modal, `godot/Scripts/Ui/RenameDialog.cs` (UiKit widgets; Enter or OK confirms, Escape or Cancel cancels): the flag planting opens it with a plaque box (`Boot.OpenFlagDialog`), the tracking station's Rename button and a click on the name open it for the selected vessel (a flag's also holds its plaque).
- The vessel type choice stays craft-only (`TrackingStationRules.Retype`); [H] follow-up: offering the type choice for a person or a flag (the original lets any vessel be retyped). Types are never assigned automatically here (plan 626 owns classification).

## Evidence
`FlagNaming627Tests` (round trip of name and plaque through a save, rename later, default name, blank refused, prompt vs no prompt, rename of any kind). Harness `-harness eva -site pad -eva-script ground` with the Crater Crawler: the flag key opens the dialog with "Flag 1" and a plaque box, nothing planted before OK; typing "Landing Site Alpha" / "First footsteps" and OK plants a flag with that name and plaque, drawn on the pole's plaque (`eva-flag-dialog.png`).
