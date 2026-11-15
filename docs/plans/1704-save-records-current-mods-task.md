# Task 1704: a save records the mods loaded now

Implements `1704-save-records-current-mods.md`.

1. `sim/Save/GameFolder.cs`: `WriteSavePoint(..., ModSet? mods = null)`; when given, `mods.Write(gameDir)` after the save files are written.
2. `sim/Presentation/FlightSavePoint.cs`: `Write(..., ModSet? mods = null)` passes `mods` to `WriteSavePoint`.
3. `sim/Presentation/FlightSaveService.cs`: `Quicksave`, `NamedSave`, `Autosave` take `ModSet? mods = null` and pass it on.
4. `godot/Scripts/Boot/QuickSave.cs`: `Func<ModSet?>? LoadedMods`, passed to every save.
5. `godot/Scripts/Boot.cs`: sets `LoadedMods` to `LoadedModsForSaves` (`ModSelection.LoadedOf` of the installed folders, read once per process).
6. Test: `tests/Periapsis.Sim.Tests/GameFolderTests.cs`, `A_save_records_the_mods_loaded_now_so_a_load_with_them_is_not_asked_about` (save A, load A silent; save after loading B, the list becomes B, load B silent, load A asked about; a save naming no set keeps the list). The diff itself (`ModSetDiff.Compare`) is unchanged and already tested in `tests/Periapsis.Data.Tests/ModSetTests.cs`.
