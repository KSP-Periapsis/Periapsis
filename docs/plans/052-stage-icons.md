# 052-stage-icons.md — Icon-based staging and part catalogue, editor usability fixes

**Status:** DONE (squash-merged to `main` as `3523ef8`; status line corrected in plan 063 — it was never updated from the approval stage). Depends on 051 (`StageStack`, free-part filtering and save
fixes, merged first). Branch `052-stage-icons`, cut from `main` after 051 lands.

## Goal

Staging and part picking should be read at a glance, not parsed. Three results for the player:
- **Flight HUD and editor stage planner:** each stage is a row of small tinted part icons with its
  stage number. The editor planner also shows Δv and TWR per stage and scrolls when the stack is
  tall.
- **Part catalogue:** a vertical bar of category icons on the left switches the part grid in one
  click. No collapsible sections, no scrolling back to the top.
- **Editor usability:** the camera moves up and down along the building; deleting a stage's last part
  removes the stage; surface-mount parts picked up again turn to face the surface they hover.

All icons come from the player's own install at runtime, like the navball and building textures.

---

## Problem

### Stage panels are text (flight 051, editor)
051 made the flight stage panel complete, one row per stage with every stageable part. Each row is a
line like `S2 ENGINE 1/1 73 % DECOUPLE x1`, so a four-stage craft reads as a paragraph. The editor
planner (`EditorStagingUI`) is also text. It has no per-stage Δv or TWR, it doesn't scroll (later
stages fall off the screen), and deleting the last part of a stage leaves an empty stage.
`ThrustHUD` (bottom right) shows craft-total TWR and Δv. The user wants the TWR readout removed and
the total Δv kept.

### Catalogue is an accordion
`PartCatalogueUI` builds one collapsible section per category (15 fixed categories plus Other), with
one open at a time. Changing category means scrolling back up to its header.

### Editor camera has no vertical movement
`EditorOrbitCamera` orbits (right drag) and zooms (scroll) around `orbitCentre`, whose height
`FrameRoom` fixes at 25 % of the room height, clamped to 2–30 m. There is no way to move up to the top
of a tall rocket.

### Surface-mount parts lose surface alignment after a free drop
Wings and radial decouplers placed free (unattached) and then picked up again keep their free
rotation while hovering a surface. They don't turn to the surface normal the way a part fresh from the
catalogue does.

### What the install provides (dumped and viewed 2026-09-26; scratch tool outside the repo)

| Texture | File | Size / format | Role |
|---|---|---|---|
| `StageIconMapDefault` | `sharedassets6.assets` | 512×512 RGBA32 | Stage icon atlas: 64 px cells, 8 per row, 22 icons in the top 3 rows. White/grey on transparent, meant to be tinted |
| `StagingIconBackground` | `sharedassets6.assets` | 64×64 RGBA32 | Rounded tile behind an icon |
| `StagingIconBorder` | `sharedassets6.assets` | 60×60 RGBA32 | White frame, tintable |
| 17 category glyphs + `_selected` variants | `sharedassets6.assets` | 32×32 RGBA32/DXT5 | `pods`, `fueltank`, `engine`, `cmdctrl`, `structural`, `coupling`, `payload`, `aerodynamics`, `ground`, `thermal`, `electrical`, `communication`, `science`, `cargo`, `utility`, `propulsion`, `robotics` |

One of the category names also appears in another `.assets` file (18 matches for 17 names), so the
category glyphs must be looked up **in `sharedassets6.assets` only**, never "first match anywhere".

