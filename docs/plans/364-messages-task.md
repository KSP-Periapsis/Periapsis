# 364 task - message system

Read first: `AGENTS.md`, `docs/plans/364-messages.md`, `docs/plans/363-movable-windows.md`, `docs/plans/344-tracking-extras.md`, `godot/Scripts/Ui/DraggablePanel.cs`, `ToolRail.cs`, `Hud.cs` (`Place`), `Hub/HubView.cs`.

1. `sim/Messages/MessageLog.cs` and `MessageTexts.cs`; `GameFolder.ReadMessages/WriteMessages` (`messages.cfg`).
2. `DemoFreePlaySession.Messages.cs` (`Messages`, `PostMessage`, `UseMessageLog`); posts in `Remove.cs` (recover, terminate), `Debris.cs` (`RemoveDebrisVessel` with the reason), `Crew.cs` (`RecordCrewLoss`), `Step` (respawn release) and the `IsCrashed` setter.
3. `godot/Scripts/Ui/MessagesWindow.cs`, `MessageStore.cs`, `UiKit.AttachBadge/SetBadge`, `ToolIcons` (message, info, contract, science), `ToolRail` (Messages button and badge), `Hud` (`Inbox`, badge refresh, placement), `HubView` (icon and window), `Boot` (`MessageStore.Use`, `UseMessageLog`), `Boot.Hub` (`BindMessages`).
4. Harness: `Hub/InboxCheck.cs` (scenario `inbox`), registered in `BootFlow`; README row.
5. Tests: `tests/Periapsis.Sim.Tests/Messages364Tests.cs`. Full `dotnet test` once with `PERIAPSIS_KSP_INSTALL` set.

Done when: the harness run in the plan's Outcome passes and the tests are green. Do not commit; the merge procedure does.
