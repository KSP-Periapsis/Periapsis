# 328 task — new game saves on hub entry

1. `GameFolder.HasSave`. 2. `Boot.cs` autosave after the hub opens for a new game. 3. StartMenu label and Start button, BootFlow handler. 4. Tests `NewGameSave328Tests`. 5. Harness `boot` with temp roots; full `dotnet test` once.

## Report

Harness `boot` (temp roots) passed: the overwritten game now holds exactly the `persistent` save the hub entry wrote; hub entered. Full `dotnet test` green.
