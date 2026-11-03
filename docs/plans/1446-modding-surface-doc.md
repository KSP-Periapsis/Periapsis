# Plan 1446: the modding surface document

**Branch:** `1446-modding-surface-doc`
**Builds on:** `docs/12`, `docs/36`, `docs/40`, plans 1387, 1390, 1400 to 1406, 1431, 1440, 1441, 1442, 1443.

## Problem

What a mod can rely on was spread over a dozen specs and plan outcomes; a modder could not tell which module names, contract types or expression functions have a behaviour.

## Decisions

- One reference, `docs/42-modding-surface.md`: layout and load order, patching summary (links `40`), part modules, contract types and expression language, other surfaces, content-only mods, reporting, status by popular mod.
- The tables are generated from the registries (`ModuleBehaviourRegistry`, `B9PartSwitch.ImplementedModules`, `ConfigTypeRegistry`, `ExprLibrary`) by `sim/Docs/ModdingSurfaceDoc.cs` between `BEGIN/END GENERATED` markers.
  `tools/ModdingDoc` (`tools/modding-doc.sh` / `.ps1`, `--write` / `--check`) rewrites or checks them; `ModdingSurfaceDocTests` fails when a table is stale.
- The pack, behaviour and config-key text of a module is hand-written in `ModdingSurfaceDoc.ModuleNotes`; a registered module with no note makes the generator throw, so a new module cannot be added without its row.
- No behaviour change: the registries gained read-only accessors (`ExprLibrary` entries, `ConfigTypeRegistry.GenericKeys`).

## Results

See the counts block at the top of the document. Tests: `ModdingSurfaceDocTests` (3).
