# 052 task — icon staging, icon catalogue, editor usability

Plan: `052-stage-icons.md`. Read it first: the texture table, the cell table, and the rect-origin
rule. Branch: `052-stage-icons` (from `main` after 051 merges). Stop before committing. C# 9 in
`unity/Assets/**`. No float `==`. Report counts with denominators. Never loosen an assert.

Read before starting: `AGENTS.md`; `sim/Craft/StageStack.cs`, `StageStackTests.cs`,
`FlightPersistenceTests.cs` (051); `sim/Presentation/PartCatalogue/PartStagingEligibility.cs`;
`sim/Craft/ActiveEngines.cs` (feed sections); `data/Scene/BodyTextureCatalog.cs`;
`unity/…/BodyTextureLoader.cs`; the editor scripts named per block; `docs/plans/how-to-implement-a-plan.md`
→ "Review the seams, not the style".

## Block 1 — icon kind (sim)
- [ ] `StageIconKind` enum + classifier per the plan (explicit `stagingIcon` first, then module
      rules; unknown key falls through).
- [ ] Corpus-gated test: per-kind counts with the denominator; 37/37 explicit keys honoured; the 5
      chutes; the 3 radial decouplers. Plus a synthetic unknown-key test.

## Block 2 — flight icon groups (sim)
- [ ] `StageStackRow` icon groups `(kind, state, count)` grouped by (kind, state), in the order
      engines, boosters, decouplers, chutes, unknown. Keep 051's counts.
- [ ] States from the activated and burning sets and the feed fuel (engines), and from the world
      record's chute states (chutes). Wire through `BuildFlightHudSnapshot`.
- [ ] Extend `StageStackTests` as in the plan's table (recovery fixture; throttle 1 vs 0; chute staged;
      radial booster pair → one group, count 2). Assert against parts and activated ids, not
      snapshot-derived numbers.

## Block 3 — editor stage analysis (sim)
- [ ] New `sim/Craft/EditorStageAnalysis.cs`: from an `EditorAssemblyDraft` (connected parts only,
      via `CopyConnectedToRoot`), the catalogue and resource densities, the stages in firing order,
      each with icon groups, Δv (vacuum) and TWR (sea level at a given body). Model per the plan
      (lit engines, feed sections, drop at decouplers, burn to dry).
- [ ] Tests:
  - single stage: Δv and TWR hand-computed in the test from the config values;
  - two stages with a decoupler: stage-2 m₀ excludes the dropped side, and the stage Δv sum to the
    total.
- [ ] Empty-stage rule in `EditorAssemblyDraft`: when an entry that was a stage's last member leaves
      the draft, remove that stage and renumber. A pick-up and put-back keeps the stage. Tests for
      both.
- [ ] `dotnet test Periapsis.sln` green; `powershell -File unity/sync-plugins.ps1`.

## Block 4 — atlas (data + Unity)
- [ ] `BodyTextureCatalog`: find by name within one source file (e.g. `sharedassets6.assets`). Test
      that it returns the `sharedassets6` entry for a name that also exists elsewhere (find one of
      the 17 category names that collides, and name it in the test).
- [ ] New `unity/…/StageIconAtlas.cs` (static, like `NavballAssets`):
  - the stage atlas, the background and border, and the 17 category glyphs plus `_selected`
    variants, all loaded through the loader's catalogue, with the category glyphs restricted to
    `sharedassets6.assets`;
  - `IsAvailable`;
  - `IconFor(StageIconKind)`, `CategoryGlyph(category, selected)`;
  - cell rects per the plan's formula; the cell size is the texture width / 8, with a warning once if
    the width isn't 512;
  - sprites cached; nothing written to disk.

## Block 5 — shared tile renderer + flight HUD (Unity)
- [ ] One small tile builder (background, tinted icon, ×N badge, optional fuel bar, optional frame)
      used by both `FlightHud` and `EditorStagingUI`.
- [ ] `FlightHud.UpdateStageStack`: icon groups when the atlas is available, otherwise 051's text rows
      unchanged. Palette table in one place. Rebuild only on structure change; per frame update only
      colours and fills.

## Block 6 — editor stage planner (Unity)
- [ ] `EditorStagingUI`:
  - icon rows, plus `Δv` and `TWR` per stage from Block 3;
  - TWR red below 1.0 on the first-firing stage;
  - rows inside a `ScrollRect` sized to the screen, with the controls pinned.
- [ ] `ThrustHUD`: remove the TWR readout. Total Δv comes from the stage analysis (the sum of the
      stages).

## Block 7 — catalogue icon bar (Unity)
- [ ] `PartCatalogueUI`:
  - a left vertical bar, one button per category in the fixed order, with the glyph (`_selected`
    when active) and a tooltip; "Other" is a text button; no glyph falls back to a text label;
  - the grid shows only the active category and scrolls on its own;
  - the accordion headers, arrows and `ToggleCategory` are removed;
  - the active category is kept for the session.

## Block 8 — editor camera vertical (Unity)
- [ ] `EditorOrbitCamera`:
  - Shift+scroll and middle-drag vertical move `orbitCentre` along the building's vertical axis;
  - Page Up/Down step it;
  - it is clamped to 0 … room height;
  - double-click a part centres the pivot height on it;
  - scroll without Shift still zooms.

  Bindings go through `InputBindings`, with no collisions.

## Block 9 — surface re-alignment (Unity; diagnose first)
- [ ] Reproduce: place a wing or radial decoupler free, pick it up, hover a tank. It doesn't turn to
      the surface. Find the branch in `PlacementController` where a fresh catalogue part aligns
      `node_attach` to the surface normal and the picked-up path doesn't. Make hovering a surface
      always align, with the player's rotate offset on top. Record the cause in the report.

## Wrap up
- [ ] `dotnet test Periapsis.sln` (pass/total per suite); sync plugins; Unity compile check (AGENTS.md
      recipe, in the scratchpad).
- [ ] `00-project-plan.md` entry with the classifier counts; `known-bugs.md` updated. Stop; do not
      commit.
- [ ] In the Editor with the user: the checklist in the plan's Verification section.
