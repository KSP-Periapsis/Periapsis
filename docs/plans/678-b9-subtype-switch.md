# Plan 678: the player switches a B9 subtype (follow-up of plan 673)

**Branch:** `678-b9-subtype-switch`
**Approval:** owner pre-approved (2026-10-27).

## Problem

Plan 673 left the B9 part switch without a way for the player to change a placed part's subtype, and the drawing bound the catalogue's default subtype, so a part saved in another
subtype was launched with the right mass and resources but drawn with the default objects.

## Source of truth

Plan 673's reading (the pack's configs and the mod's public documentation; no plugin file). The docs we read name no key that allows a switch in flight, so **flight switching is not
implemented** (editor only); if a per-module flight key turns up in a config it belongs to a later plan.

## Change

- **Choice storage.** The choice is the entry's kept module node (`EditorAssemblyDraftEntry.KeptModules`, plan 673/663), so a save writes it and a launch binds it with no new field.
  `B9PartSwitch.WithChoice` sets `currentSubtype` on the node of a module id (adds the node for a fresh part, keeps every other child), written as `SavedText` (the subtype's displayed
  text: title, else name, through the language file, as the pack's own craft files hold it; `Matches` reads either back). `ChoicesOf` (shared per node list), `SameChoices`.
  `PartDefinition.WithSavedB9(kept)` binds a definition to a kept list.
- **`sim/Craft/EditorB9Rules`**: `Select(draft, entry, part, moduleId, subtypeName)` sets the choice on every member of the entry's symmetry set (`GetGroupMembers`, the draft's own group path;
  no mirroring code changed), sets each entry's mass to the part's in that subtype (plus the variant's delta), drops the fills. `BoundPart`, `ActiveOf`.
- **Part window** (`PartWindowModel`: `B9Switches`, `PartWindowB9Row`, `EditorActionB9Prefix`, `B9Action`; `BuildEditor`/`ApplyEditor` bind the part to its saved subtypes first, so the fill
  sliders are the subtype's tanks): one dropdown per module with two or more subtypes, same pattern as the variant dropdown (`PartWindow`, `UiKit`/`UiTheme`); label from
  `switcherDescription`, options by subtype title, a dim mass/cost/contents line under the last. The head redraws through the existing `VariantChanged` path.
- **Cost, save, load.** `CraftCostRules` (`CostedPart.B9Choices`) costs the saved subtype in a draft, a craft text and a vessel; the craft writer writes fills against the bound part; the
  loader gives a part saved in another subtype its mass; `EditorVariantRules` keeps the subtype's mass when a variant is chosen afterwards.
- **Drawing.** `RenderPartSnapshot.B9Choices` (from the part's kept nodes), `PartVisibility.Apply(..., b9Choices)` (memoised, in-place update when the choice changes in flight),
  `EditorScene` passes the entry's choices; a part with a switcher builds the model's inactive objects hidden (`buildInactive`), so a subtype can show them.

## Not done

Hull, drag cube and mesh bounds of a placed part still read the default subtype's objects; texture, material and node modifiers; a switch in flight; no mod corpus was available here
(`PERIAPSIS_MOD_CORPUS` unset), so everything is checked on hand-written fixtures.

## Tests

`B9Switch678Tests` (Sim.Tests, 9): `WithChoice`, a switch on a symmetry set (choice, mass, fills, window row, detail line, sliders), refusals, one-subtype module has no switch and a
second module is a second switch, save and load round trip with launch mass and snapshot `B9Choices`, cost of draft and craft text, variant after subtype, content comparison.
Harness `editor-variants` (step `EditorCheck.B9Switch.cs`): a fixture part (two switchers) on the stock twin-shroud model, a stacked symmetry pair switched through the dropdowns: objects
drawn (tall shroud and large truss for "Truss mount"), masses 0.04 t / 0.5 t / 0.04 t, 400 units of fuel, saved `currentSubtype` text, load back; 0 failures. Picture `editor-b9-switch.png`.

## Outcome

See `docs/00-project-plan.md` item 107.
