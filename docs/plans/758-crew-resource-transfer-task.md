# 758 task

1. `sim/Crew/CrewTransfer.cs`, `sim/Resources/ResourceTransfer.cs` (new, pure); `sim/Career/GameDifficulty.cs`, `DifficultyOptions.cs` (setting, default off); `sim/Presentation/DemoFreePlaySession.Transfer.cs` (new), hook in `Step`, part actions in `PartActions.cs`.
2. Head: `godot/Scripts/Ui/CrewTransferWindow.cs`, `ResourceTransferWindow.cs` (new), opened from `PartWindows.Run`; harness `godot/Scripts/Boot/TransferCheck.cs`.
3. Tests `CrewTransfer758Tests`, `ResourceTransfer758Tests`; `docs/00-project-plan.md` item 140.
4. Acceptance: godot builds with 0 warnings, `-harness transfer` no failures, `dotnet test Periapsis.sln` two `Passed!` lines with full counts.
