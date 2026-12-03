# 2158 task: Community Category Kit's part-list filters

Plan: `2158-category-kit.md`. Branch `2158-category-kit`.

- [x] Read CCK's registration path from its IL (`modil`).
- [x] Stub: function category in `PartCategorizer.Instance.filters`; categories keep test, icon and parent; editor-start tagging.
- [x] Provider: fire `onGUIEditorToolbarReady` at the editor scene start; `PartFilters()` returns the filters with their parts.
- [x] Sim: `ExternalPartFilter`, `IExternalModuleProvider.PartFilters()`.
- [x] Head: `CataloguePanel.SetModFilters`, `VesselEditor.RefreshModFilters`, called after the editor scene start.
- [x] Test in `EditorShipTests`; harness `-mods-category-filters`.
- [x] Quick tier (Data 1391, ModHost 663, Sim 6350 passed, 0 failed), targeted tests with `PERIAPSIS_MOD_CORPUS` (EditorShipTests, KpbsFromDllTests, KisEditorContainerTests, ModScenesTests: 13 passed, 1 skipped), godot build `--no-incremental` and the solution: 0 warnings.
- [x] `ModCompatibilityNotes` CommunityCategoryKit row (Works); `docs/43-mod-compatibility.md` regenerated.
- [x] Harness `-mods-category-filters 1` with `-mods CommunityCategoryKit,KIS,KAS,SCANsat,NearFutureLaunchVehicles`: five buttons (Containers, Kerbal Attachment System, EVA Items, NFLV, SCANsat), each with its picture and tooltip; the NFLV press lists 76 of its 78 parts (the other two are not in the editor's list), "76 parts in NFLV"; 0 failures.
