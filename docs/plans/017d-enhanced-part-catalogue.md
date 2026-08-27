# 017d-enhanced-part-catalogue.md — Real Names + 3-Column Grid with 3D Previews

**Status: IMPLEMENTED — pending Editor verification.** 017, 017b, and
017c are in implementation on `editor-catalogue-attach`. This plan
enhances the Part Catalogue UI (single-column list → 3-column grid)
and adds rendered 3D previews plus human-readable name resolution. It
is a display-layer improvement; attach, symmetry, and offset flows are
unchanged.

- Block 1 (name resolution): `PartNameResolver` in
  `sim/Presentation/PartCatalogue/`, unit-tested (6 tests passing).
- Block 2 (3-column grid): `PartCatalogueUI` refactored to a
  per-category `GridLayoutGroup` of preview cells.
- Block 3 (3D previews): `PartPreviewRenderer` (Unity-only) renders a
  cached orthographic preview per part via `PartRegistry.LoadForSlot`.
- `LocalizationDictionary` is loaded from the install's
  `localisation.cfg` and wired into `PartCatalogueUI.GetDisplayName`.
- `dotnet test Periapsis.sln`: 737 passing, 0 failing.
- Unity-side has no automated check — open the Vessel Editor and verify
  the grid, previews, names, and click-to-place in the Editor
  (AGENTS.md: visual/Editor verification is not delegable).

## Post-implementation corrections (Editor verification pass)

Found and fixed during the Editor verification this plan calls for. Recorded here per the
project's "corrections go in place, with the reason" convention rather than silently patched.

- **Scope decision #1 ("synchronous render at open") superseded.** Rendering all previews
  synchronously when the catalogue opens stalled the frame it opened on. Previews now render
  lazily per-category, one part per frame via a coroutine, starting the first time that
  category is expanded — not before. This is a deliberate, permanent deviation from the
  original scope decision, not a bug fix: it trades "every preview ready the instant the
  catalogue opens" for "the catalogue opens instantly and unopened categories cost nothing."
- **Camera framing bug**: the preview camera looked at the clone's pre-recentre
  `bounds.center` after the clone had already been recentred to the origin, cropping parts
  out of the lower half of the frame. Fixed to look at the origin.
  Also fixed a back-face bug (camera was on the wrong side) and dialed back the directional
  light and `RenderSettings.ambientLight` (both were washing previews out to near-white).
- **Attach-node discs were visible in previews.** `AttachNodeVisualizer`'s node indicators are
  now hidden before a preview render. A related bug: hiding them by walking
  `AttachNodeVisualizer._nodeGoCache` did nothing on a *cloned* part, because
  `GameObject.Instantiate` re-runs a cloned component's field initializers, leaving the
  clone's own cache empty even though its indicator children exist. Fixed by tagging each
  indicator with a marker component and walking the live child hierarchy instead.
- **`Propulsion` category folded into `FuelTank`.** Every part carrying
  `category = Propulsion` in the reference install is fuel-tank-like (confirmed against the
  corpus); real engines all use `category = Engine`. Not a separate functional group.
- **UX beyond the original checklist**: accordion category expand/collapse (opening one
  closes the previously-open one), scroll sensitivity retuned for the grid's taller rows,
  word-wrapped part names, a clearer hover highlight per cell, and a visible scrollbar
  (verification item 7, previously just an undecorated `ScrollRect`).
- **`OnRowClicked` briefly stopped firing `OnPartSelected`** partway through the preview-
  rendering debugging in this pass, so clicking a part loaded its icon but did nothing else —
  fixed by restoring the event invocation `PlacementController` was already listening for.
- **`Draft.Clear()` bug, found during testing, unrelated to the catalogue itself**: it only
  emptied the part list, not the hangar tool state. A `RadialCount` (symmetry copy count)
  left above 1 from earlier testing silently forced every attach after a Clear into
  surface-mount-only mode, since `PlacementController.UpdateCandidateAndFollowCursor` assumes
  any placement while `RadialCount > 1` is a symmetry copy and skips the stack-node search
  entirely — which fails for ordinary stack-mounted parts. Looked like the new root wasn't
  being treated as a root; it was a stale tool setting. `Clear()` now resets tool state too.

