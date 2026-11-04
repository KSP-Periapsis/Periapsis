# Plan 1471: editor part hover (raw names, mod line, card look) and engines filed as tanks

**Branch:** `1471-editor-part-hover`. **Task doc:** `1471-editor-part-hover-task.md`. **Builds on:** plans 554 (part info on hover), 1461 (language), 1393 (mod keys).
**Provenance:** none needed: text read from the mods' own config files and shipped `.version` files; no mod code opened.

Owner, testing with mods: some parts show their internal name, the hover should say which mod a part comes from and look better; argon, xenon and "kerosene" (LOX + LiquidFuel) engines were in the fuel tank category.

## 1. Raw names: the cause

`LocalizationDictionary.IsAutoLocReference` (plan 1393) matched only `#LOC_...` and `#autoLOC_...` words (`^#(?:auto)?LOC_\w+$`). A mod's title key is any `#` word: Fuel Tanks Plus writes `title = #FTP-TPtankCube050-titl` (a hyphen, no `LOC_`),
so `PartNameResolver` never asked the dictionary and fell back to the part's `name`. The same test gates every other label read through the dictionary, so action names, resource titles and the like lost mod keys the same way.
Fix: any `#` word with no space is a tag (`^#\S+$`), as in the original. One change, no per-part code.

Census (modded copy `KSP-modtest`: Fuel Tanks Plus, Mk2 Expansion, B9PartSwitch, CommunityResourcePack; the install-tier-free test `PartTitleCensusTests`, `PERIAPSIS_MOD_CORPUS`): listed parts showing a raw name **48 of 591 before, 0 of 591 after**
(all 48 were `#FTP-...` keys). The Restock and Near Future copies the owner uses are not on this machine, so the Restock pug itself was not reproduced; its key form is not known to me. Any `#` word now resolves, whatever its shape.

## 2. Engines in the tank category: the cause

`PartCatalogueQuery` folded `category = Propulsion` into `FuelTank` on the evidence of the stock install (every stock part with it is tank-like). The original's Propulsion is the combined engines-and-tanks filter, and mods
put engines in it (Mk2 Expansion's lift fans and turboprop; the owner's Near Future electric and LOX + LiquidFuel engines). Not a propellant classifier: the category key alone decided it.
Fix: a part with `category = Propulsion` and an engine module (`ModuleEngines*`, `FSengine`) is listed under Engine; any other Propulsion part stays under FuelTank (the stock 47 are unchanged).
Census on the modded copy: 27 parts say Propulsion, **3 move to Engine** (`M2X_FuselageLiftFan`, `M2X_LiftFan`, `M2X_Turboprop`). Whether the owner's argon, xenon and kerosene engines carry `category = Propulsion` could not be checked (Near Future is not on this machine);
the owner's description (engines in every property, no propellant of their own, listed with the tanks) matches this one rule, and no other code classifies by propellant.

## 3. Mod line

`PartDefinition.Origin` (set by `PartCatalogue.FromDatabase` from the file the part sits in): `Stock` for `Squad` and `SquadExpansion`, else the `NAME` of the first `.version` file in the mod's folder with a trailing " by <author>" removed
(`ModOrigin`, `data/Content`), else the folder name. A patch-made part belongs to the folder of the patch file. Shown as a dim line under the title.

## 4. The card

`PartInfoLines.Card` gives the title, origin and label/value rows (`PartInfoRow`); `For`/`Text` are built from it, same lines as before. `PartInfoCardView` (godot/Scripts/Ui) draws it through UiKit/UiTheme: heading-size title, dim origin, a thin rule, rows with a dim label left and the value right, notes
(lock words in the warning colour, a contract test in the good colour, the right-click hint) under a second rule. A catalogue tile is a `PartTile` whose `_MakeCustomTooltip` returns the card (the engine draws the tooltip panel, `UiKit.TooltipStyle`); `TooltipText` stays the same facts as plain text
(the engine needs it to ask for the card; harness checks read it). The placed-part info beside the cursor in the editor uses the same card.
Labels and notes are `#PERI_pi_*` keys in seven languages (31 keys; inserted after the first block line so plan 1468's appends do not collide); the key test now scans `data/` too.

## 5. Outcome

See the task doc for tests. Harness `editor-catalogue` with `PERIAPSIS_HOVER_PARTS=liquidEngine_v2,M2X_Turboprop,TPtankCube050` on the modded copy takes `editor-catalogue-hover-<part>.png` (stock: "Stock" line; modded: "Mk2Expansion" / "Fuel Tanks Plus (FTP)").

## 6. Update with the owner's full mod set (`KSP-modtest`, 1,239 listed parts)

- **Raw names:** `#` titles the old pattern refused and the dictionary holds: **399 of 1,239 before, 0 after**. `restock-engine-125-pug` (ReStock Plus) has `title = #LOC_RestockPlus_restock-engine-pug_title`, a hyphenated key: now "LV-303 'Pug' Liquid Fuel Engine", origin `ReStockPlus`. The earlier 48 of 591 (Fuel Tanks Plus) are part of the same cause.
- **Engines in tanks:** 75 parts say `category = Propulsion`; **38 have an engine module and move to Engine** (argon and xenon ion engines, MPDT, PIT, VASIMR, the Near Future launch-vehicle engines including the `kero` one, lift fans, turboprops, Firespitter VTOL and rotor engines). The other 37 stay under tanks.
- **Numeric category:** 28 B9 Aerospace HX parts say `category = 2`; they were listed under Other, now Structural (`PartCatalogueQuery.NumericCategories`, the original's `PartCategories` numbering `[P]`: order taken from the public modding docs via the lead, not verified against game files).
- **Landing gear under Utility/Structural** (8 Firespitter parts declare it themselves): left as the config says (owner decision); no rule added. 17 gear parts already list under Ground.
- Card: autowrapped labels now carry a minimum width, or the tooltip asked for a height of one line per word (a tall empty panel); the card fits its content and sits below the cursor (`editor-catalogue-hover-<part>.png`, viewed for the pug, the Fuel Tanks Plus tank, the stock tank, the stock engine, the Mk2 turboprop).
