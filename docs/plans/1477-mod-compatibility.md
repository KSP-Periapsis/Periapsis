# Plan 1477: mod compatibility page

**Branch:** `1477-mod-compatibility`. **Pre-approved** (owner, 2026-11-04): "add to documentation which mods we have tested and what their status is."

## 1. What

`docs/43-mod-compatibility.md`: one row per top-level mod folder of the owner's test copy (`KSP-modtest`, installed through CKAN): name and version (from the `.version` file), status (Works, Works with gaps,
Broken, Not loaded; defined on the page), parts loaded, parts with an unsupported module and which modules, open bugs and gaps, and the plans that touched the mod. It cites `42` for per-module tables instead of repeating them,
and states the owner's dependency rule (popular mods first; a dependency only as far as the popular mods use it; Kerbal Actuators' sample arm and crane, and Firespitter's wings, wheels and engines, are left out by decision).

## 2. How the numbers are made

`ModCompatibilityDoc.Census(copyRoot)` (`sim/Docs`) boots the config database with every mod enabled, builds the part catalogue and counts per folder (parts by the folder their config sits in after the patch pass;
unsupported modules through `ModuleSupport.UnsupportedOf`). `tools/ModdingDoc --mods <copy-root> --write|--check` (and `tools/modding-doc.ps1 -Mods`, `.sh --mods`) rewrites or checks the generated block;
`--mods-census` prints the raw counts. The hand-written columns are `ModCompatibilityNotes` (a folder with no note makes the generator throw). `ModCompatibilityDocTests`: five install-free tests (table shape, totals,
`Apply` idempotent, stale detection, missing marker) and one `[ModCorpusFact]` that checks the committed table against the census when `PERIAPSIS_MOD_CORPUS` names a copy.

## 3. Outcome

30 mod folders: Works 10, Works with gaps 13, Broken 1 (Firespitter, by the dependency rule), Not loaded 6 (libraries and IVA content). 912 parts, 160 declare a module with no behaviour. Plan 1472 (modded part visuals)
was still open when written: its bugs are listed as open "plan 1472" on the ReStock, ReStockPlus, Near Future Launch Vehicles, Near Future Aeronautics and Mk2 Expansion rows.
