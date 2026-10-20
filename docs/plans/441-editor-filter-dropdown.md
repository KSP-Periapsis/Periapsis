# Plan 441: editor size filter as a dropdown

Owner request: the VAB/SPH part-list filter row (the size chips of plan 412) only just fit on one line. The chips are replaced
by one `OptionButton` ("SizeFilter") that shows the active filter: "All sizes" or one profile with its part count. The category
icon bar is unchanged. The selection is kept across category changes and searches, as the chips were (`_sizes` is not cleared).

- Behaviour change: the chips allowed several sizes at once; the dropdown is single-select (the owner asked for one dropdown
  showing the active filter's name).
- `CataloguePanel`: `SizeDropdown`, `SetSizeSelected`, `ClearSizes`; `SizeChipButton` is gone. No UiKit edits (a plain
  `OptionButton`, as in `CraftPicker`, themed by the global theme).
- `EditorCheck.Catalogue` updated to drive the dropdown.
