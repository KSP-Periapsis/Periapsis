# 324 task — pause menu reverts, save prompts, main menu

Read `docs/plans/324-pause-menu-revert.md`, `AGENTS.md` (the harness rule: temp roots for every run; targeted runs while working, the full suite and the regression list once at the end), plans 272, 279, 309, 310 Outcomes. Branch `324-pause-menu-revert`. Unity is frozen (ADR-017).

## Blocks

1. **Shared**: `RevertRecord` and its node, `World.Revert` in the save text, `FlightResume`, `RevertRule` labels, site and clock, the session's record and restore, `EditorCraftFiles` helpers. Tests `Revert324Tests`.
2. **Pause menu**: `PauseMenuActions`, the revert entries (hidden without a record), the Quit and Main menu prompt page.
3. **Boot**: record at every launch, revert to launch, revert to the building, save-on-leave, main menu through `BootFlow`.
4. **Harness `pause`**: launch from the VAB, overwrite the launch files, revert to launch, F5 and F9, revert to VAB, the quit prompts (Cancel, without saving, with saving: the save file's time and bytes), hangar launch and runway revert, a save with the record cut out, Main menu.
5. **Finish**: `dotnet test Periapsis.sln` (two `Passed!` lines), Godot build, `pause`, `quicksave`, `boot`, `hub`, `input`.

## Report

Measured 2026-10-16 (temp roots; install-backed tests ran with `PERIAPSIS_KSP_INSTALL` set).

- `dotnet test Periapsis.sln`: Data 1,044 passed, Sim 2,897 passed (20 new in `Revert324Tests`), 0 failed.
- `pause`: passed. Kerbal X from the VAB editor: record VAB, Pad, launch UT 11700.70, craft text 37,726 chars, 73 parts. Launch file and autosave overwritten, Revert to launch: 73 parts, landed on the pad, UT 11700.99 a few frames later (flight had reached 11707.95), `revert.craft` equal to the record. F5 then F9: quicksave holds the node, the loaded flight has the same record. Revert to VAB: editor VAB with 73 parts, 0 vessels, UT 11700.70, record cleared. Quit prompt: Cancel kept the flight and quit 0 times; Quit without saving: `persistent.sfs` time and bytes unchanged; Save and quit: file rewritten with the record. Aeris 4A from the hangar: SPH and Runway, "Revert to SPH" offered, after a 500 s clock jump Revert to launch landed on the runway with UT back at 11708.2 (launch 11704.0 plus the wait). A save with the node cut out: no revert entries (Resume, Settings, Space Centre, Main menu, Quit). Main menu with Save: start menu shown, flight gone, save written, no quit counted.
- `quicksave` passed (UT error 0, position error 6.2e-8 m), `boot` (with `-pick-install`) passed, `hub` passed, `input` passed (the Esc check).
- Screenshots read: `pause-flight.png`, `pause-quit-prompt.png`, `pause-reverted-vab.png`, `pause-pre324.png`, `pause-main-menu.png`.
