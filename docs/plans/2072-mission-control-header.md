# Plan 2072: the Mission Control header drops its reputation number

**Status:** done in the branch `2070-tracking-terminate-camera` (second commit, not pushed). `-harness career-ui` passes at 1280x720
and 1920x1080 with the new check; the Mission Control picture shows only the contract limit in the header.

## Problem (owner report)

The Mission Control window's header shows a reputation number after the active-contract limit ("Active contracts: 0 (at most 2)    Reputation: 38"). The career bar already shows reputation at the top of the screen, so the header
copy is a duplicate.

## Change

- `sim/Presentation/MissionControlModel.cs`: the `ReputationLine` property is removed (its only user was the header).
- `godot/Scripts/Ui/MissionControlWindow.cs` (`Refresh`): the header text is `_model.LimitLine` alone.
- `data/Strings/*.cfg` (seven languages): the key `#PERI_mc_reputation` is removed. The `OwnTextTests` test "a key nobody asks for is dead
  text" would otherwise fail; no other use of the key existed.
- Harness (`godot/Scripts/Harness/Boot/CareerUiCheck.Steps.cs`): the Mission Control step gets an `extra` check that the window's header
  text equals the model's limit line, so no reputation can ride along. The `Window` helper takes that optional check.

## Evidence

- `-harness career-ui --resolution 1280x720` and `--resolution 1920x1080` (`--max-fps 30`, `--audio-driver Dummy`,
  `PERIAPSIS_QUALITY=0`, temp saves and settings): failures `[]` in both runs, "career-ui scenario passed".
- `career-ui-mission-control-1280x720.png`: header "Active contracts: 0 (at most 2)" and nothing after it; the career bar still reads
  REPUTATION 38 with its arrow and CONVERTING x2.
- Targeted tests (`Contracts*`, `MissionControl*` in `Periapsis.Sim.Tests`) and the quick tier of `Periapsis.Data.Tests` pass. The
  `OwnTextTests` key checks pass after the key's removal from all seven files.

## Not measured

- "Nothing else changes" was judged on the Mission Control and hub pictures, not by a pixel diff against a run of `origin/main`.
