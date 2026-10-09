# 081 task — stock craft open in the editor

Read `docs/plans/081-stock-craft-editor-load.md` first. Follow `AGENTS.md` (stay inside the repo; the install is
reached only through tests' `KspCorpus` and the game/harness; C# 9 under `unity/Assets`; no `==` on floats; no
trademarks in project-authored text). Branch `081-stock-craft-editor-load` is checked out. **Do not commit.**

## Context to read

- `data/Parts/PartCatalogue.cs`, `tests/Periapsis.Data.Tests/PartCatalogueTests.cs`
- `sim/Craft/EditorAssemblyDraftCraftLoader.cs` (all passes), `sim/Craft/EditorAssemblyDraft.cs` (`AttachAt`,
  `IsNodeOccupied`, `PlaceRoot`)
- `sim/Craft/CraftAssembly.cs`: `Build` (the `link` parent map ~lines 112–175), `ReadAttachLinks`,
  `OtherInstanceId`, `ToDefinitionNodeKey`
- `data/Craft/CraftPart.cs` (`Links`, `AttachmentNodes`, `GetValues`), `data/Craft/CraftDocument.cs`
- `tests/Periapsis.Sim.Tests/EditorAssemblyDraftCraftLoaderTests.cs`, `StockCraftEditorLoadTests.cs` (new, baseline 12/59)
- `unity/Assets/Periapsis/Scripts/VesselEditor/PartCatalogueUI.cs` (~line 389), `PeriapsisHarness.cs`
  (`EditorLoadCraft` ~4379, `ListStockCraft` ~2814)

## Block A — catalogue

- [x] `FromDirectory`: enumerate as today but process non-`zDeprecated` files first, then `zDeprecated` ones (each
      group in the current sorted order). Remember which definitions came from `zDeprecated`.
- [x] Constructor overload or optional parameter carrying the deprecated set; existing constructor unchanged in
      behaviour (nothing deprecated).
- [x] `ListedParts`: `Parts` minus deprecated, same order. `IsDeprecated(name)` helper (normalised like `TryGet`).
- [x] Class doc: deprecated parts are read last, resolve for craft files, never listed.
- [x] Tests: replace `FromDirectory_skips_zDeprecated_folder` with tests that a deprecated-only part resolves via
      `TryGet` and is absent from `ListedParts`, and that a name in both trees resolves to the current definition
      even when the deprecated path sorts first.

## Block B — loader

- [x] Parent map from `link` (as `CraftAssembly.Build` does). Fallback when the craft has no `link` at all:
      today's `attN`/`srfN` resolution. Every other-part id passes through `CraftAssembly.OtherInstanceId`
      (attN, srfN, back-pointer search, `sym`).
- [x] Attach order: breadth-first from the root over the parent map. A part with no resolvable parent is still a
      problem ("unresolved parent attachment"), as today.
- [x] Node keys: from the attach links (`ReadAttachLinks` gives node key + other id + surface flag). Parent node =
      the parent's link to the child; child node = the child's link to the parent. Surface parent (`attm = 1` or
      only an `srfN` to the parent) → `node_attach` path as today. If no link names the nodes, use today's back-
      pointer / `InferChildNode` logic.
- [x] No-throw rule: before `AttachAt`, if the parent node key is occupied (`IsNodeOccupied`) or not on the parent
      definition (and not a surface key), attach through the surface path with the synthesised node. Record a
      warning string. Same for a child node that is missing.
- [x] `LoadResult.Success` gains an optional `Warnings` list (empty by default); existing callers unchanged.
- [x] Unit tests: stock-style `attN` values with `_x|y|z` tails; a child listed before its parent; an occupied node
      falls back with a warning instead of throwing; existing tests stay green.
- [x] `StockCraftEditorLoadTests`: change the assertion to the plan's target. Compute, from the install, the set of
      part names defined anywhere in `GameData` (walk every `*.cfg` with `PartCatalogue.FromConfigFile`). A craft
      may fail only if every problem is "Missing part: X" with X not in that set. Print loaded / excluded /
      failed counts and the total warning count. Expect 0 failed.

## Block C — editor picker and harness

- [x] `PartCatalogueUI`: `_allParts` from `ListedParts`.
- [x] Harness `EditorLoadStockCensus()`: every `Ships/VAB` and `Ships/SPH` craft of the configured install through
      the same code as `EditorLoadCraft` (it may call it, or share a helper that does not replace the draft for
      every file; replacing is fine too). Return "N of M loaded", one line per failure with its first problem, and
      the warning total.
- [x] Harness `OpenEditor(string facility)` if nothing opens the editor scene: load `VesselEditorVAB` or
      `VesselEditorSPH` the way the start menu's assembly-building buttons do (find them in `StartMenuUI`; mirror
      any handoff state they set). Returns before the scene exists; the caller polls.

## Acceptance (implementer)

- [x] `dotnet test Periapsis.sln` green; report counts and the corpus test's printed line.
- [x] `powershell -File unity/sync-plugins.ps1`.
- [x] Unity compile check over MCP (not in play mode; clear console, `AssetDatabase.Refresh(ForceUpdate)` +
      `RequestScriptCompilation`, wait ~40 s with `timeout 40 tail -f /dev/null`, read errors unfiltered).
- [x] Do not enter play mode; the reviewer runs the live checks.
