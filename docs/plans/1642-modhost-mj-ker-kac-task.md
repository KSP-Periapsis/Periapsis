# 1642 task: modhost slice 28 (autopilot mod, flight engineer, alarm clock)

Plan: `1642-modhost-mj-ker-kac.md`. Branch `1642-modhost-mj-ker-kac` from `origin/experimental-native-modssupport`.

## Steps
- [x] Full modhost-with-corpus run measured before any change (99 tests, 34.6 min, completes; the pinned DLL count fixed by slice 26, rebased onto).
- [x] Census of the new DLLs; the stand-in members they bind (`FlightComputers.cs`, `AlarmsAndToolbars.cs`, `Smooth.cs`, `GuiTexturesAndScopes.cs`,
      `FlightComputerValues.cs`, `RaycastTriggers.cs`, `QuaternionExtensions.cs`, edits elsewhere); `JetBrains.Annotations` mapped to the core stand-in.
- [x] Rewritten DLLs loaded from a temp file (location for the autopilot's version read).
- [x] Provider plugin root (`pluginRoot`); `Tests/CorpusCopy` so the new tests never write into the corpus.
- [x] Autopilot in flight: part rigid bodies, `FlightGlobals.ready` per scene, toolbar buttons destroyed with the toolbar, editor ship ended with the
      editor, the scene before ended before a flight's parts are built, mesh filter mesh made on read, caught-and-logged mod errors grouped.
- [x] Addon-only mods stepped in flight (`WantsWholeVessels`); toolbar icons with pixels published and drawn by the head.
- [x] Stock alarm clock stand-ins and patch points; `StockAlarmClockDisabled` (interface, provider); our clock off (session, rail, space centre).
- [x] Tests: `FlightComputerModsTests` (3), `AlarmClockModTests` (4), census per-mod asserts.
- [x] Harness `editor-part-mods -mods-flight-computers` (`EditorCheck.FlightComputers.cs`): `editor-ker.png`, `flight-mechjeb-ker.png`, `flight-kac.png`.
- [ ] Ascent autopilot driving our craft (stretch; not tried).
- [ ] Flight engineer delta-v from the stand-in engines; version-15 asset bundles.
- [ ] Older corpus test classes onto `CorpusCopy`.

## Results after the rebase
- Quick tier: ModHost 35/35, Data 1,329/1,329, Sim 6,073/6,074 (1 skipped). Builds `--no-incremental`: 0 warnings, 0 errors (sln and Godot).
- Targeted corpus tests 14/14; harness `-mods-flight-computers` passed on the final build (`C:/tmp/w1642-h16`, the menu was up at the start
  and the double press opened it; 0 mod exceptions).
