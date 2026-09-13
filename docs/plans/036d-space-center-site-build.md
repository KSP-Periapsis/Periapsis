# 036d-space-center-site-build.md — Put the buildings where they belong

> **Status: planned.** Milestone **d** of `docs/plans/036-facility-geometry.md`. Read that umbrella plan
> first. Depends on **036c**. This is the first milestone with a visible result, and the first whose final
> verification **cannot be delegated** — it needs a human in the Editor.

## Goal

Entering the space centre shows the real site: the assembly building, the hangar, the pad, the runway, the
tracking station and the rest, at their real positions, their real sizes and their real orientations
relative to each other, with a vessel resting on the pad deck. The two placeholder cubes are gone.

## Problem

`unity/.../SpaceCenter/SpaceCenterController.cs` builds a site out of guesses:

- `BuildStructures` pre-wires **two** `StructureEntry` records when the serialized list is empty and
  `BuildStructuresInternal` instantiates them with `GameObject.CreatePrimitive(PrimitiveType.Cube)`. The
  comment at the creation site says *"Placeholder cube mesh — real models are a later plan"*, and the one
  above it says the positions are *"approximate — they mimic real KSC layout"*.
- `BuildTerrain` is a flat disc of radius **90 m** with 48 segments and a 256×256 procedural noise texture.
  The site it has to sit under is kilometres across — the runway alone is the longest facility by an order of
  magnitude, and 036c measures the exact extent. A 180 m apron under a multi-kilometre runway is not a
  ground. (Per umbrella decision 10, the extent comes from 036c's measurement, not from `docs/17` §5.3's or
  §7.1's tables.)
- `RelocateSessionPadToSiteMarker` finds the pad by scanning `structures` for `id == "launch_pad_marker"`
  and reading back the placeholder's **own** offset. The session pad is derived from a guess the same file
  wrote.
- `LateUpdate` calls `FitWorldScale` **per structure**, every frame, because the body-mesh parent's
  `lossyScale` tracks `WorldScale.Factor` and LOD exaggeration. At two structures that is free. At the
  ~1,556 nodes of a real site (`docs/17` §11) it is a per-frame transform write on every one of them —
  exactly the pattern `CLAUDE.md`'s presentation-performance section warns about.

And one unresolved question that this milestone has to work *around* rather than through:

- **Which horizontal axis of the space-centre-local frame is east is `[P]`** (`docs/17` §7.3,
  `docs/00-project-plan.md` item 25). It matters because the pad marker sits hundreds of metres from the
  site's own origin, and at a planetary radius that is a measurable fraction of a degree of longitude — so
  the assumption decides where the pad ends up on the planet, not merely which way the buildings face. No
  amount of parsing settles it, and per umbrella decision 10 the composed longitude `docs/17` §7.3 publishes
  is not a target either. It settles with two in-game coordinate readings.

## Solution

### Anchor the site by its pad marker, not by its centre

This is the load-bearing decision, and it is what makes the unresolved compass question survivable.

Today the anchor is placed at the session pad, and the placeholder pad marker is offset from the anchor.
Invert that: **the site is positioned so its data-derived `LaunchPad_spawn` marker lands exactly on the
session pad.** Site origin = pad body-fixed position − (marker offset composed through the facility node's
TRS and the site yaw).

Consequences:

- The pad — the one point that must be exactly right, because a vessel sits on it — is correct by
  construction, without resolving which way east is.
- The compass question degrades from "the pad is hundreds of metres away from where it should be" to "the
  complex is rotated about the local vertical". That is visible, it is one number, and every building stays
  correct relative to every other building — the relative layout does not depend on the compass convention
  at all, since it is all read from the same stored `Transform` hierarchy.
- `DemoFreePlaySession.StockPad*` stops being the thing that positions the visual site and becomes the
  subject of 036c's **divergence report** rather than an oracle. It is not deleted in this milestone: the
  geodetic pad position still has to come from somewhere for a session that has not visited the hub, and
  replacing it is a separate change with its own risk. But if that report shows a material separation, the
  constants are wrong and correcting them becomes a task here (umbrella R10, verification check 5).

The remaining free parameter is exposed as **one serialized field, `siteYawDegrees`, defaulting to 0**. When
the observation in `docs/00` item 25 is finally taken, settling it is editing a number — not a refactor.

### One scale write per frame, on the site root

Buildings are parented under `_siteRoot`, which is parented under `DemoFreePlayHost.KscTransform`. Per
`docs/19-camera-and-origin-contracts.md` §3, static clusters must be **parented under the anchor, never
written in world space** — which the existing code already does correctly and must keep doing.

The change is where the per-frame fit happens. `FitWorldScale` moves from per-structure to **`_siteRoot`
only**; children inherit. The existing per-structure loop in `LateUpdate` is deleted, not extended. Then
measure: `CLAUDE.md`'s recipe is `Time.smoothDeltaTime` read in a *separate* command call from the one that
changed a field, because `smoothDeltaTime` lags.

Facility local positions come from **036c's measurement** of the stored `Transform`s, in metres, and at
`Factor = 1` (which `EnterSpaceCenterMode` pins) metres ≈ Unity units. `MetresToSiteLocal` already handles
the mapping; the data-driven path uses it rather than bypassing it. No position in this milestone is typed
in by hand, and none is copied from `docs/17` §5.3 (umbrella decision 10).

### Ground

The disc has to cover the site or the runway floats over nothing. Two options, and the choice is recorded
here rather than left to the implementer:

- **Chosen: size the existing disc from data.** Derive the radius from the roster's measured extent — the
  furthest facility node plus half the runway's measured length plus a margin — and raise the segment count
  so a disc that size is not visibly faceted. Keeps the existing procedural texture and `MeshCollider`, needs
  no new mechanism, and turns two constants into two computed values. Both inputs come from 036c's report,
  not from `docs/17`.
- Rejected for this milestone: reuse `SurfaceModeController`'s close-range ground mesh. It is the better
  long-term answer (real elevation, real decals via `docs/17` §3.3's `C05DC8FF`) but it is a different
  feature, and coupling hub entry to surface-mode terrain would make this milestone unverifiable on its
  own. Recorded as umbrella Future Enhancement 8.

### What gets built, and what does not

From 036c's roster, per facility node, at **tier 1**:

- The prefab's `Transform` tree, with local position, rotation and **scale** — `FlagPole` at 0.15 and
  `monolith00` at 8 (§5.3). A lost scale is a 6.7× error that looks like a modelling mistake.
- Every mesh 036c extracted, through a new `unity/.../SpaceCenter/FacilityModelBuilder.cs` that mirrors
  `PartLoader.BuildObjectHierarchy`'s recursion. `PartLoader`'s copy stays `private static` and untouched:
  its collider routing keys on node names **starting with `COL` or containing `Collider`**
  (`PartLoader.cs:388-399`), a `.mu` authoring convention that facility node names do not follow —
  `docs/17` §8.4's example tree has `collider_support_2`, which would match, next to `gasTanks` and
  `concreteSlope1`, which would not. Generalising that rule would put a `.mu` heuristic in a facility path.
- The eight paved connectors under the `Grounds` node, at their `y = −2.52` relative offset (§5.3).
- **`m_IsActive` respected.** The `wreck` children are inactive in the data (§8.4) and must not appear.
  Active state composes down the hierarchy — an inactive ancestor hides its subtree.

  **Amendment, found in 036d's own Stage-1 investigation:** `data/Model/ModelExtract.cs`'s `ObjectNode` —
  the neutral DTO `FacilityModelExtractor` already emits, and the type `FacilityModelBuilder` is meant to
  mirror `PartLoader.BuildObjectHierarchy` over — carries no `IsActive` field. `SceneGameObject.IsActive`
  exists at the parse layer (`data/Scene/SceneGameObject.cs`) but `FacilityModelExtractor.BuildNode` drops
  it when building the tree, so today's extractor output cannot distinguish a `wreck` node from a live one.
  Resolved the same way umbrella decision 5 added `MeshData`'s optional colour channel — extend the DTO
  where a channel is genuinely missing, rather than routing around it: `ObjectNode` gains a `bool IsActive`
  (default `true`, so every existing `.mu`-sourced caller of the constructor is unaffected), 
  `FacilityModelExtractor.BuildNode` reads it off the node's own `GameObject`, and
  `FacilityModelBuilder` calls `SetActive(node.IsActive)` on the `GameObject` it creates for that node —
  Unity's own hierarchy already composes an inactive ancestor's state down to its children, so no extra
  propagation logic is needed on the Unity side.
- **`*_occlusion` nodes hidden by default, behind a serialized toggle.** §8.4 establishes these are
  occlusion/proxy geometry under their own `Animator`, not distance LOD (no facility prefab *can* carry a
  `LODGroup` — `classId 205` is absent from `sharedassets9.assets`'s type table). Rendering them would
  double-draw simplified copies inside the real buildings. The count is logged so hiding them is a visible
  decision, not a silent omission, and the toggle exists because the only way to be sure is to look.

Not built: colliders, materials (036e), animation, particles, wrecks, demolition effects, secondary sites.

### Markers and interaction

The two existing click targets keep working, re-anchored onto real geometry:

- `assembly_building` → the `VehicleAssemblyBuilding` facility node → `OnAssemblyClicked` → vessel editor.
- `launch_pad_marker` → the `LaunchPad` node → `OnPadClicked` → launch or craft picker.

Keep the existing `id` strings as the marker keys so `SetMarkersInteractive`, the click wiring and
`_structureGo` lookups do not all change at once; add a mapping from data-derived facility identity to
marker id, label and handler. The label text should come from 036c's `6A102EB8` display strings where one
exists, rather than from a literal in a Unity script.

`RelocateSessionPadToSiteMarker` is inverted along with the anchoring decision: it no longer searches
`structures` for a placeholder offset, because the pad marker is now the *input* to site placement rather
than an output of it.

`StructureEntry` and the `structures` list stay in place for one milestone — the serialized list is the
existing seam and other code reads it — but the pre-wiring of two cubes in `BuildStructures` is deleted. If
nothing reads `structures` afterwards, it goes too; that is a review decision, not something to guess at
while implementing.

### Scene regeneration

`siteYawDegrees`, the occlusion toggle and any other new `[SerializeField]` take their C# initializers only
in a scene that has them. `unity/Assets/Periapsis/Scenes/*.unity` is generated by
`unity/Assets/Periapsis/Editor/SceneBuilder.cs` (menu item `Periapsis/Build Scenes`) and must **never** be
hand-edited. If `SceneBuilder` needs to change, change it, then tell the user to run the rebuild — do not
touch the `.unity` file. `CLAUDE.md`'s Unity gotchas section is explicit that a component absent from a
scene presents as a key that does nothing, indistinguishable from a broken binding.

### Progressive build

Buildings appear as they are extracted, pad first (036c's ordering), within the loading phase's
millisecond budget. If the hub is entered without a prewarm — an F5 straight into flight, then hub mode —
the site builds progressively rather than freezing; `HubCameraOrbit` and the existing visibility rules keep
working throughout, and `DemoFreePlayHost.TryPlaceKscAnchorIfPending`'s retry loop (which warns at 120
attempts) is not disturbed by a site that is still filling in.

## File Changes Summary

| File | Change | Rationale |
|---|---|---|
| `data/Model/ModelExtract.cs` | Modify | `ObjectNode` gains `bool IsActive` (default `true`) — the channel this milestone found missing |
| `data/Scene/FacilityModelExtractor.cs` | Modify | `BuildNode` reads `GameObject.IsActive` onto the new `ObjectNode` field |
| `unity/.../SpaceCenter/FacilityModelBuilder.cs` | New | `ObjectNode`/`MeshData` → `GameObject` tree, respecting scale and active state |
| `unity/.../SpaceCenter/SpaceCenterController.cs` | Modify | Data-driven site; placeholder cubes deleted; per-frame scale on the root only; ground sized from data; markers re-anchored; pad-marker anchoring |
| `unity/.../DemoFreePlayHost.cs` | Modify | Feed the data-derived pad/site relationship; no change to the anchor retry logic |
| `unity/.../Editor/SceneBuilder.cs` | Modify | Only if a new serialized field must exist in the generated scene |
| `sim/Presentation/DemoFreePlaySession.cs` | Modify | Pad constants become a cross-check; comment updated to say so |
| `unity/.../BodyHeightMapLoader.cs` | Modify | Only if the facility load needs to share its catalogue read |
| `docs/plans/known-bugs.md` | Modify | No building collision; untextured surfaces; skinned meshes in bind pose; procedural ground |
| `docs/observations/QUEUE.md` | Modify | Queue the compass observation `docs/00` item 25 asks for, now that it can be taken |
| `docs/00-project-plan.md` | Modify | Record the milestone, and item 25's new status |
| `docs/19-camera-and-origin-contracts.md` | Modify | Only if the anchor contract turns out to need amending |

## Implementation Order

1. `ObjectNode.IsActive` + `FacilityModelExtractor.BuildNode` reading it. A data-layer change with its own
   unit test, ahead of anything Unity-side needs it.
2. `FacilityModelBuilder` — one prefab, built at the origin, no site integration. Verify it in isolation.
3. The roster-driven site build for **one** facility (the assembly building), parented under `_siteRoot`,
   with scale and active state correct.
4. Move `FitWorldScale` to the root; delete the per-structure loop; measure.
5. Pad-marker anchoring and `siteYawDegrees`.
6. All eleven facilities plus the eight connectors.
7. Ground sized from data.
8. Markers re-anchored; `RelocateSessionPadToSiteMarker` inverted; placeholder pre-wiring deleted.
9. `*_occlusion` toggle and the logged counts.
10. Progressive build ordering and the millisecond budget.
11. `SceneBuilder` if needed; `sync-plugins.ps1`; Unity compile harness; then hand over for in-Editor
    verification.

## Verification

### Automated (before anyone looks at the screen)

| Check | Expected |
|---|---|
| `dotnet test Periapsis.sln` | green, no new warnings |
| Unity compile harness at `LangVersion 9` | clean — `unity/Assets/**/*.cs` is C# 9, no file-scoped namespaces, no `with` on structs |
| `unity/sync-plugins.ps1` | run **before** asking for Editor verification, not after a missing-type report |
| Frame cost, measured by `Time.smoothDeltaTime` bisecting one field at a time | no regression against the current placeholder site in hub mode; the per-frame transform write count drops from per-structure to 1 |
| Nothing written in world space | `docs/19` §3 — the site is parented under the anchor |

### In the Editor — each with a correct answer known independently of the code

`docs/plans/how-to-implement-a-plan.md` is explicit that every Unity-side defect this project has had was
found by a person looking at the screen, and that at least one check must have an answer derivable without
running the code.

Umbrella decision 10 rules out the obvious source of such answers — `docs/17`'s coordinate tables. So the
independent answers here come from **the assets themselves** (`m_LocalAABB`, stored by the authoring tool and
reproduced bit-identically by 036b), from **036c's measured report**, and from **physics**. Not one row
below quotes a published coordinate:

| # | Check | Independent correct answer |
|---|---|---|
| 1 | **Each building's on-screen bounds match its mesh's own stored `m_LocalAABB`** | The box was computed by the authoring tool, not by our parse or our placement. Select the node, read the Editor's bounds, compare against 036c's measured AABB for that mesh. A scale or axis error shows up as a mismatch in one dimension |
| 2 | **A runway end marker's separation matches the runway mesh's stored long axis** | Two independently stored quantities: the marker `Transform`s and the mesh's own AABB. A composition error separates them |
| 3 | **The pad marker sits on the pad deck, inside the pad mesh's bounding box, near its top** | Same reasoning. A marker composed into the wrong frame lands outside the geometry entirely — no coordinate table needed to see it |
| 4 | **A vessel spawned on the pad rests on the deck** | Physics, not data. Not sunk, not floating, not tipping. This is the check the player actually cares about |
| 5 | **The site sits on plausible terrain** | **The check that catches a globally-wrong pad** (umbrella R10): on land, at an elevation consistent with `BodyElevationSampler` at that point, not in the ocean and not inside a mountain. A site anchored to a wrong pad looks internally perfect and fails exactly here |
| 6 | **Buildings sit on the ground, none floating or buried** | 036c's measured height spread across the eleven facility nodes says what to expect; the screen says whether it happened |
| 7 | **The flagpole is small relative to the buildings** | 036c reports which nodes carry non-unit scale. A dropped scale is a multiplicative error, visible as an object the wrong size among correctly-sized neighbours |
| 8 | **No wrecks visible** | `docs/17` §8.4's `wreck` children are inactive *in the data* — a structural fact about `m_IsActive`, not a coordinate |
| 9 | **The site recognisably is the space centre** | Human judgement, and the actual goal. Silhouette and relative layout, untextured |
| 10 | **Hub → editor → hub round trip** | Plan 022d's flow still works; markers still clickable |
| 11 | **Flight → hub → flight** | `HasVisibleSite`, `SetFlightMode`, `DestroySite` and `LaunchPad.cs`'s self-hiding still behave |

Two of these produce data rather than consume it:

- **Check 2 settles the compass question.** The runway's two marker parents are named `End09` and `End27` —
  runway headings 090° and 270°, i.e. the two ends of an east–west strip. Reading the in-game coordinate
  readout at the pad and at one other facility, against a runway whose long axis is now measurable, settles
  `docs/17` §7.3's `[P]` permanently and closes `docs/00-project-plan.md` item 25. That observation cannot
  be taken against a placeholder cube, which is why it is queued here and not before. Until it is taken,
  `siteYawDegrees` is the single field that absorbs the answer.
- **Check 5 tests R10.** If 036c's divergence report already showed a material separation from
  `StockPad*`, this is where it becomes visible; if the report showed none, this is what confirms it.

### Regression

| Check | Expected |
|---|---|
| Pad launch, orbital spawn, F5 spawn | unchanged |
| Vessel editor entry from the hub | unchanged |
| Save/load into space-centre mode (`GameSave.WorldMode == "SpaceCenter"`) | unchanged |
| Zoom LOD tiers and `WorldScale.Factor` behaviour in flight | unchanged |
| `ClampCameraDistance` | still the TODO passthrough it already is (`known-bugs.md`) — not made worse |

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---|---|---|
| **The site faces the wrong way** (umbrella R1) | **High** | Pad-marker anchoring makes the pad correct regardless; `siteYawDegrees` reduces the fix to one number; verification check 2 makes the error obvious; the observation is queued |
| **The pad itself is in the wrong place on the planet** (umbrella R10) — `StockPad*` came from the same coordinate research decision 10 distrusts, and the site is anchored to it | **High** | 036c's divergence report arrives before this milestone starts, so the number is known, not discovered. Verification check 5 (plausible terrain, elevation against `BodyElevationSampler`) is the on-screen test that a consistent frame error cannot pass. If the divergence is material, correcting the pad is a task here, not a follow-up |
| Per-frame cost of ~1,556 transforms | **High** | `FitWorldScale` on the root only; measured with `smoothDeltaTime`, not assumed |
| Float32 precision at `Factor = 1` over a multi-kilometre site | Medium | `docs/19` §4 covers exactly this regime; the site is parented, not world-positioned, so the offsets stay small |
| A new serialized field silently absent from the committed scene | Medium | `SceneBuilder` regenerated by the user; `CLAUDE.md`'s gotcha — check the scene's GUID references, not the class name |
| Untextured buildings read as broken geometry | Medium | Umbrella R4: a neutral material with a per-facility tint so silhouettes read clearly, and this plan says so in advance. 036e is the fix |
| Ground disc too small or too faceted at site scale | Low | Radius and segment count derived from 036c's measured extent; verification checks 2 and 6 show it |
| Marker re-anchoring breaks the hub flow | Medium | Keep the existing `id` strings; checks 10 and 11 are explicit round trips |
| Deleting the placeholder pre-wiring breaks a reader of `structures` | Low | Search for readers before deleting; the list stays one milestone if anything still reads it |
| Draw calls from ~200 renderers at tier 1 | Low | Measure; if it binds, combine per facility — but do not pre-optimise a number nobody has measured |

## Future Enhancements

1. Set `siteYawDegrees` from the observation and delete the field's "unresolved" status.
2. Replace the procedural disc with close-range terrain and the `C05DC8FF` decal (`docs/17` §3.3).
3. Runway launch from the `End09` / `End27` markers, heading-selectable.
4. `MarkerAnchor` nodes (30 of 33) as label anchors.
5. The `SpaceCenterCameraPosition` stored camera pose as the hub default.
6. Derive `DemoFreePlaySession`'s pad geodetic position entirely from data, retiring the constants.
7. Facility entry for all nine facilities, not two.
8. Distance culling per facility if draw calls ever bind — not an LOD system, since `docs/17` §8.4 proves
   the content has none.
