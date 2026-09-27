# 056 task — quicksave / quickload

Plan: `056-quicksave.md`. Read it first. Branch: `056-quicksave`. Stop before committing. C# 9 in
`unity/Assets/**`. After any `data/` or `sim/` change run `powershell -File unity/sync-plugins.ps1`.

Read before starting: `unity/.../SettingsUI.cs` (`OnSaveGame`, `RefreshFromSettings`, button
creation); `unity/.../GameSaveService.cs` (`CreateSlot`, `TryGetSlot`, `EnumerateSlots`);
`unity/.../EditorLaunchHandoff.cs` (`RequestResume`, `WorldEntryIntent`); `DemoFreePlayHost.cs`
(`Start` resume block around 460–580, `Update` around 789, `RevertToPad`);
`data/Settings/InputActionCatalog.cs` and its tests.

### Block 1 — catalogue, bindings, investigation
- [x] Add `flight.quicksave` (F5) and `flight.quickload` (F9) as normal (non-dev) flight actions.
- [x] Remove `flight.dev_spawn_docking_pair` and `debug.toggle_com_markers` from the catalogue and
      from `InputBindings`. Update `InputActionCatalogTests`; keep the "no duplicate default key" check.
- [x] Find out whether the resume path (or the start-menu load) sets `WorldState.ActiveSaveSlot`, and
      how the world scene is reloaded today (scene name, who calls `SceneManager.LoadScene`). Report it.
      **Finding:** StartMenuUI.HandOffToResume sets `WorldState.ActiveSaveSlot = slot` before loading.
      DemoFreePlayHost.Start resume path does NOT touch ActiveSaveSlot. Scene reloads via
      `SceneManager.LoadScene("WorldScene")` (synchronous). Quickload preserves ActiveSaveSlot across
      the reload by restoring it after LoadScene returns.

### Block 2 — one save routine
- [x] Move `OnSaveGame`'s body into one routine that takes a slot and returns success or a reason.
- [x] The Esc-menu Save button calls it with the active slot (creating one as today). No behaviour change.

### Block 3 — quicksave
- [x] `GameSaveService`: get-or-create the fixed quicksave slot (display name "Quicksave", fixed slug;
      never a `-1` suffixed copy).
- [x] F5 in flight only calls the save routine on that slot. It does not touch `ActiveSaveSlot`.
- [x] `FlightMessage`: one line of text, about 2 s, fades. "Quicksaved" or "Quicksave failed: <reason>".

### Block 4 — quickload
- [x] F9 in flight only: no quicksave → "No quicksave yet", nothing else. Otherwise "Quickloading…",
      `RequestResume(quicksave slot)`, reload the world scene.
- [x] After the load, `ActiveSaveSlot` is what it was before F9 (carry it across the reload if the
      resume path changes it).
- [x] No confirm unless the user chose one at approval.
- [x] Sync plugins, Unity console clean. **Stop. Ask the user** to test F5 → fly → F9.

### Block 5 — Debug section
- [x] Esc menu "Debug" group, flight only: "Spawn docking pair" (calls `SpawnOrbitalDockingPair`),
      "Toggle CoM markers" (calls the renderer's toggle). Keys no longer do either.
- [x] List the remaining `debug.*` / `flight.dev_*` bindings in the hand-off as candidates for later.

### Block 6 — docs
- [x] `known-bugs.md`: close "Quicksave / quickload on F5 / F9" with what was built.
- [x] Stop before commit. Hand off with the test results and what the user should check.

### Review fixes (2026-09-27)
- [x] `FlightMessage`: `UnityEngine.UI` using, no raycast target, `DontDestroyOnLoad`, pending
      message shown once frames settle; `DemoFreePlayHost`: `UnityEngine.SceneManagement` using.
- [x] **Pad quicksave loaded 50 m up with no space centre (user test).** Cause: 051's
      `ApplyLoadedVesselState` reset `SpawnedOnPad` unconditionally, which removed the pad deck
      and stopped the host building the site. A craft loaded inside the pad footprint now comes
      back on the pad. Test `Resume_of_a_craft_saved_on_the_pad_is_back_on_the_pad_deck` failed
      before and passes after (12.63 m saved, 12.63 m after 2 s resumed, landed). Sim 1263/1263.

