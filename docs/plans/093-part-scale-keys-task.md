# 093 task — parts without `rescaleFactor` draw at full size and attach on their nodes

Read `docs/plans/093-part-scale-keys.md` for full context: the live measurement, the census table, and the two rules.
Read before writing code:

- `AGENTS.md` (hard rules; C# 9 under `unity/`; "A clean console is not a compile check"; epsilon comparisons)
- `docs/01-config-container-format.md` §7.1 (where the node rule goes) and `docs/09-simulation-core.md` ~§"Two
  secondary rules" (the drag-cube `rescaleFactor` rule, ~line 917)
- `data/Parts/PartDefinition.cs`, `data/Parts/AttachmentNode.cs`, `tests/Periapsis.Data.Tests/AttachmentNodeTests.cs`
- Every consumer of `GetAttachmentNodes()` (`grep -rn "GetAttachmentNodes()" sim data unity/Assets`):
  `sim/Craft/CraftAssembly.cs` (`AftExtentBelowOrigin`), `sim/Aero/DragOcclusion.cs`,
  `unity/.../VesselEditor/PlacementController.cs`, `unity/.../AttachNodeVisualizer.cs`, `unity/.../PartLoader.cs`
  (~207), `PeriapsisHarness.cs` (4471, 4513, 5432)
- The editor craft loader/writer: `sim/Craft/EditorAssemblyDraftCraftLoader.cs`, `EditorAssemblyDraftCraftWriter.cs`
  (how `attN` values and `pos` are produced and read)
- `unity/Assets/Periapsis/Scripts/PartLoader.cs` (`LoadPart`, root scale ~255) and where flight
  (`PartVesselRenderer`) and the editor get their part clones
- Corpus-test pattern: any test that early-returns on `KspCorpus.InstallRoot == null`
- The scratch census: `<scratchpad>\nodescale.py` (and `norescale.py`) — rewrite it properly as the committed tool

## Milestone 1 — the rule in data, the census, the spec

- `docs/analysis-tools/nodescalecensus.py`: install root as its only argument (no hardcoded path). Parse every
  top-level `PART` in `GameData/**/*.cfg` (handle a UTF-8 BOM; strip `//` comments), then every `attN` in
  `Ships/**/*.craft`, and print the hypothesis table of the plan (four hypotheses × key groups, with denominators),
  the list of misses, and the skipped joints with the reason. Resolve craft part names to config names with `_`↔`.`
  in both directions, and report how many still do not resolve. Commit its output as `nodescalecensus-output.txt`.
  If its numbers differ from the plan's table, report the difference; do not edit the plan.
- `PartDefinition`: `ScaleKey` (absent → 1), `RescaleFactor` (absent → 1.25), `NodeScale` (their product),
  `ModelScale` (= `RescaleFactor`). Doc comments cite the census and carry the labels: node rule `[C]`, model rule
  `[P]`. Parse failures fall back to the absent value.
- `GetAttachmentNodes()` returns positions × `NodeScale`; directions and size unchanged. Nothing else applies a
  factor (grep for any consumer that should now *not* scale again).
- `docs/01` §7.1: new sub-section "Units of a node position" with the rule, the census table and the variant misses;
  `docs/09`'s `rescaleFactor` rule gains one line pointing to it and stating the model rule.
- Tests (`tests/Periapsis.Data.Tests/PartScale093Tests.cs`): cfg-text tests — LV-T30-like part (`scale = 0.1`, no
  `rescaleFactor`, top node 7.21461) → 0.9018 ± 1e-4; pod-like (`scale = 1`, `rescaleFactor = 1`) unchanged;
  chute-like (`scale = 0.1`, `rescaleFactor = 1`, −0.020649) → −0.0020649; a part with `rescaleFactor = 0.5`. A
  corpus test (skipped without an install): over the install's craft `attN` lines, agreement with the scaled nodes
  on at least 1,028 joints, and the non-matching ones are all `bottom` nodes of parts with `ModulePartVariants`.
  In Sim tests: `CraftAssembly.AftExtentBelowOrigin` for `liquidEngine2` = 0.718 ± 0.001.
- `dotnet test Periapsis.sln` green. Existing tests whose numbers move because they pinned raw node positions or
  clearances: change them only with a one-line comment stating the old number, the new number and why (plan 093).
  List every such test in the report.
- Do **not** run `unity/sync-plugins.ps1` and do not use the Unity Editor. Stop and report.

## Milestone 2 — renderer and harness

- `PartLoader`: multiply the part model root's scale by `ModelScale` (component-wise with the `.mu` root scale) in
  the one place both flight and editor clones come from. Confirm by reading that the flight renderer and the editor
  both get their models from there, and that thrust transforms, gimbals, deploy animations, plume/FX anchors and
  collider children hang under that root (so they scale with it). If anything positions a child of the model in
  absolute metres from config data (e.g. node gizmos at `PartLoader.cs` ~207), make sure it is not double-scaled.
- Editor: `PlacementController` already uses `GetAttachmentNodes()`; check its surface-attach heuristics that use mesh
  bounds still agree (they now see the scaled mesh).
- Harness: `DescribePartSizes()` — for each distinct part name on the primary vessel: drawn width (x/z extent of the
  clone's mesh vertices in the part frame, as the plan measured), stack-axis extent, `scale`/`rescaleFactor` values,
  top/bottom node y in metres, and for each stack joint between two parts the gap between one part's mesh end and the
  other's (mesh top of the child vs mesh bottom of the parent along the stack axis).
- Offline compile check of `unity/Assets/**/*.cs` at C# 9 per AGENTS.md, against netstandard2.1 DLLs you build into
  a temp folder (`dotnet build sim -f netstandard2.1 -o %TEMP%\p093`), not the Plugins folder. Grep changed unity
  `.cs` files for lines starting with a quote. Do not run sync-plugins; do not use the Editor. Stop and report.

## Conventions

- Mass units and epsilon rules per AGENTS.md.
- No trademarks in prose or identifiers; part names in tests are data literals.
- Do not commit.
