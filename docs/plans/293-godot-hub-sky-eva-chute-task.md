# 293 task - Hub sky and EVA chute canopy (Godot head)

Read `docs/plans/293-godot-hub-sky-eva-chute.md`, `AGENTS.md` (temp saves and settings roots; tests once at the end). Branch `293-godot-hub-sky-eva-chute`.

1. `sim/Presentation/EvaChuteCanopyRules.cs` + `tests/Periapsis.Sim.Tests/EvaChuteCanopyRulesTests.cs`.
2. `godot/Scripts/EvaChuteNodes.cs`, wired in `Boot.cs` (`UpdateEvaChute`, after the sky).
3. `godot/Scripts/Hub/Boot.Hub.cs` `UpdateHubSky`; `HubCheck` sky step.
4. `EvaCheck` script `chute`.
5. Known-bugs, `godot/README.md` harness table, Outcome below.
