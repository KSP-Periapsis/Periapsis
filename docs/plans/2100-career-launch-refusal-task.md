# Task 2100: the launch checks run before the load, and say what failed

Plan: `2100-career-launch-refusal.md`. Branch `2100-career-launch-refusal`. Done in one pass; recorded here for the review.

## Files touched

- `sim/Career/LaunchChecks.cs` (new): the pure list of failed checks.
- `sim/Presentation/DemoFreePlaySession.Facilities.cs`: `CheckLaunchForCraftFile`.
- `godot/Scripts/Ui/LaunchCheckWindow.cs` (new): the window.
- `godot/Scripts/Hub/Boot.Hub.cs`: `ShowLaunchChecks`, `CloseLaunchCheck`, picker pre-check, safety net in `LaunchFromHub`, `LaunchCheck` and `CloseCraftPickerForHarness` for the harness.
- `data/Strings/*.cfg` (7): `#PERI_lc_*`.
- `tests/Periapsis.Sim.Tests/LaunchChecksTests.cs` (new), `Facilities417Tests.cs` (one case).
- `godot/Scripts/Harness/Boot/FacilitiesCheck.cs`: step C2.

## Acceptance

- A craft that fails any check never starts the loading screen from the picker; the window lists every failed check with the craft's value and the limit.
- The late path (`LaunchFromHub`) posts the reason and opens the same window.
- Pure tests for the list; quick tier green; 0 warnings; harness step C2 (not run here: no engine binary).