**Deliberately deferred, not forgotten**: the original game's catalogue filters by size
class (1.5m/2m/3m… buttons), not a text search field. This plan's Block 2 item 3 assumed a
text search box, which was never built and is now the wrong shape for this — a size-class
filter is the more faithful thing to add later, and is out of scope for this pass. Selection
highlight (verification item 6) also remains unbuilt; parts still place immediately on click
rather than needing a persistent "selected" state.

## Goal

Replace the single-column vertical scroll list in the Part Catalogue
with a **3-column `GridLayoutGroup`** where each cell shows a
**rendered 3D preview** of the part model and its **resolved
human-readable name** (e.g. "Mk1-2 Pod", "Terrier 2070") instead of
an `#autoLOC_…` key or raw file name.

## Why this is its own plan

017 / 017b / 017c changed *what the editor does* (attach, symmetry,
offset). This plan changes *how the catalogue looks*. The
`PartCatalogueUI` component is a self-contained Unity script; the
name-resolution helper is pure logic in `sim/`. Neither touches the
draft, placement, or symmetry code paths.

## Current state this plan builds on

**The original KSP approach:** The stock game ships with
**pre-generated 2D icon PNGs** for each part (stored under
`GameData/*/*/Icons/*.png`). The in-game editor catalogue is a
3-column grid where each cell shows a part icon sprite + a
human-readable name. These icons are rendered **at mod-load time** by
KSP's internal part preview pipeline (a dedicated off-screen render
of the part model under studio lighting), not on every frame.

- `PartCatalogueUI` (docs 10) renders a **single-column vertical
  scroll list** of `CataloguePartEntry` rows (name + category text).
  No preview images.
- `PartDefinition.DisplayName` comes from the `.cfg` `name` field.
  In stock parts this is already a human-readable string
  (e.g. `"Mk1-2 Pod"`), but some parts or modded parts may have
  `#autoLOC_…` references that are not resolved.
- `LocalizationDictionary` (in `data/Localization/`) has `Resolve()`
  that handles `#autoLOC_` lookup.
- `PartRegistry.LoadForSlot(partName)` can produce a live `GameObject`
  clone of any part model — this is what `EditorPreviewRenderer`
  already uses.

## What we are trying to achieve

### Block 1 — Name Resolution

1. Add a `ResolveDisplayName(CataloguePartEntry entry, LocalizationDictionary? loc)`
   helper (in `sim/Presentation` or a new
   `sim/Presentation/PartCatalogue/PartNameResolver.cs`):
   - If `entry.DisplayName` starts with `#autoLOC_`, call
     `loc.Resolve("en-us", entry.DisplayName)`.
   - If `loc` is null or key is missing, fall back to `entry.PartName`
     (the stable ID).
   - Otherwise return `entry.DisplayName` as-is.
2. `PartCatalogueUI` (and any future UI consumer) calls this helper
   to get the label text.
3. Wire the `LocalizationDictionary` into the Vessel Editor scene
   (loaded from the localization `.cfg` at scene init; if no
   dictionary, names fall back to `PartName`).

### Block 2 — 3-Column Grid Layout

1. Replace the existing `ScrollView` + vertical `LayoutGroup` in
   `PartCatalogueUI` with a **`GridLayoutGroup`** (constrain to 3
   columns, `cellSize` = e.g. 128×160 px, `spacing` = 8 px).
2. Each grid cell becomes a child `GameObject` containing:
   - A `RawImage` (128×128) at the top — the 3D preview.
   - A `TextMeshProUGUI` label at the bottom — the resolved display
     name (centered, 2-line wrap).
   - An `EditorSlotButton` (invisible) for click interaction (same as
     today).
3. Search filter: typing in the search field rebuilds the grid (or
   toggles `SetActive` per cell) — keep existing `FilterBySearch`
   logic, just applied to the grid instead of the list.
4. Selection state: highlight the selected cell's background
   (e.g. blue tint on the `RawImage` rect or an overlay `Image`).

### Block 3 — 3D Preview Rendering

