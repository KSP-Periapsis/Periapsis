# 2158: Community Category Kit's part-list filters reach the editor

**Status:** on branch `2158-category-kit` (from `origin/main` at `2a6f54c6`). Approved by the owner ("continue fixing" the mod-support gaps).
**Fixes:** the `CommunityCategoryKit` row of `sim/Docs/ModCompatibilityNotes.cs` ("a mod's filter is kept as data and shows no button").

## Problem

Community Category Kit (CCK) adds editor part-list filters from config (`CCKExtraFilterConfig` items: a name, a tag, a normal and a selected icon; Near Future
Launch Vehicles, KIS, KAS and SCANsat each give one). The rating said its filter "shows no button". Three links of the chain were missing.

## 1. How CCK registers a filter (IL read with `docs/analysis-tools/modil`, nothing decompiled or copied)

- `CCK.FilterManager` is an addon that starts once at the main menu. Its `Awake` reads the two config nodes (`CommunityCategoryKit/common-filters/CCKCommonFilterConfig`
  and `.../extra-filters/CCKExtraFilterConfig`, merged by the patches of the mods that use it), builds one `PartsFilter` per `Item` (tag lower-cased, title = the item's
  `name`), and tests every loaded part with a prefab through `PartsFilter.CheckPart` (the part's `tags` string contains the filter's tag, plan 1995).
- A filter that holds at least one part adds a handler to `GameEvents.onGUIEditorToolbarReady`. The handler (`PartsFilter.SubCategories`) finds the category in
  `PartCategorizer.Instance.filters` whose button's `categorydisplayName` is `#autoLOC_453547` (the original's "Filter by function"), logs an error when there is none,
  and calls `PartCategorizer.AddCustomSubcategoryFilter(parent, title, title, icon, avParts.Contains)`; the icon is `RUI.Icons.Selectable.Icon` made from
  `GameDatabase.GetTexture` of the two icon names.

So CCK adds no top-level button: each filter is a **subcategory of the function filter**, with a picture, a name and a test.

## 2. Why nothing reached our editor

1. `GameEvents.onGUIEditorToolbarReady` was declared and never fired, so `SubCategories` never ran.
2. `PartCategorizer.Instance.filters` was empty, so even a fired handler would have found no function category (its error line).
3. `AddCustomSubcategoryFilter` dropped the `filter` delegate and the icon (plan 1752 kept names only), and nothing carried the result to the head: the
   editor's part list (`CataloguePanel`) had one fixed category bar.

## 3. Change

- `modhost/Stubs/Assembly-CSharp/GameUi.cs`: `PartCategorizer.Instance.filters` starts with the function category (`#autoLOC_453547`); a category keeps its test,
  its icon and its parent; `DeleteSubcategory` removes it from the parent; `PeriapsisBeginEditor` / `PeriapsisEndEditor` tag what a mod adds during the editor's
  toolbar-ready pass and take the last start's away at the next one (the game builds its categorizer again with the editor; CCK's handler stays registered, so a
  second editor visit would otherwise add every filter twice).
- `modhost/Runtime/NativeModuleProvider.cs`: the editor scene start fires `onGUIEditorToolbarReady` after the engineer's report event; `PartFilters()` runs each
  mod test once over `PartLoader.LoadedPartsList` (a throwing test is caught and logged by the runtime's guard) and returns `ExternalPartFilter` records: key, group
  (the parent's localised name), title (localised), picture (the host's published pixels, else the texture's database name), and the part names.
- `sim/World`: `ExternalPartFilter` record and `IExternalModuleProvider.PartFilters()` (default none): engine-neutral, no engine reference (ADR-002).
- `godot/Scripts/Ui/CataloguePanel.cs`: `SetModFilters` puts one icon-bar button per filter between the part categories and Subassemblies: the mod's picture, the
  filter's name as the tooltip (an icon with a tooltip, as the compact-control rule asks), and a press lists the accepted parts that the editor lists, in name order,
  through the same grid, size chips, sort and locked-part rules as a category. `VesselEditor.RefreshModFilters` is called by `Boot.EnterModScene` after the provider
  entered the editor scene.

Design choice [H]: our part list is one flat category bar (the function filter is the bar itself), so the filter buttons sit beside the function categories rather
than inside a nested "Filter by function" window. Their meaning is the original's: a part is listed when the mod's own test accepts it.

## 4. Tests

- `modhost/Tests/EditorShipTests.cs`, `A_category_kit_filter_reaches_the_head_with_its_parts_and_picture` (`[ModCorpusFact]`): no filter before an editor start;
  after it, five filters (Containers, Kerbal Attachment System, EVA Items, NFLV, SCANsat) each with a title, a picture and parts; the EVA Items filter lists exactly
  the parts whose tags hold `cck-eva-items`; a second editor start does not add them again. Failed before (no `PartFilters`), passes after.
- Harness `-harness editor-part-mods -mods-category-filters 1` (`EditorCheck.ModScenes.cs`): a button per filter with its picture and tooltip, a press lists exactly
  the accepted parts the editor lists; picture `editor-category-filter.png`.

## Not done

- Top-level custom categories a mod adds (`AddCustomFilter`, Kerbal Planetary Base Systems) are recorded but not drawn: they have no test of their own.
- A filter does not combine with another category's filter (the original's "and" of two selected filters); a button lists one filter's parts.
