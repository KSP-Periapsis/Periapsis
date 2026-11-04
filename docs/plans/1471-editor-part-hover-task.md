# Task 1471: editor part hover

- [x] Raw names: `IsAutoLocReference` accepts any `#` word; 48 of 591 raw names before, 0 after (modded copy).
- [x] Propulsion parts with an engine module list under Engine (3 of 27 Propulsion parts in the modded copy).
- [x] `ModOrigin`, `PartDefinition.Origin`, set in `PartCatalogue.FromDatabase`.
- [x] `PartInfoLines.Card`, `PartInfoCardView`, `PartTile` custom tooltip, placed-part info uses the card.
- [x] 31 `#PERI_pi_*` keys in seven languages; `OwnTextTests` scans `data/`.
- [x] Tests: `PartOriginTests` (3 + theory), `PartCatalogueQueryTests` (engine in Propulsion), `PartTitleCensusTests` (key forms, census), `PartInfoLines554Tests` joins the `LanguageState` collection.
- [x] Harness: `editor-catalogue` `PERIAPSIS_HOVER_PARTS`.
- [x] `docs/00-project-plan.md`.