1. Create a `PartPreviewRenderer` helper class
   (`unity/Assets/Periapsis/Scripts/VesselEditor/PartPreviewRenderer.cs`):
   - `RenderPreview(string partName, int size = 128): Texture?`
   - Steps:
     a. `PartRegistry.Instance.LoadForSlot(partName)` → get a clone.
     b. Position the clone centered at origin, compute its bounds,
        position a temporary `Camera` to frame it (ortho, ~45°
        top-down angle for a "catalogue" look).
     c. Create a `RenderTexture(size, size, 16, RenderTextureFormat.ARGB32)`.
     d. Set the temp camera's `targetTexture`, call `camera.Render()`.
     e. Read the pixels into a `Texture2D` (or just use the
        `RenderTexture` directly as a `RawImage` texture — simplest).
     f. Destroy the clone, destroy the temp camera, release the
        `RenderTexture`.
   - Cache results in a `ConcurrentDictionary<string, Texture>` so
     re-rendering is free.
2. In `PartCatalogueUI.BuildGrid()`, for each part:
   - Call `PartPreviewRenderer.GetOrRender(partName)` to get the
     texture.
   - Assign it to the cell's `RawImage`.
   - If render fails (part model missing), show a neutral placeholder
     (gray box with the part's initial).
3. Rendering is done **synchronously at catalogue-open time** (not
   per-frame). For ~200 parts at 128×128 this is well under 1 second
   on any GPU.

### Block 4 — Integration & Polish

1. Wire the new grid into `VesselEditorController`'s existing
   `ToggleCatalogueUI` flow (no API change — `ShowCatalogueUI` /
   `SelectPart` still work the same).
2. Keep the existing `EditorSlotButton` click-to-place flow unchanged
   (the `SlotIndex` / `SlotName` mapping stays the same).
3. Add a subtle scroll indicator to the grid's `ScrollRect`.
4. Ensure the grid handles the case of < 3 parts gracefully (just
   don't fill the last row).

## Scope decisions

1. **Synchronous render at open.** ~200 parts at 128×128 is trivial.
   Lazy/coroutine rendering is a future enhancement for >500 parts.
2. **C# 9 only** in Unity-side code. No `with` on structs, no
   file-scoped namespaces, no raw string literals.
3. **`sim/` has zero `UnityEngine` references** (ADR-002). The
   `PartPreviewRenderer` lives in `unity/` (uses `Camera`,
   `RenderTexture`, `RawImage`). The `PartNameResolver` lives in
   `sim/` (pure logic, no Unity).
4. **Cache is per-session.** No disk cache for v1. Re-opened
   catalogue re-renders (or hits the in-memory cache if the scene is
   still alive).
5. **Placeholder on failure.** A part whose model cannot be loaded
   gets a gray box with its initial, not a broken cell.

## Solution

- `PartNameResolver` (new, `sim/Presentation/PartCatalogue/`) is a
  static helper with one method. Unit-tested in
  `tests/Periapsis.Sim.Tests/`.
- `PartCatalogueUI` (existing Unity script) is refactored: the
  `ScrollView` + vertical `LayoutGroup` is replaced by a
  `ScrollRect` + `GridLayoutGroup`. Cell construction is a small
  `BuildCell(entry)` factory. The search filter rebuilds or
  show/hides cells.
- `PartPreviewRenderer` (new,
  `unity/Assets/Periapsis/Scripts/VesselEditor/`) is a static class
  with a `ConcurrentDictionary<string, Texture>` cache. One method
  does the load-frame-render-dispose dance.
- `VesselEditorController` is unchanged in API; it still calls
  `ShowCatalogueUI()` / `SelectPart(name)`.

## File Changes Summary

| File | Change | Rationale |
|------|--------|-----------|
| `sim/Presentation/PartCatalogue/PartNameResolver.cs` | New | Name resolution helper (pure logic, testable). |
| `unity/Assets/Periapsis/Scripts/VesselEditor/PartCatalogueUI.cs` | Modify | Replace vertical list with 3-column grid; use name resolver; wire RawImage previews. |
| `unity/Assets/Periapsis/Scripts/VesselEditor/PartPreviewRenderer.cs` | New | 3D preview rendering + caching (Unity-only). |
| `sim/Presentation/PartCatalogue/PartCatalogueService.cs` (or wherever `GetCatalogue()` lives) | Modify (if needed) | Ensure `DisplayName` is populated from `.cfg`. |
| `tests/Periapsis.Sim.Tests/PartNameResolverTests.cs` | New | Unit tests for name resolution. |

## Implementation Order

1. `PartNameResolver` + unit tests (sim-side, `dotnet test`).
2. `PartPreviewRenderer` (Unity-side, no automated test — Editor
   verification).
3. Refactor `PartCatalogueUI` to grid + previews + name labels.
4. Wire `LocalizationDictionary` into the Vessel Editor scene init.
5. Editor playtest: open Vessel Editor, click "Parts", verify grid,
   previews, names, search, click-to-place.

## Verification

### Functional (Editor)

1. Opening the Part Catalogue shows a **3-column grid** (not a
   vertical list).
2. Each cell displays a **3D-rendered preview** of the part (not a
   blank/placeholder — except for parts with missing models).
3. Each cell's label shows the **human-readable part name**
   (e.g. "Mk1-2 Pod", "Terrier 2070"), not an `#autoLOC_` key or raw
   file name.
4. Search filter still works (grid re-populates on search).
5. Clicking a part still places it (existing `EditorSlotButton` flow
   unchanged).
6. Selection highlight is visible on the clicked cell.
7. Scroll bar is visible and functional.
8. With < 3 parts the grid simply does not fill the last row.

### Unit

- `ResolveDisplayName` returns the `.cfg` name when it is already
  human-readable.
- `ResolveDisplayName` resolves `#autoLOC_…` via the dictionary.
- `ResolveDisplayName` falls back to `PartName` when the dictionary
  is null or the key is missing.
- `ResolveDisplayName` returns `DisplayName` unchanged when it does
  not start with `#autoLOC_`.

### Regression

017 attach, 017b symmetry, 017c offset/rotate all still work with the
new catalogue. `dotnet test Periapsis.sln`.

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---------|--------|-----------|
| Part model missing / `LoadForSlot` fails | Medium | Placeholder gray box with part initial; cell still clickable |
| >500 parts: sync render pass too slow | Low (current stock ~200) | Future: coroutine batch render; not a v1 concern |
| `RenderTexture` memory with 200+ cached textures | Low | 128×128 ARGB32 ≈ 64 KB each; 200 parts ≈ 12 MB — acceptable |
| Unity C# 9 constraint | Low | No C# 10+ syntax in `unity/` scripts |
| `sim/` must not reference `UnityEngine` | Low | `PartNameResolver` is pure C#; `PartPreviewRenderer` is Unity-only |
| Localization dictionary not loaded | Low | Falls back to `PartName`; no crash |

## Future Enhancements

1. **Async / batch rendering** for large part counts (>500).
2. **Disk cache** for rendered previews (survive scene reloads).
3. **Multiple locale** support in name resolution (currently `en-us`
   only).
4. **Hover tooltip** with part category + description.
5. **Category tabs / filters** in the grid (currently search-only).
6. **Zoom on hover** or click for a larger preview.

## Out of scope

- Changing the attach / placement / symmetry logic (017 / 017b /
  017c).
- `.craft` I/O (018).
- Part *behaviour* (engines, resources) — this is display only.
- Multi-locale name resolution beyond `en-us`.
- Disk-based preview caching.

## Depends on

- 017 (catalogue exists, `PartCatalogueUI`, `EditorSlotButton` flow).
- `PartRegistry.LoadForSlot` (part model loading, already in use by
  `EditorPreviewRenderer`).
- `LocalizationDictionary.Resolve()` (in `data/Localization/`).

## Stages (per `docs/plans/how-to-implement-a-plan.md`)

- Stage 2 (investigation): Done in this planning pass.
- Stage 3 (plan + task doc): This document.
- Stage 4 (implementation): Blocks 1–4 as described.
- Stage 5 (review + commit): Standard.