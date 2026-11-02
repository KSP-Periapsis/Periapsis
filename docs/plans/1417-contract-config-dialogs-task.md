# Task 1417: Contract Configurator story dialogs

Done: branch `1417-cc-dialogs` from `origin/main`; `ConfigDialogs.cs`; engine triggers; validator checks; session queue; `ContractDialogWindow` and host in the head; tests `ConfigContractDialogTests` (3); the `config-contracts` scenario shows `cc-dialog.png`.

Run:
- `dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"` (quick tier).
- Corpus: `PERIAPSIS_KSP_INSTALL=<modded copy> dotnet test tests/Periapsis.Sim.Tests --filter "FullyQualifiedName~ConfigContract" --logger "console;verbosity=detailed"` (84 of 105 playable).
- `dotnet build godot/Periapsis.Godot.csproj` (0 warnings); harness `-harness config-contracts -install <modded copy>` with temp `-saves`, `-content-settings`, `-game-settings`.

Not done: see the plan, section 4.