**Stage atlas cells** (row-major from the top left, identified by eye on a dark-background render;
the six used here need the user's confirmation):

| Cell | Icon | Kind |
|---|---|---|
| 0 | question mark | Unknown (fallback) |
| 1 | liquid engine | LiquidEngine |
| 2 | solid booster | SolidBooster |
| 4 | horizontal split line | DecouplerStack |
| 5 | vertical split line | DecouplerRadial |
| 7 | parachute | Parachute |

Unused cells: 3 capsule, 6 tank, 8–15 solar panel / SAS / truss / strut / ADV SAS / RCS tank / RCS
thruster / fuel line, 16–21 arm / intake / tyre / wheel / probe / atom. The decoupler cells match the
configs' naming: `stagingIcon = DECOUPLER_HOR` is on the radial decouplers and lateral ports (cell 5),
`DECOUPLER_VERT` on stack ports and pods (cell 4).

**Icon choice per part.** `stagingIcon` appears on 37 stock configs with four values:
`SOLID_BOOSTER` 14, `DECOUPLER_VERT` 12, `DECOUPLER_HOR` 7, `LIQUID_ENGINE` 4. Every other part
needs a rule based on what it is.

**Category glyph per catalogue category.** A category maps to its glyph by name: `Pods`→`pods`,
`FuelTank`→`fueltank`, `Engine`→`engine`, `Control`→`cmdctrl`, `Structural`→`structural`,
`Coupling`→`coupling`, `Payload`→`payload`, `Aero`→`aerodynamics`, `Ground`→`ground`,
`Thermal`→`thermal`, `Electrical`→`electrical`, `Communication`→`communication`,
`Science`→`science`, `Cargo`→`cargo`, `Utility`→`utility`. `Propulsion` is already aliased to
FuelTank by the catalogue, and `robotics` has no category yet. "Other" has no glyph and uses a text
label.

---

## Solution

### A. Sim: icon kind, per-part state, per-stage Δv/TWR

- **`StageIconKind` + classifier** (new, next to `PartStagingEligibility`), with the kinds Unknown,
  LiquidEngine, SolidBooster, DecouplerStack, DecouplerRadial and Parachute:
  1. an explicit `stagingIcon` wins (four byte-matched literals; any other value falls through);
  2. otherwise by what the part is:
     - an engine burning only `SolidFuel` is a SolidBooster, any other engine a LiquidEngine;
     - `ModuleAnchoredDecoupler` is DecouplerRadial, `ModuleDecouple` DecouplerStack;
     - a chute is Parachute;
     - any other stageable part (launch clamps) is Unknown.
- **Flight `StageStackRow` gains icon groups.** Parts in a stage with the same kind and state collapse
  to one group with a count, for example two radial boosters as one tile ×2. States:
  - engines: not fired / burning / fired-idle / dry;
  - chutes: stowed / armed / open / cut, from the vessel's chute states;
  - decouplers: not fired.

  051's counts stay.
- **Editor stage analysis** (new, sim, pure). From an editor draft snapshot and the catalogue, it
  simulates the stages in firing order and gives, per stage: the icon groups, the stage's Δv
  (vacuum) and its TWR (at the launch body's surface, sea-level thrust). The rules:
  - engines lit at a stage are those activated at or above it and not yet decoupled;
  - they burn only from their own feed section (051's `ActiveEngines` feed-section grouping);
  - mass is everything still attached;
  - Δv = Isp·g₀·ln(m₀/m₁), with Isp the thrust-weighted combination of the burning engines;
  - a decoupler stage drops its side's parts before the next stage;
  - the burn ends when the feeding tanks are dry.

  This is our own model, labelled as an estimate in the UI tooltip, and checked against hand
  calculation, not against a reference readout. It feeds both the planner rows and the craft-total Δv
  that `ThrustHUD` already shows. The two must agree: total = the sum of stage values.

### B. Unity: shared icon atlas

- **`StageIconAtlas`** (new, presentation) loads the three staging textures and the category glyphs
  through the install texture catalogue that `BodyTextureLoader` already builds at loading, which
  indexes every `.assets` file. It adds one lookup restricted to a source file, for the category
  glyphs.
  - **Slicing:** the stage atlas is cut into one `Sprite` per used kind with the cell table above.
    Textures are bottom-up, so cell `(col, row)` has rect origin
    `(col·w/8, H − (row+1)·w/8)`, with the cell size taken from the texture width.
  - **Availability:** `IsAvailable` is false if anything is missing. Every consumer then falls back
    to today's text, so no panel ever goes blank.

### C. Flight HUD stage panel

The same layout as the plan's first draft:
- stage groups stacked with the next stage at the bottom;
- each group is the stage number plus one tile per icon group;
- a tile is the background, a tinted icon, a ×N badge, and a fuel bar on engine tiles;
- the next-to-fire group gets the border tinted cyan.

**Fuel bar must drain (Editor test, 2026-09-26):** in 051 the stage fuel fill did not visibly shrink
while burning. Check `StageStack.ComputeFuelFraction` (feed tanks and propellant mix names) against the
live inventory before building the tile bar on it. Test: after N seconds of burn, the row fraction is
below 1 and matches the feed tanks' remaining/max from the inventory.

Tint palette, one table:

| State | Tint |
|---|---|
| Not fired | light grey |
| Engine burning | orange |
| Engine fired, idle | yellow |
| Engine dry | red |
| Chute armed | yellow |
| Chute open | green |
| Chute cut | red |
| Next-stage frame | cyan |

### D. Editor stage planner

- **Rows:** rendered as icon tiles like the HUD. Each row also shows `Δv 1234 m/s` and `TWR 1.45`
  (TWR red below 1.0 on the first-firing stage, where it decides whether the craft lifts off).
- **Scrolling:** the rows go in a `ScrollRect` sized to the screen; the add-stage / reset controls
  stay pinned.
- **Removed:** the TWR readout in `ThrustHUD`. Total Δv stays, and it now comes from the stage
  analysis.
- **Empty stages:** removing a draft entry that was a stage's last member removes that stage and
  renumbers (sim: `EditorAssemblyDraft`, at the one place entries leave the draft, so delete, pick-up
  and detach all behave the same). Picking a part up and putting it back must not lose its stage
  slot. That is a restore, handled where the pick-up already snapshots.

### E. Part catalogue: left icon bar

- A fixed-width vertical bar on the left of `PartCatalogueUI`: one button per category, in today's
  fixed order, showing the glyph (the `_selected` glyph for the active one) with the category name
  as a tooltip. "Other" is a text button.
- Clicking shows that category's parts in the grid, which scrolls on its own. The accordion headers,
  arrows and `ToggleCategory` go.
- The active category is remembered for the session.

### F. Editor camera vertical movement

- `EditorOrbitCamera` moves `orbitCentre` along the building's vertical axis:
  - **Shift + scroll** and **middle-drag vertical** move it;
  - **Page Up / Page Down** step it;
  - it is clamped to 0 … room height.
- Scroll without Shift still zooms. New bindings go through `InputBindings` so they are remappable.
- Double-click a part centres the pivot height on it (a common editor convenience; cheap once the
  pivot can move).

### G. Surface-mount re-alignment after a free drop

Diagnose in `PlacementController`: a part fresh from the catalogue aligns its surface node to the
hovered surface normal, but a picked-up free part keeps its stored free rotation. Fix it so hovering a
surface always aligns the in-hand part's `node_attach` direction to the surface normal, whatever
rotation the part came from. The user's own rotate adjustment still applies on top.

### Provenance
The textures are read from the player's install at runtime. Nothing is written into the repo, a
build, or a shipped cache. The quoted names (texture names, `stagingIcon` values, category keys) are
literals the loader must byte-match. Cell and glyph contents were identified by looking at the
images.

---

## File Changes Summary

| File | Change | Rationale |
|---|---|---|
| `sim/Presentation/PartCatalogue/StageIconKind.cs` | New | Kind enum + classifier (A) |
| `sim/Craft/StageStack.cs` | Modify | Icon groups, per-part state (A) |
| `sim/Craft/EditorStageAnalysis.cs` | New | Per-stage icon groups, Δv, TWR for the editor (A) |
| `sim/Craft/EditorAssemblyDraft.cs` | Modify | Drop a stage when its last member leaves (D) |
| `sim/Presentation/DemoFreePlaySession.cs` | Modify | Chute states into the flight stage stack (A) |
| `data/Scene/BodyTextureCatalog.cs` | Modify | Lookup by name within one source file (B) |
| `unity/…/StageIconAtlas.cs` | New | Atlas + glyph loading, slicing, fallback flag (B) |
| `unity/…/BodyTextureLoader.cs` | Modify | Expose the file-restricted lookup (B) |
| `unity/…/FlightHud.cs` | Modify | Icon tiles (C) |
| `unity/…/VesselEditor/EditorStagingUI.cs` | Modify | Icon rows, Δv/TWR, ScrollRect (D) |
| `unity/…/VesselEditor/ThrustHUD.cs` | Modify | Drop TWR; total Δv from the analysis (D) |
| `unity/…/VesselEditor/PartCatalogueUI.cs` | Modify | Left icon bar, single-category grid (E) |
| `unity/…/VesselEditor/EditorOrbitCamera.cs`, `InputBindings.cs` | Modify | Vertical pivot movement (F) |
| `unity/…/VesselEditor/PlacementController.cs` | Modify | Surface re-alignment (G) |
| `tests/Periapsis.Sim.Tests/…` | New/Modify | Classifier, icon groups, stage analysis, empty-stage removal |
| `docs/00-project-plan.md`, `docs/plans/known-bugs.md` | Modify | Record completion |

---

## Implementation Order

1. A: classifier with its corpus test, then the icon groups, then the editor stage analysis with its
   tests. Then the empty-stage rule in the draft with its test. `dotnet test`, then sync the plugins.
2. B: the file-restricted texture lookup, then `StageIconAtlas`.
3. C and D (they share the tile renderer; build it once), then E, F, G. G is diagnose-first.
4. Compile-check the Unity scripts; in-Editor checks with the user; docs.

---

## Verification

**Automated:**

| Test | Independent expectation |
|---|---|
| Classifier over every stageable stock part | Every part classified, with the denominator. 37/37 explicit `stagingIcon` honoured. 5 chutes are Parachute, 3 radial decouplers are DecouplerRadial. An unknown key falls through to the module rule. |
| Flight icon groups (051 recovery fixture) | Groups [LiquidEngine], [DecouplerStack], [Parachute]. The engine group is burning at throttle 1 and fired-idle at 0. The chute leaves stowed once staged. Two identical radial boosters give one group, count 2. |
| Stage analysis, single stage | Δv equals Isp·g₀·ln(m₀/m₁) from the part configs' own masses, Isp and fuel, computed by hand in the test from the config values, not by calling the analysis. TWR equals thrust/(m₀·g) with g from the body's μ and radius. |
| Stage analysis, two stages with a decoupler | Stage 2's m₀ excludes everything below the decoupler. The sum of stage Δv equals the reported total. |
| Empty stage removal | Deleting a stage's only part removes it (stage count −1), and the stages above renumber. A pick-up and put-back keeps the stage. |
| Whole suite | Sim and data suites fully green. |

**In the Editor (the user):**
- Icon cells and category glyphs look right.
- The planner shows Δv/TWR per stage and scrolls.
- The bottom TWR readout is gone.
- The category bar switches instantly.
- Shift+scroll moves the camera up a tall rocket.
- A picked-up wing turns to the surface.
- Deleting a stage's last part removes the stage.
- With no install path, text fallbacks everywhere.

**Regression:** 051's stage-marker and persistence tests unchanged; the editor round-trip suite
green.

---

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---|---|---|
| Our Δv model differs from what a player expects from the reference readout | Medium | Labelled an estimate. Hand-calculated tests pin our own arithmetic. A reference comparison is an observation-queue item, not a blocker |
| Category glyph name collision picks the wrong texture | Medium | File-restricted lookup, with a test that asserts the source file |
| Atlas rect flip wrong | Medium | One formula in one place; a wrong flip shows immediately as empty tiles |
| Removing empty stages breaks pick-up/undo | Medium | The removal lives where entries leave the draft; the pick-up restore path is tested |
| Vertical camera binding collides with an existing one | Low | Through `InputBindings`, where collisions are already checked |
| Scope: seven areas on one branch | Medium | Disjoint files except the shared tile renderer. Review area by area; the merge can be split on request |

## Future Enhancements

1. Other atlas cells (solar, RCS, SAS, landing gear) once those parts get stage actions.
2. Hover a stage tile to highlight its parts on the vessel (flight and editor).
3. `sharedassets7` staging-panel chrome (`FlightUIStagingQuadrant_bg`, `StageTumblerBackground`).
4. Catalogue filter by function/manufacturer using the other `sharedassets6` glyphs (`function`,
   `manufacturer`, `module`, `resource`).
