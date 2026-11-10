# Plan 1600: language support, slice 6 (the leftovers the owner saw)

**Branch:** `1600-language-leftovers`. Task doc: `1600-language-leftovers-task.md`. Stub: `backlog/language-support.md`. Owner (2026-11-10) asked for the known language leftovers to be fixed; no approval stop.

## Problem

After plan 1595 a player in ru or zh-cn still read English in: the editor's tool row (Place, Move, Rotate, Re-root, Clear, Subassembly, CoM, CoT, CoL), the stage cards (`Stage 7 (current)`, `Total dV`), the `VERTICAL VELOCITY` caption, the editor's staging column, symmetry bar, catalogue count line and sort names, the craft summary pill; two Russian tool-rail labels were wider than the rail; and the sim built many texts from English parts (facility-limit and launch refusals, control refusals, manoeuvre panel title, resource-transfer refusals, flight messages for signal loss, blackout, g-force, funds, tech, items, joints, crew levels).

## Change

- `data/Strings`: 1498 to about 1700 keys, each in all seven languages.
- Head: `EditorToolStrip`, `EditorStagingColumn`, `SymmetryBar`, `CataloguePanel`, `VesselEditor` (summary), `NavballView`, `ManoeuvrePanel` read keys. Plural texts stay one key per English form (singular/plural) where English output must not change; other languages fold the count.
- Sim: `EditorStaging`, `EditorCondition.DisplayLabel`, `FacilityViolation.Text`, `FacilityLimitRules`, `FacilityLimitKeys.Label`, `FacilityLimits.Lines`, `ControlRules`, `ManoeuvreEditing` (`AxisLabel`, title, total), `CrewTraits` refusals, `ScienceRules` refusals and lab status, `DemoFreePlaySession` facility, transfer and flight messages read `OwnText` directly (the data layer is engine-free, so no new mechanism).
- Tool rail: ru "Скан-карта" and "Скан-данные"; es, pt and fr scan labels shortened the same way.
- English wording is unchanged; the English-comparing tests still hold.
