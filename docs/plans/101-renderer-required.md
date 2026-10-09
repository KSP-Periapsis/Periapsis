# 101-renderer-required.md — Only objects with a renderer are drawn

**Status:** DONE (2026-10-09). A tag-7 mesh is drawn only with a tag-8 renderer; tag-9 meshes draw as their own. Normal
maps were found bound and correct; the entry stays open for a radiator-panel recheck.
**Branch:** `101-normal-maps`
**Fixes:** narrows known-bugs "Normal maps show no visible surface detail" (see Outcome for what is left).

## Goal

Parts look as modelled: collision hulls, alternative flag meshes and other geometry the model does not render are not
drawn on top of the real surfaces.

## Problem

Investigating "normal maps show no visible surface detail" on stock `Kerbal X`:

- **Every collision-named object is drawn.** 32 of 32 renderers named `COL*`/`*collider*` on the craft are enabled
  with the part's own material (decoupler `COL0`–`COL2` with the decoupler's bump-mapped material). They overlay the
  real surface with coarse hulls.
- **Cause.** `PartLoader.BuildObjectHierarchy` gives every non-tag-25 mesh a `MeshRenderer`. Whether the object has a
  renderer at all is not consulted. In the format, an object's renderer is its tag-8 chunk (`docs/02` §8.8.1), which
  carries the material indices the loader already reads into `ObjectNode.MaterialIndices`.
- **Corpus census (702 `.mu`, plan 101 throwaway tool):** objects with a visual (non-tag-25) mesh: **2,846 with a tag-8
  renderer, 882 without**. Of the 882, **663** have `col` in the name. The rest outside crew interiors are flag-part
  mesh variants (`LargeLandscape.001` … ×24 per flag part, all drawn at once today) and objects that look skinned
  (jet engine bodies, inflatable shield, drill parts, the launch clamp's `hose`, grappling-arm sleeves, service bay
  `Cylinder_*`). A tag-9 skinned mesh has no tag 8 (known-bugs "Skinned meshes get the whole material array"), and the
  extractor does not flag tag 9 today, so the census cannot yet tell those apart.
- **Normal maps themselves are bound and correct.** The decoupler's repacked `_BumpMap` (2048×1024, RGBA32, mips) has
  mean (126.8, 125.9), standard deviation 6.2 / 3.5, and 2.7 % of pixels more than 20 from flat; `_NORMALMAP` is on and
  the mesh has tangents (1116/1116). That map is mostly flat by content.

## Solution

1. **Flag tag-9 meshes** in the data layer (`MeshData.IsSkinned`, set where the extractor reads tag 9).
2. **Rule [P]:** an object's tag-7 mesh is drawn only when the object has a tag-8 renderer; a tag-9 mesh is drawn as
   its own (skinned) renderer. Everything else keeps its mesh for colliders/lookup but gets no `MeshRenderer`.
3. **Census as a corpus test**, re-run with tag 9 flagged, printing the counts and the non-`col` names of objects that
   lose their renderer. The rule is only applied if those are interiors, flag variants or zero; any other visible-looking
   group is reported and left drawn until understood.
4. Record the rule and the census in `docs/02` (short subsection, [P], with denominators).

## File Changes Summary

| File | Change | Rationale |
|---|---|---|
| `data/Model/ModelExtract.cs`, `data/Model/MuMeshExtractor.cs` | Modify | `MeshData.IsSkinned` |
| `unity/Assets/Periapsis/Scripts/PartLoader.cs` | Modify | Renderer only with tag 8 or tag 9 |
| `tests/Periapsis.Data.Tests/RendererPresence101Tests.cs` | New | Corpus census + rule |
| `docs/02-mu-model-container.md` | Modify | The rule and its evidence |

## Verification

| Check | Expected |
|---|---|
| Census test | counts printed; tag-9 objects identified; non-`col` objects losing a renderer are only interiors / flag variants |
| `Kerbal X` live: collision-named renderers enabled | 0 (was 32 of 32) |
| Captures of the decoupler and an engine | no hull overlay; surfaces still drawn |
| Launch clamp hose, a jet engine | still drawn |

## Outcome

- Census (`RendererPresence101Tests`, 702 of 702 files): 3,728 objects with a visual mesh; 2,846 tag-8, 29 skinned
  (tag 9), 853 neither: 663 `col`-named, 144 flag mesh variants, 24 deprecated service-bay cylinders, 2 IVA prop
  anchors, 16 in crew interiors; one mixed object (`DrillBody`, keeps its skinned mesh). `docs/02` §8.8.2.
- Live, stock `Kerbal X`: collision-named renderers enabled **0** (was 32 of 32); 73 of 73 part clones still have
  renderers; 323 renderers. Capture `unity/Temp/captures/101-after.png`: the six booster engines show their nozzles
  where plan 095's captures showed round dark hulls; clamp hoses still drawn.
- `dotnet test`: Data 699/699, Sim 1800/1800.
- Normal maps: bound, keyword on, tangents present, repacked values sane (Problem). Whether bumped parts now read as
  detailed was not judged here; radiator panels (the original report) are not on this craft.
