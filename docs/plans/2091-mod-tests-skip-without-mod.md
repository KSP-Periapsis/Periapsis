# 2091: tests that read a mod's files skip when the mod is missing

**Status:** done (see Outcome).

## Problem

A full test run on a machine whose reference install is the stock game (the owner's desktop, 2026-11-27) failed 6 Data tests (TweakScale, the
aerodynamics mod's geometry patches, Kerbal Engineer's asset bundles). They read the mods' folders from the install with no guard. About 20 more
test classes read `PERIAPSIS_MOD_CORPUS` and returned early when it was unset, so they passed without testing anything. Three test projects had
their own `ModCorpusFact` attribute, each checking something different.

The owner (2026-11-27): having tests expect certain mods to be present is a bad idea; the same install on the laptop has them.

## Change

- `tests/Periapsis.Data.Tests/InstallTier.cs` (linked into the Sim tests): `[ModFact("<folder>", ...)]` and `[ModTheory(...)]` report a test as
  skipped, naming the folders, when no mod root holds them. `ModTier.Root(folders)` is `PERIAPSIS_MOD_CORPUS` when it holds every folder, else the
  reference install when it does; with no folders named only the modded copy counts. A test reads its files from `ModTier.RootRequired(folders)`,
  the root the attribute checked.
- The Data and Sim tests that read a mod's files use it; their early returns on a missing mod or corpus are gone.

## Not in this plan

- The mod host's tests (`modhost/Tests`) keep their own `ModCorpusFactAttribute` (they already report skipped: 182 in a stock run).
- `ScanCoverageFlightTests` (4 tests) fail on a stock run for another reason: the synthetic part's `SCANsat` module was run by the hand-written
  port that plan 1728 removed, and nothing reads it now. `PlaneHandling355Tests` (2) and `JetAltitude368Tests` (1) fail on `origin` at `64ce7cc7`
  as well. Neither is a missing-mod case.

## Outcome

Run against a copy of the owner's modded install (`PERIAPSIS_MOD_CORPUS`, 61 `GameData` folders, the laptop's CKAN file), the tests that used to return
early ran for the first time since plan 1728 and 25 failed. The owner then installed Near Future Exploration (the CKAN file had left it out). The 25:

- **Deleted, 19: tests of the hand-written ports plan 1728 removed** (it deleted 29 such files and missed these because they passed by returning early).
  Whole files: `ModuleBehaviourFlightTests` (curved panels, capacitors, 5), `ReactorFlightTests` (5), `SystemHeatFlightTests` (2), `MultiJettisonTests` (2).
  Methods: the variable-engine settings, formulas and unsupported-report tests of `ModuleEngineBehaviourFlightTests` (3; the shipped-numbers test stays),
  and the unsupported-report censuses of `ModuleStateVisualsTests` and `ModuleAnimationStateTests` (1 each). The behaviour now comes from the mods' own
  DLLs in the native host, which has its own tests.
- **Fixed, 4.** The Near Future tank-and-engine theory and the ion probe test name Near Future Exploration, whose probe core and tank they fly. The two
  craft tests (`B9PartSwitch673Tests`, `MissingPartsModules663Tests`) read every `.craft` under `Ships/` instead of the laptop-only `preexisting-ships/`.
  On the 67 craft the missing-parts test found a writer bug: a module kept verbatim (one the engine does not support) that has an action-group binding got
  a second `ACTIONS` block on every save (`E42` and three FAR craft, 1,331 kept nodes). `CraftActionGroups.Append` now merges into the module's own
  `ACTIONS` node (new test `ActionGroups375Tests.A_kept_module_s_actions_are_merged_not_appended_a_second_time`). Seven craft left from a 2025 Mk3
  expansion install name parts no pack installs; the test now checks they load without them with the notice.
- **Logged, 2:** the config patcher's gaps (`PatchApply660`, `PatchDialect659`), in `known-bugs.md`.

Numbers: quick tier Data 1,388, ModHost 554 (8 skipped), Sim 6,244 (1 skipped), 0 failed; build 0 warnings. The converted mod classes, modded copy:
Data 96 passed, 2 failed (the logged patcher gaps); Sim 57 passed, 4 skipped (the contract packs are not installed). Stock install: Data 84 passed,
14 skipped; Sim 45 passed, 15 skipped; 0 failed. Godot not built (no `sim/Presentation` change).
