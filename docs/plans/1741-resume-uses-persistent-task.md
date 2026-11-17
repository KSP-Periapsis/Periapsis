# 1741-resume-uses-persistent-task.md — Task for the Resume fix

Branch `1741-resume-uses-persistent` from `origin/main`. Plan: `1741-resume-uses-persistent.md`.

1. `sim/Save/GameFolder.cs`: add `FindResumePoint()` (after `ListSavePoints`). Walk `EnumerateGames()` (last played first); return the first game's save point named `PersistentName` with its game entry; null if none. Do not change `ListSavePoints`.
2. `godot/Scripts/Boot/StartMenu.cs`: `FindContinue()` returns the result of `FindResumePoint()` in the existing tuple shape. Update the `Continue()` summary comment.
3. `tests/Periapsis.Sim.Tests/GameFolderTests.cs`: two `[Fact]`s (quicksave newer than persistent; manual-only games passed over, none resumable). Run `dotnet test --filter FullyQualifiedName~GameFolderTests`.
4. `godot/Scripts/Harness/Boot/BootCheck.cs`: seed writes `persistent` first; the point counts go 2 to 3 at the four places that count the seeded game's points; `seededPointsPresent` requires `persistent`; the pass condition requires the Continue caption to contain `persistent`.
5. Verify: quick tier (`dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`, both `Passed!` lines), `dotnet build godot/Periapsis.Godot.csproj` 0 warnings, `-harness boot` in a temp `-saves`/`-content-settings`/`-game-settings`/`-out` folder with `--audio-driver Dummy --max-fps 30`.
6. Not in scope: the restart path's newest-point choice (`BootFlow.Mods.cs`), the Load page's list order.
