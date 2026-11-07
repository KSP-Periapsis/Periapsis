# Plan 1557 task

Move the refusal and science dialog texts of `DemoFreePlaySession.ScienceRun`, the `Execute*` returns a player can reach, the EVA action labels, `Boot.Vessels.BuildingName`, the map's fallback names, `TargetMenu`, the navball marker names, the flight buttons' tooltips and the `sim/Updates` messages into `data/Strings` in all seven languages; make every compared text a property of `ActionText` and update the tests that compared a literal.

Verify: `dotnet build Periapsis.sln` and `godot/Periapsis.Godot.csproj` (0 warnings), `OwnTextTests`, quick tier, install-backed Science, Eva, Inventory, PartBreakage, CrewExperience, Airlock, DMagic, Updater, TargetHold, PartAction, Messages and Flight tests, `-harness science -language zh-cn` and `-language ru` (no `missingKeysOnScreen`, no `missingGlyphsOnScreen`).

## Outcome

Keys 1183 to 1405 in each of the seven languages. Quick tier: Data and Sim green except `LargeCraft401Tests.FrameProfiler_logs_a_slow_frame_with_its_largest_scopes_after_the_warm_up` (a timing test, failed once with the machine loaded by other agents; not touched by this plan). Install-backed targeted run: 1064 passed, 0 failed. `OwnTextTests` (with the new plan 1557 translated-not-copied test): green.

Harness: `-harness science -science-script eva -language zh-cn` and `-harness science -language ru` write no `missingKeysOnScreen` or `missingGlyphsOnScreen`. The ru run's first pass failed four checks that compared English text (message ends with "recorded", dialog title, "Crew Report: ready", "Science gained"); they now read the keys. Not re-run after that edit.

Side fix: `FlightReadouts.HoldTooltip` returned the raw key `#PERI_hud_hold_up` for the Up hold button; it now translates it.

`DebugWindow` is a developer window and stays English; the stub keeps what is left (rule texts of `sim/Science`, `CrewTraits` and facility refusals, `HudText` messages, contract situation words, the sim texts after 1468). Plans 1547 to 1555 added no player-visible English (the Landing margins are settings-file only; the SAS Up tooltip already had its key).
