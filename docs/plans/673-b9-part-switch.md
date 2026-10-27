# Plan 673: the B9 part switch module (phase 7 of plan 623)

**Branch:** `673-b9-part-switch`
**Approval:** plan 623 approved 2026-10-24; the owner pre-approved this phase.

## Problem

After plan 663 the pack's plugin module `ModuleB9PartSwitch` was inert: FuelTanksPlus tanks, whose patches remove their own `RESOURCE` nodes and leave the fuel to the switcher,
loaded with no fuel and their full dry mass, and every Mk2 expansion part with a hatch/variant switcher drew all its sub-models together.

## Source of truth

Configs and the mod's public documentation only (its README, `DefaultTankTypes.cfg`, `CHANGELOG.md` and the pack patches that use it); no plugin file is opened, no decompiled code is read.
The saved form is checked against the pack's own craft files (`currentSubtype = ...` next to `moduleID`). **Finding:** the saved text is not always the config's `name`: it is the
subtype's displayed text (a name that is a `#LOC_` key, or a title such as "Liquid Fuel" beside `name = LF`). A saved value matches a subtype by name, title, or either's `en-us` text
(`B9PartSwitch.Matches`, needs `LocalizationDictionary.Ambient`). Corpus: 19 of 19 saved subtypes in the nine craft files match (1 of 19 matched by plain name alone).
Corpus numbers: 68 parts with a switcher, 54 with a tank, 43 hold resources by default, 18 hide objects by default, 5 have several switchers, 19 tank types.

## Change

- **`data/Parts/B9PartSwitch`** (static reader and resolver, records `B9TankType`, `B9Subtype`, `B9SwitchModule`, `B9Resolved`):
  - `B9_TANK_TYPE` nodes (`tankMass`, `tankCost` per unit of volume, `RESOURCE { name, unitsPerVolume, percentFilled }`, `percentFilled`).
  - A module: `moduleID`, `baseVolume`, `parentID`, `tankType` (module default) and its `SUBTYPE`s: `name`, `tankType`, `addedMass`, `addedCost`, `volumeAddedToParent`, `percentFilled`,
    `defaultSubtypePriority` (highest wins, first on a tie: the default for a fresh part), `transform` lines, own `RESOURCE` nodes (override or add).
  - Resolution: volume = `baseVolume` + the `volumeAddedToParent` of every child module's active subtype; resources hold `volume x unitsPerVolume` (starting at `percentFilled`: resource,
    then subtype, then tank type, else 100); mass = `mass` + `addedMass` + `volume x tankMass`; cost likewise **[H]**; every resource any subtype can hold is the switcher's (the part's own
    `RESOURCE` of that name is replaced, one the active subtype lacks is removed); a transform any subtype names is managed: shown for the active subtype's, hidden otherwise, and a
    transform several modules manage shows only when all of them show it.
- **`PartDefinition`**: `B9Modules`, `B9State`, `B9HiddenTransforms`; `PartCatalogue` binds every switched part to its default subtype at build (`SourceNode`'s `mass`, `cost` and
  `RESOURCE` nodes, `MassTonnes` and `Cost` become the switcher's), `WithB9Choices` gives a copy for one placed part's saved subtypes (the way `WithVariant` does). `PartCatalogue.B9TankTypes`.
  `PartVariantsData.IsObjectActive` and the three box/hull/drag-cube readers honour the hidden objects; `PartVisibility.Apply` (Godot) shows and hides them.
- **`ModuleSupport`**: `ModuleB9PartSwitch` and `ModuleB9PartInfo` are known by name (`B9PartSwitch.ImplementedModules`; phase 6 said to add a reimplemented module there). `KeptNodesOf` keeps
  the unsupported modules' nodes and these (the saved `currentSubtype` must survive an editor save and a flight save, as the editor writes no choice); the editor loader and
  `CraftAssembly.Build` use it. `CraftAssembly.Build` binds a craft part to its saved subtypes, so a saved non-default subtype sets the launched mass.

## Not done (inert, labelled)

Texture, material, node and transform-offset modifiers of a subtype, module switching inside a subtype (`MODULE`/`IDENTIFIER`), drag cube updates, `upgradeRequired` gating, the PAW
groups and **the player's own subtype switch in the editor and in flight** (no UI; a placed part keeps what the craft saved, a fresh part takes the default subtype). Cost is **[H]**.
The saved choice is applied to mass and resources (launch assembly), not yet to the drawn objects of one placed part (the drawing binds the catalogue definition's default).

## Tests

`B9PartSwitch673Tests` (Sim.Tests, 10): default subtype mass/cost/resources (FuelTanksPlus-style tank with the base mass cancelled by `addedMass`), another subtype (the shared definition is
not changed), a structural subtype, `percentFilled`, transforms shown/hidden per subtype and across two modules, parent volume and a subtype resource, the module known and kept while another
module stays inert, a saved `currentSubtype` deciding the launched mass, the module node through the editor and back unchanged, and the **corpus** test (`PERIAPSIS_MOD_CORPUS`).

## Outcome

See plan 623 phase 7 and `docs/00-project-plan.md`.
