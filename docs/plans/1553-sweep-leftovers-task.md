# Task 1553: sweep leftovers

Done by one agent in one branch (see the plan). Files: `godot/Scripts/Harness/Flight/NavballCheck.cs`, `godot/Scripts/Harness/Flight/PartWindowCheck.cs`, `godot/Scripts/Harness/Hub/HubCheck.Haze.cs` (harness only), `docs/plans/known-bugs.md`.

Check: `-harness navball`, `-harness partwindow`, `-harness hub` (each with `PERIAPSIS_QUALITY=0`, `--max-fps 30`, temporary `-saves`, `-content-settings`, `-game-settings`) report no failed check.
