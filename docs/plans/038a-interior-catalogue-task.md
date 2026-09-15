# 038a-interior-catalogue — Task

> **Status: done.** Interior catalogue and extraction. 186 of 186 mesh references resolved, 0 null, 0 dangling.

Read `docs/plans/038-editor-interiors.md` first — its measurements and its scope boundaries bind
here. Also read `docs/plans/036c-facility-catalogue.md` and `docs/plans/036a-scenefile-externals-hierarchy.md`,
which are the two pieces this milestone extends.

**This milestone is `data/` only. Nothing visible changes in the game, and no file under
`unity/Assets/` is touched.** Follow existing conventions strictly. No code in this doc is
prescriptive — read the actual files. **Stop before committing.**

## Context to read first

- `data/Scene/FacilityModelExtractor.cs` — the walker to generalise. Note `FacilityModelResult` and
  `TextureReference`; the output shape must not change, so the Unity builder keeps working.
- `data/Scene/FacilityCatalogue.cs` — the pattern the new interior catalogue mirrors (how a facility
  name resolves to a prefab reference).
- `data/Scene/AssetWorkspace.cs` — `OpenAndCache` / `Resolve`. Cross-file resolution and `.resS`
  physical-path tracking already work; do not reimplement either.
- `data/Scene/SceneHierarchy.cs` — `Build`, `FindRootTransforms`, `GetGameObjectOfComponent`,
  `ComposeWorldTRSDownward`.
- `data/Scene/SceneMeshRenderer.cs` — `StaticBatchFirstSubMesh` / `StaticBatchSubMeshCount` are
  parsed but unconsumed. **Do not wire them up here** — that is 038b. Just make sure the extraction
  carries them through to the result rather than discarding them.
- `docs/14-planetary-scene-data.md` §6.1 (scene→file table) and §7.19.3 (the static-batch rule).
- `tests/Periapsis.Data.Tests/` — the existing facility tests are the model for the new ones,
  including how they skip when no reference install is configured.

## Blocks

### Block 1 — Generalise the extractor entry point

`FacilityModelExtractor` currently assumes its source is the shared-assets file and its root is a
tier prefab. Add an entry point that takes the workspace, an already-opened source `SerializedFile`
(with its physical path, for `.resS`), and a root transform `pathId`, and returns the same
`FacilityModelResult`. Re-express the existing prefab entry point in terms of it so there is exactly
one walker, not two.

Add an optional subtree-exclusion predicate (by GameObject name) applied **before descending**, so an
excluded node's children are never parsed. Default: no exclusions, so 036d's hub path behaves
identically.

### Block 2 — `data/Scene/EditorInteriorCatalogue.cs` (new)

Given a `KSP_x64_Data` directory, a facility (assembly building / spaceplane hangar) and a tier,
resolve to the `levelNN` file and the root transform inside it, and return the extracted result.

- The six scenes and their roots are in `038`'s table — but **the tier mapping is an open question,
  so do not hardcode a guess.** Resolve the root by looking it up in the scene's own root-transform
  set by name, and structure the file→tier table so it is a single obvious place to correct once
  Block 4 has measured it. Record in a comment that the scene names and the interior node names
  disagree, and which one the table follows.
- Exclude by name, with a comment saying why each is excluded: the crew subtree
  (`VABCrew` / `SPHCrew` — ~5,400 nodes of `SkinnedMeshRenderer` rigs, out of scope), the baked-light
  groups, `ShadowPlane`, `EditorBounds`, and the stray empty `Sphere` root. Keep the realtime light
  group in the result — 038d needs it — but as data, not as geometry.
- Five of the six scenes have more than one root transform. Take the named facility root only.

### Block 3 — Static-batch data carried through

Where a node's renderer has `StaticBatchSubMeshCount != 0`, record the window on the emitted node so
038b can act on it. Do not change how geometry is selected yet. If the current `ObjectNode` shape has
nowhere to put it, add a field rather than encoding it in a name.

### Block 4 — Measurement, reported with denominators

Add a headless mode (or a test that prints, matching whatever the existing facility work does — read
`tools/Headless/Program.cs` and the data tests before choosing) that walks all six interior scenes
and reports **per scene**:

- total GameObjects in the file, and how many survive the exclusions
- MeshFilter count, and the resolution disposition of every reference: internal / external /
  null / dangling — the four counters `FacilityModelResult` already carries
- distinct meshes, and how many renderers are statically batched
- which externals were opened

Then answer `038`'s three open questions from those numbers, and write the answers into
`docs/plans/038-editor-interiors.md` in place — including, if a hypothesis is refuted, the
measurement that refuted it.

**The acceptance bar is all six scenes, and the denominator is reported every time.** "The SPH one
loads" is not a result. A dangling or unresolved reference is a finding to report, not a silent
`null` to move past.

### Block 5 — Tests

`tests/Periapsis.Data.Tests/EditorInteriorCatalogueTests.cs`, following the existing facility tests'
conventions (including how they behave with no reference install configured):

- each of the six scenes resolves to a root transform and extracts without throwing
- the crew subtree is excluded — assert the surviving node count is a small number, not ~5,500
- cross-file mesh references resolve (the `level14` case, where **every** reference is cross-file, is
  the sharpest version of this)
- the prefab entry point still produces byte-identical results to before the refactor for at least
  one hub facility, so Block 1 is provably non-regressive

## Done when

- [x] `dotnet test` is green across the solution, with the new tests in it.
- [x] Block 4's numbers are recorded in `038` with denominators, and the three open questions are either
  answered or restated with what was measured and why it is still open.
- [x] No file under `unity/Assets/` changed.
- [x] `docs/plans/038-editor-interiors.md` has 038a ticked.

Then **stop and report the numbers.** Do not commit.

**Outcome.** Delivered. Open questions 1 and 2 were reported settled by the implementing
agent and were *not*; both were reverted to open and remain so — see the plan.
