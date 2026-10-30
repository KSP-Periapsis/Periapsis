# 756 task

1. Station/base build parameter: one live condition row per requirement (type, seats, each capability, place last); part/resource/crew-trait companions tick live. Completion rule unchanged.
2. "Rename vessel" action on a command part (controlled craft); head dialog with name and type list; `RenameAndRetype` saves both; a rename keeps the contracts' accept-time vessel memory.
3. Tests in `Contracts756Tests`: pad ticks content lines not the orbit line; ship-typed vessel ticks fuel not type; rename/retype saves and completes.
4. Harness: `mission-control` extended with `BuildStationLineSteps` (screenshots of the partial lines and the dialog).
5. Build godot with 0 warnings; full `dotnet test Periapsis.sln` with `PERIAPSIS_KSP_INSTALL` set shows two Passed! lines. Delete the fixed entry from `known-bugs.md`; add item 139 to `00-project-plan.md`.
