# Inventory step 1: data reader and census

**Status:** DONE (plan 446). Roadmap: [`README.md`](README.md). Tests: `InventoryData446Tests` (reader on hand-written cfg text; the install census prints every denominator: 33 of 33, 371, 244 storable, 127 not storable, no unread keys).

## Goal

`data/` reads `ModuleInventoryPart` and `ModuleCargoPart` (and `ModuleGroundPart`, `ModuleGroundExperiment` as flags) from every part config, with a census that states denominators, so later steps take values from data and never from code.

## What is known (README section 2, `[C]`)

- `ModuleInventoryPart`: `InventorySlots`, `packedVolumeLimit`, optional `massLimit`, optional `DEFAULTPARTS` with repeated `name` keys (33 files).
- `ModuleCargoPart`: `packedVolume` (`-1` or positive), `stackableQuantity`, `reinitResourcesOnStoreInVessel`, `shellMass` (371 files).
- Both have more keys on some files (animation and colour keys seen next to `ModuleCargoPart`); the census must list every key it meets, not only these.

## Design

- Typed records `InventoryModuleData` and `CargoPartData`, attached to the part definition next to the existing module readers.
- `DEFAULTPARTS` read as an ordered list (repeated keys: the config container keeps order).
- Item catalogue: every part with `ModuleCargoPart` and `packedVolume >= 0` (a positive number); `-1` parts are listed in the census as "not storable `[H]`".
- Load via the install at runtime only; nothing from the install is committed.

## Checks

1. Census tool prints: files with each module (33, 371), key histogram per module, number of storable items, number of parts with `packedVolume = -1`, and zero unknown keys on the two modules after the reader is done.
2. Reader unit tests on hand-written cfg text (slots, limits, `DEFAULTPARTS` with two names, `-1`, stack 4).
3. Install-wide: every `ModuleInventoryPart` has slots and a volume limit (33 of 33).

## Risks

- Mod or variant parts add keys: unknown keys are kept, not dropped (step 3 round trip).
