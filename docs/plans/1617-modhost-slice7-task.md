# 1617 task: modhost native DLL layer, slice 7

Plan: `1617-modhost-slice7.md`. Done by one delegated agent on the experimental branch.

## Steps
- [x] modsigs on NearFutureElectrical.dll: the IMGUI and text-rendering members it binds; its published UI source read for the call flow.
- [x] Stand-ins `UnityEngine.IMGUIModule`, `UnityEngine.TextRenderingModule`; `HighLogic.Skin`; `ScriptableObject`, `ScaleMode`; load-context map, solution, Godot alias list.
- [x] `GuiRecorder` (draw-order keys, queued answers, window moves); `EngineRuntime.SendToAll`; provider `GuiPass`/`GuiWindows`/`GuiInput`; sim model `ExternalGui.cs`.
- [x] Godot `ExternalGuiLayer` in the HUD; harness host `ClickExternalGui`; the dmagic script opens the reactor window from the part window and clicks its slider.
- [x] Part-window pictures: window to the front, picture one step later.
- [x] Near Future Solar from its DLL: world axes = active vessel's assembly frame (bodies, other vessels, solved orbits); home body; missing members; the port's
      stock solar equivalent left out when the provider supplies the module.
- [x] Tests `ModGuiWindowTests`, `NearFutureSolarFromDllTests`.

## Runs
- `PERIAPSIS_MOD_CORPUS=<KSP-modtest> dotnet test modhost/Tests/Periapsis.ModHost.Native.Tests.csproj`: 24 of 24 passed (22 before; one failure on the way,
  `NativeFlightWorldTests`' solved home orbit, fixed by giving `Orbit.getPositionAtUT` the same world turn).
- Quick tier `dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`: three `Passed!` lines: ModHost.Native 5 of 5, Data 1,325 of 1,329 (4 skipped),
  Sim 6,060 of 6,064 (4 skipped), 0 failed.
- `dotnet build Periapsis.sln` and `godot/Periapsis.Godot.csproj` with `--no-incremental`: 0 warnings, 0 errors.
- Godot harness `-harness science -science-script dmagic` (`--audio-driver Dummy --max-fps 30 --resolution 1600x900`, background, `PERIAPSIS_QUALITY=0`, temp
  `-saves`/`-content-settings`/`-game-settings`, `KSP-modtest` as `-install`): layer on with DMagic and Near Future Electrical 14 of 14 (11 before plus the reactor
  window's event, drawing and slider click); layer off 6 of 6. Pictures looked at: `science-dmagic-reactor-imgui.png` (the reactor window over the flight, icons
  from the mod's atlas, slider at 25 %), `science-dmagic-capacitor-window.png` (the capacitor's window in front).
- No Godot or test process left running.
