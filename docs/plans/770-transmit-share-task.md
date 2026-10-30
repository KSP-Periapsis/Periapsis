# Task 770: transmit share

1. `sim/Science/ScienceArchive.cs`: `ScienceSubjectRecord.Transmitted` (saved, cloned), `ScienceLedger.TransmitRoom`, `Yield(..., transmitRoom)`, `Preview`, `PreviewFirst`, `BankData`.
2. `sim/Presentation/DemoFreePlaySession.ScienceRun.cs`, `ScienceDialogModel.cs`: efficiency text, `TransmitWarning`, part-window line `ScienceXmit<k>`.
3. `godot/Scripts/Ui/ScienceDialog.cs` draws them; `godot/Scripts/ScienceCheck.Transmit.cs` is the `transmit` script of the `science` scenario.
4. `docs/33` section 14, `docs/00-project-plan.md` item 153, delete the known-bugs entry.
5. Quick tier tests, build godot with 0 warnings.
