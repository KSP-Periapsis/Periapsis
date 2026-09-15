# 038-editor-interiors.md — Separate VAB / SPH editor scenes, with real interior geometry

> **Status: done.** All four milestones delivered (038a-038d), plus the 038e/038f repairs
> recorded below. Verified in the editor: both scenes open inside their own textured,
> self-lit interior, the hangar lays the craft along the floor, and the assembly origin
> sits at the centre of the build volume the scene declares.
>
> **Still open, deliberately:** the tier mapping (questions 1 and 2), and `level13`'s
> root-level `Bakelights` sibling leaving SPH tier 2 with 4 of its 15 lights.

**Builds on:** `docs/plans/037-ksc-facility-navigation.md` (made every facility clickable),
`docs/plans/036-facility-geometry.md` (the facility geometry pipeline this reuses)
**Created:** 2026-09-15

## Goal

Clicking the assembly building and clicking the spaceplane hangar go to two *different* editor
scenes, and each one is set inside the real interior of the building you clicked — the concrete
floor, support pillars, catwalks and hangar doors that ship with the reference install — instead of
the current empty grey void. The craft you save records which of the two you built it in.

## Problem

`SpaceCenterController.FacilityActionByName` maps **both** `VehicleAssemblyBuilding` and
`SpaceplaneHangar` to `FacilityAction.VesselEditor`
(`unity/Assets/Periapsis/Scripts/SpaceCenter/SpaceCenterController.cs:316-317`), and the single
handler `OnAssemblyClicked` (line 854) does `SceneManager.LoadScene("VesselEditor")` for both. So:

1. **The two buildings are indistinguishable.** Clicking the hangar puts you in the assembly
   building. Nothing downstream knows which you picked.
2. **The editor has no environment at all.** `SceneBuilder.BuildVesselEditorScene` creates a
   controller, a camera and one directional light. There is no floor, no walls, no skybox — the
   craft floats in the camera's clear colour. The hub behind it now renders real, textured facility
   geometry (036d–036f), which makes the void the most conspicuous unfinished surface in the game.
3. **Craft files lie about their origin.** `sim/Craft/EditorAssemblyDraftCraftWriter.Write()` takes a
   `type` parameter documented as `"VAB"` / `"SPH"`, but `EditorSaveLoadUI.SaveDraft()` never passes
   one, so every craft is written as `VAB`. `EditorAssemblyDraftCraftLoader.Load()` does not read the
   field back at all.

## What the corpus actually holds

Measured this session with a throwaway probe over `Periapsis.Data.Scene` against the reference
install; every figure below is a count from the shipped bytes, not an estimate.

`docs/14` §6.1 already identifies the six interior scenes by name. They are **bare `levelNN` build
scenes**, not objects inside `sharedassets9.assets` — which is the one structural difference from
everything 036 built:

| File | Scene | Root transform(s) | GameObjects | MeshFilters |
|---|---|---|---|---|
| `level12` | `SPHlvl1.unity` | `SPHlvl1`, `Sphere` | 5,538 | 29 |
| `level13` | `SPHlvl2.unity` | `SPHlvl2`, `Bakelights`, `Sphere` | 5,519 | 20 |
| `level14` | `SPHmodern.unity` | `SPHmodern` | 5,582 | 26 |
| `level15` | `VABlvl2.unity` | `VABlvl2`, `Sphere` | 5,440 | 21 |
| `level16` | `VABlvl3.unity` | `VABlvl3`, `Sphere`, `model_vab_interior_floor_cover_v20` | 5,765 | 30 |
| `level17` | `VABmodern.unity` | `VABmodern`, `Sphere` | 5,665 | 78 |

**The five-thousand-node count is not the building.** Every scene has the same shape: one
`<VAB|SPH>Crew` subtree holding the animated ground crew — 5,476 nodes in `level12`, 5,334 in
`level15`/`level16` — carrying 1,175–1,212 `SkinnedMeshRenderer`s (classId 137) and the scene's
`Animation`/`Animator`/`Rigidbody` components. The **interior geometry is 8 to 34 nodes**. Dropping
the crew subtree removes ~97% of the hierarchy and every skinned-mesh dependency, and leaves a
structure the size of a single facility prefab — comfortably inside what 036's pipeline already
handles.

Top-level children, consistent across all six (`level12` shown in full, others differ only in names):

- `SPH-1_Interior` (18 children, 34-node subtree) — the actual building: `catwalk`, `crates`,
  `ladders`, `patch_plates`, `SPH_1_concrete_platform`, `SPH_1_int_supports`,
  `SPH_1_support_pillars`, `SPH_lev1_decals`, plus `group*`/`polySurface*` mesh nodes
- `SPHCrew` (5,476 nodes) — crew rigs, **out of scope**
- `Editors_DayLights` / `Day Lights` / `Lighting_Realtime` — 5–7 `Light` nodes
- `Bakelights` / `VAB_Interior_BakeLights` / `Lighting_Baked` — 11–46 baked point lights
- `ShadowPlane`, `EditorBounds`, `SPH_lev1_ground` / `VAB_lev2_groundPlane`, `FlagHolder`
- a stray empty root named `Sphere` in five of the six

**Mesh references are heavily cross-file, and every external is a file the workspace already
opens.** `level12`'s externals are `globalgamemanagers.assets`, `sharedassets12.assets`,
`sharedassets9.assets`, `Library/unity default resources`, `sharedassets6.assets`,
`sharedassets0.assets`; `level17`'s adds `sharedassets17/14/16.assets`. Reference distribution:

- `level12`: 29 MeshFilters → 6 distinct meshes, **24 of them the combined in-file `pathId 1`**
- `level15`: 21 → 9 distinct, 12 on one `sharedassets9` mesh (`pathId 1327`), 2 on in-file `pathId 1`
- `level17`: 78 → 77 distinct, almost all individual meshes in `sharedassets17`/`sharedassets14`
- `level14`: 26 → 26 distinct, **zero in-file meshes** — every one is cross-file

That combined `pathId 1` is exactly the static-batch case `docs/14` §7.19.3 specified: one mesh per
scene with each renderer owning a `[firstSubMesh, firstSubMesh + subMeshCount)` window, 51 of 51
windows in range. `data/Scene/SceneMeshRenderer.cs:27` already parses `StaticBatchFirstSubMesh` /
`StaticBatchSubMeshCount` — but nothing consumes them yet, because no facility prefab in
`sharedassets9` is statically batched. **This plan is the first consumer of that rule, and
`level12`'s 24-of-29 is where it either works or doesn't.**

### The tier naming is not the tier number — do not infer it

`level15`'s root transform is named `VABlvl2`, and its interior child is named `VAB_lev1_interior`.
`level16`'s root is `VABlvl3` but it contains both `vab_interior_lev3` and `VAB_lev2_groundPlane`.
The scene name, the node name and the upgrade tier disagree. The hub already builds facilities at
`facilityTier = 3` (`SpaceCenterController`), so the mapping matters. **Measure it; do not derive it
from the names.** See Block 1.

## Solution

### 1. Two scenes, one set of controllers

The user's requirement is two separate scenes. Generate two scene *assets* —
`VesselEditorVAB.unity` and `VesselEditorSPH.unity` — from `SceneBuilder`, both built by the same
`BuildVesselEditorScene` routine with one extra argument. They carry identical controller wiring
(`VesselEditorController`, `PlacementController`, `PartCatalogueUI`, `EditorOrbitCamera`, the
save/load/launch/staging UIs) and differ only in:

- an `EditorFacility` value (`VAB` / `SPH`) serialized on the controller,
- which interior scene the environment loader is pointed at,
- the camera's default framing and the editor's ground datum,
- the two behavioural defaults that value supplies (assembly orientation, symmetry method — below).

This satisfies "separate scenes" without forking any controller *code*. The alternative — one scene
switched at runtime — was rejected because the user asked for separate scenes and because a
serialized per-scene facility value is the cheapest possible place to carry the distinction.

**The two editors are not behaviourally identical, and the differences are defaults, not forks.**
Both come from the same `EditorFacility` value:

- **Assembly orientation.** The assembly building builds upward; the hangar builds *along the floor*
  — the draft's assembly frame rotated 90° so a craft grows horizontally away from the hangar doors
  instead of toward the roof. This is a default *starting orientation for the draft frame*, not a
  per-part rule and not a change to how parts attach to each other.

  **Correction, 2026-09-15 — this plan first said the 90° belongs in
  `CraftAssembly.AssemblyToBodyOrientation` (`sim/Craft/CraftAssembly.cs:353`) or in a
  facility-dependent basis feeding it, and warned against putting it in a visual transform. That was
  backwards, and measuring the blast radius is what showed it.** `AssemblyToBodyBasis` (line 342) is a
  single global constant with **79 usages across 11 production files** — not just the editor, but
  `PhysicsIntegrator`, `PoweredPhysics`, `VesselAeroSampler`, `DockingMagnet`, `World` and the
  presentation adapters. It is the fixed convention binding the editor's assembly frame to flight
  physics. Making it facility-dependent would make attach geometry, aero sampling, docking and
  integration all behave differently depending on which building the craft was authored in. That is a
  far larger and more dangerous change than the feature justifies.

  **The 90° goes in the editor's presentation root instead, and the assembly frame is untouched.**
  Both editors keep one identical assembly frame, one identical attach pipeline, and one identical
  `.craft` geometry; the hangar simply *presents and frames* that frame lying along the floor. A
  craft built in either building launches identically, because nothing about the craft differs —
  only the view of it. This also keeps `.craft` files portable between the two editors by
  construction rather than by careful conversion.

  The constraint that does carry over from the earlier reading: **rotate the presentation root
  itself, not the individual parts, gizmos or markers.** Rotating children independently is the
  failure mode that has already bitten this project once on CoM rotation; the parts, the offset
  gizmo, the symmetry ghosts and the CoM/CoT markers must all inherit one rotation from a single
  parent transform. Acceptance is that a craft laid out in the hangar, saved, reloaded in the
  assembly building, and launched, produces byte-identical `.craft` geometry and an identical
  launch orientation to one laid out in the assembly building.

- **Default symmetry method.** `EditorAssemblyDraft._toolMethod` is hardcoded to
  `EditorSymmetryMethod.Mirror` at two places (`sim/Craft/EditorAssemblyDraft.cs:60` field
  initialiser, and line 334 in the reset path). It becomes a facility-supplied default: the assembly
  building keeps `Mirror`, the hangar starts on `Radial`. Both remain switchable at runtime by the
  `SymmetryToolbar` exactly as now — this changes the starting value only, and **both reset paths
  must take the new default**, or a reset silently reverts the hangar to mirror.

  *Noted, not a blocker:* this is the reverse of the original game's convention (which pairs the
  spaceplane hangar with mirror symmetry and the assembly building with radial). Implemented as the
  user specified; recorded here so a later reader does not "fix" it back.

`SpaceCenterController` splits `FacilityAction.VesselEditor` into two actions, or keeps one action
and reads the facility name; either way the two roster entries must reach two different
`SceneManager.LoadScene` calls. `EditorLaunchUI`'s "Return" path already goes to `WorldScene`, so no
return-trip change is needed.

The editor facility also becomes the `type` argument that
`EditorAssemblyDraftCraftWriter.Write()` has always accepted, and
`EditorAssemblyDraftCraftLoader` starts reading it back so a craft can report where it was built.
Loading a `SPH` craft into the assembly building is **not** blocked by this plan — recording the
field honestly is the whole scope; enforcing it is a later decision.

### 2. An interior-scene loader beside the facility loader

`FacilityDataLoader` / `FacilityCatalogue` / `FacilityModelExtractor` are written around one file
(`sharedassets9.assets`) and one shape of input (a tier prefab `PPtr`). The interiors need the same
extraction against a different file, from a *scene root transform* rather than a prefab. Two
changes, in this order:

- **Generalise the extractor's entry point** so it takes an `AssetWorkspace` plus a source
  `SerializedFile` and a root transform `pathId`, instead of assuming the shared-assets file.
  `FacilityModelExtractor` already resolves cross-file `PPtr`s through the workspace and tracks
  physical paths for `.resS` streaming — that part needs no change. The prefab-specific entry point
  stays as a thin wrapper so 036d's hub path is untouched.
- **Add an interior catalogue** that, given the install's `KSP_x64_Data` directory and a facility +
  tier, names the `levelNN` file and the root transform inside it, and returns the extracted
  `ObjectNode` tree with meshes, materials and texture references — the same
  `FacilityModelResult` shape the hub already consumes, so the Unity-side builder is shared.

**Pruning is part of the extraction, not an afterthought.** The walk must skip the crew subtree by
name before descending into it; walking 5,476 nodes to discard them costs 97% of the parse for
nothing, and their `SkinnedMeshRenderer`s are a class the mesh pipeline does not handle.

### 3. Rendering the interior

Reuse the hub's builder end to end: `FacilityMaterialBuilder`, `FacilityTextureLoader` and the
`SceneMeshRenderer` material binding all apply unchanged, because the interiors' materials and
textures are ordinary `Material`/`Texture2D` objects in the same `.assets` family.

The one genuinely new consumer is the **static-batch window**: where a renderer's
`StaticBatchSubMeshCount != 0`, the node draws submeshes `[first, first + count)` of the shared mesh
and material index `i` binds to submesh `first + i`. Without it, `level12`'s 24 batched nodes each
render the entire combined building mesh on top of each other.

Lighting: the scenes ship 5–7 realtime `Light` nodes and 11–386 baked ones. Reproducing the bake is
out of scope. Build the realtime group only, and leave the baked groups unbuilt — they exist to
supplement a lightmap this project does not load, and instantiating hundreds of real point lights in
their place would be both wrong and expensive.

`ShadowPlane`, `EditorBounds` and the stray `Sphere` root are not building geometry; exclude them by
name and say so in the code, so a later reader does not think they were missed.

### 4. Camera and datum

The editor camera currently orbits the assembly origin at `(0,0,0)` with no notion of a floor. The
interior arrives in the scene's own coordinate frame; the craft must sit on the interior's floor, not
at the frame origin. Derive the floor height from the interior's own geometry (the concrete-platform
node's bounds), not from a constant, and offset either the craft root or the interior so the two
agree. The SPH's usable volume is wide and low, the VAB's narrow and tall — the two scenes get
different default camera distance and pitch for that reason alone.

## Milestones

This is too large for one branch. Split as 036 was:

- [x] **038a — interior catalogue and extraction** (`data/`, headless, no Unity). Name the six scenes,
  resolve facility+tier to file and root, prune the crew subtree, extract the node tree with meshes
  and materials. All six extract; crew subtrees excluded; every mesh reference resolves (186 of 186,
  0 null, 0 dangling); `StaticBatchWindow` carried through.
  **Correction:** this bullet originally claimed "three open questions answered". Only question 3
  was. Questions 1 and 2 were answered from asset names — the one method this plan forbids — and are
  open below.
- [x] **038b — static-batch submesh windows.** Make `StaticBatchFirstSubMesh`/`SubMeshCount` actually
  drive geometry selection. Acceptance: `level12`'s 24 batched nodes render 24 distinct slices, and
  the hub's unbatched path is provably unchanged.
- [x] **038c — two scenes, the facility type, and the per-facility defaults.** `SceneBuilder` emits both
  scenes, the hub routes to the right one, the craft writer/loader carry the field, and the
  `EditorFacility` value supplies the two behavioural defaults: hangar builds along the floor,
  hangar starts on radial symmetry. Acceptance includes the launch-orientation round trip.
- [x] **038d — interior in the editor.** Build the geometry into both scenes, realtime lights only,
  floor datum and per-facility camera framing.

## 038a measurement

Produced by extracting all six interiors through `EditorInteriorCatalogue` and counting. Verified
independently of the implementing agent's own report, which over-claimed on questions 1 and 2 below.

| scene | facility/tier as mapped | nodes kept | MeshFilters | internal | external | null | dangling | distinct meshes | batched |
|---|---|---|---|---|---|---|---|---|---|
| `level12` | SPH t1 | 48 | 26 | 24 | 2 | 0 | 0 | 3 | 24 |
| `level13` | SPH t2 | 31 | 17 | 15 | 2 | 0 | 0 | 3 | 15 |
| `level14` | SPH t3 | 61 | 24 | 0 | 24 | 0 | 0 | 24 | 0 |
| `level15` | VAB t1 | 36 | 18 | 2 | 16 | 0 | 0 | 6 | 2 |
| `level16` | VAB t2 | 45 | 25 | 8 | 17 | 0 | 0 | 6 | 8 |
| `level17` | VAB t3 | 199 | 76 | 2 | 74 | 0 | 0 | 68 | 2 |

**Every mesh reference resolves: 186 of 186, zero null, zero dangling, across all six scenes.**

**Revised by 038e.** Excluding the lens-flare billboards moves two VAB rows: tier 1 to
`24 / 6 / 2 / 4 / 0 / 0 / 5 / 2` (losing `SpotlightFlares`' 12 quads) and tier 3 to
`198 / 75 / 2 / 73 / 0 / 0 / 67 / 2` (losing `lamp_flare1`'s single quad). Corpus MeshFilter total
**186 → 173**. The invariants are unchanged: **0 null, 0 dangling, 51 batched**. The table above is
left as first measured so the delta is visible; the live figures are asserted by
`EditorInteriorCatalogueTests.Block3_AllSixInteriors_MatchBaselineStatistics`.

**The batched count corroborates the spec independently.** 24+15+0+2+8+2 = **51**, which is exactly
`docs/14` §7.19.3's "51 batched renderers, all in the interior scenes". That figure was derived by a
research probe walking raw renderer objects; this one comes from production extraction code walking
a pruned hierarchy. Two different code paths, two different node sets, same 51. The static-batch
carry-through (Block 3) is reading the right bytes.

**Pruning works, measured against the whole file:** `level12` goes 5,538 → 48 nodes, `level17`
5,665 → 199. *Implementation note:* an excluded node is still emitted as a childless husk — the
walker declines to descend but keeps the node — so `SPHCrew`, `Bakelights`, `ShadowPlane` and
`EditorBounds` still appear as empty entries in the root's child list. Harmless for 038a (they carry
no geometry), but 038d must not build GameObjects for them.

## Open questions

1. **Which `levelNN` is which tier — STILL OPEN.** 038a mapped the six scenes ordinally
   (`level12/13/14` → SPH tiers 1/2/3, `level15/16/17` → VAB tiers 1/2/3) and reported this as
   settled. **It is not settled, and the reasoning that produced it is the reasoning this plan
   explicitly forbade** — it reads the tier off the scene name. The measurements actively undercut a
   monotone tier ordering: vertex counts do not increase with the assumed tier (SPH t1 `level12`
   408,991 verts vs SPH t3 `level14` 66,856), and neither do bounds (VAB t2 `level16` spans
   ±279 × ±307 against VAB t3 `level17`'s ±207 × ±196). A "modern" scene being *smaller and simpler*
   than the one mapped below it is not what an upgrade tier looks like.

   The ordinal mapping is retained in `EditorInteriorCatalogue` as a **placeholder**, not a finding.
   Settle it in 038d by building each interior and looking at it — the working agreement about
   dumping candidates and asking rather than inferring applies exactly here.

2. **Is there a VAB tier-1 interior — STILL OPEN**, and for the same reason. 038a answered "yes,
   confirmed" on the strength of `level15`'s interior child being named `VAB_lev1_interior`. That is
   the same name-inference again, one level down; the node names were already known to contradict the
   scene names, which is why the question was asked. What *is* measured: six scenes exist, three per
   facility, all six extract cleanly. Whether they line up 1:1 with the three upgrade tiers is
   unproven.

3. **`level14`'s references — ANSWERED.** All 24 surviving MeshFilters are cross-file
   (internal 0, external 24) and **all 24 resolve, 0 dangling**. Safe to use. (The whole-file count
   before pruning was 26; the other two are inside excluded subtrees.)

### Where these numbers now live (038b)

The table above is asserted under `dotnet test` by
`tests/Periapsis.Data.Tests/EditorInteriorCatalogueTests.Block3_AllSixInteriors_MatchBaselineStatistics`,
so it can no longer drift unnoticed. The scratch-probe gap 038a left is closed.

**Two distinct-mesh columns, and the reason.** 038b first reported the baseline as wrong — `level14`
17 rather than 24, `level17` 46 rather than 68 — and the test encoded its own figures as truth. It
was not a discrepancy: 038a's column counts distinct mesh *objects* (`MeshesByPathId`, keyed by
source file + pathId) and 038b counted distinct mesh *names*, which is lower because objects share
names. Both are now asserted separately. Recorded because conflating two metrics and calling the
disagreement a regression is a mistake that will otherwise be made again.

**038b's tiling result.** `level12`'s 24 windows partition its shared 31-submesh mesh exactly: 31
slots claimed, 31 distinct, `min = 0`, `max = 30`, no gaps and no overlaps, and 0 of 24 nodes carry a
submesh count differing from their own window count. The 31 matches `docs/14` §7.19.3's stated
submesh count for this mesh, arrived at independently.

After slicing, a node's material binding degenerates to the identity — the sliced mesh holds exactly
`SubMeshCount` submeshes in window order and the renderer carries exactly that many materials — which
is why no explicit material-index remap is needed downstream.

## 038d notes

### Lights are placed from the corpus; their parameters are invented

The realtime light *positions and count* come from the scene hierarchy. Their **intensity, range,
colour and spot angle do not** — Unity's `Light` (classId 108) has no reader in `data/Scene`, so the
shipped values are unread and the loader supplies placeholders. This is labelled at the call site
rather than passed off as reference data. Decoding classId 108 is the honest fix and is the obvious
next increment if the lighting looks wrong.

A node becomes a light only when it sits **under** one of the three realtime groups, never because
its own name contains "Light" — the interiors carry geometry nodes called `SpotlightFlares` and
`indoorlightOrange` that must not become real lights. The first implementation matched on name and
would have lit those.

### Compile checking

`unity/Assets` is not covered by `dotnet test`, and 038d's first implementation shipped **six
distinct C# compile errors** in one new file (`ref` parameters on an iterator, CS1623; `yield`
inside `try`/`catch`, CS1626 twice; `return;` in an iterator, CS1622; a missing `Task` using; and an
enum ambiguity). All were found by compiling `Assets/Periapsis/Scripts` and `Assets/Periapsis/Editor`
against the real Unity 6000.3.21f1 assemblies and the synced plugins, as `netstandard2.1` at
`LangVersion 9.0`. **Do that before reporting a Unity-side milestone green** — a passing `dotnet test`
says nothing about whether the editor scripts build.

### One EditorFacility, not three

038a added the enum to `Periapsis.Data.Scene`, 038c added a second to `Periapsis.Sim.Craft` and a
third mirror under `unity/Assets`, with hand-written conversions between them. `sim` already
references `data` and Unity consumes plugin enums directly (`SymmetryToolbar` does), so none of the
duplication was forced by layering. Consolidated on the `data` one.

## 038d follow-up — why nothing rendered, and the decode bug it exposed

Two defects, found by reading the Unity console rather than by reasoning:

**1. The loader passed the install root where the data directory was wanted.**
`EditorInteriorLoader.FindDataDirectory` returned `ContentRoots.InstallRoot`, but
`EditorInteriorCatalogue` resolves `levelNN` files inside `KSP_x64_Data` — the convention
`FacilityDataLoader` already follows for `sharedassets9.assets`. Every path missed, extraction
returned an empty result, and the only symptom was one warning. Fixed, with an existence check so a
wrong path says so instead of silently building nothing.

**2. `m_Tag` was never read, so every GameObject decoded as inactive. [C]**
`docs/14` §7.5 gives the layout as `m_Component[]`, `m_Layer`, `m_Name`, **`uint16 m_Tag`**,
`m_IsActive`. `SceneGameObject.Parse` read the name and then took the next byte as `m_IsActive` —
which is the low byte of `m_Tag`. For any `Untagged` object (tag 0) that byte is 0, so **`IsActive`
decoded as `false` for every object in the corpus**. The interior built all 26 mesh nodes correctly
and then deactivated every one of them.

Measured on `level12` before and after: **48 of 48 nodes inactive → 3 of 48 inactive, and 0 of 26
mesh-bearing nodes inactive.** The spec was right and the code was wrong; the spec needs no
correction, but the omission survived because nothing consumed `IsActive` until now. Note that
§7.5's own validation oracle — parse lands exactly on the object end, 55,812 of 55,812 — could not
catch this: the probe that produced that figure reads the tag, and `SceneGameObject` is a separate
reader that happened to end at the same place because it stopped one byte early on a two-byte field
followed by a one-byte field.

**Verified in the editor:** `VesselEditorSPH` builds `Interior_SPH_Tier1` with 27 active children
(concrete platform, catwalks, ladders, support pillars, ground) and renders the hangar structure,
with no warnings.

### Still wrong, and visible in the capture

- **Materials read as untextured white/grey.** Whether `FacilityMaterialBuilder` is receiving the
  interiors' materials at all, or falling through to the grey `Standard` default, is not yet
  established — `MaterialsByGoName` is keyed by GameObject name and the interior's names may not
  match what the builder expects.
- **Camera framing is wrong**: the default view sits low, with the ground plane filling the lower
  half of the screen, rather than inside the hangar looking at the build volume.
- The husk-skip reparents children onto the skipped node's parent, so the built hierarchy is flat
  (27 siblings) rather than mirroring the scene's grouping. Harmless for rendering; worth knowing
  before anyone relies on the hierarchy shape.

## 038e — materials, batched placement, and framing

### Texture PPtrs were resolved against the wrong file **[C]**

`FacilityModelExtractor` collected each material's texture pointers, then resolved them all in a
second pass with `_workspace.Resolve(_sourceFile, …)`. A texture PPtr's `fileId` indexes the
externals table of **the file its own material lives in**, which is only the source file when the
material is in-file. The hub's materials mostly are, so the bug stayed invisible; the editor
interiors' materials are mostly cross-file, so *nothing* resolved and every surface rendered grey.

Textures now resolve at collection time, against the material's owning file. Measured:

| | before | after |
|---|---|---|
| SPH tier 1 interior | 0 | **19** |
| VAB tier 1 interior | 1 | **34** |
| all 11 hub facilities | 159 | **170** |

The hub improved too (VAB +3, SPH +3, R&D +2, LaunchPad +3 — exactly its cross-file materials), with
material count and node count unchanged at 134 and 669, so this is a strict gain rather than a
trade.

Each resolved pointer is **normalised** to `(syntheticFileId, targetPathId)` before being stored, so
two textures reached through different files can no longer collide on one `TextureRefKey` and hand
one material the other's bitmap.

*Known consequence:* `FacilityTextureDecoderTests.MaterialTextureProperties_IndexIntoEntryTexturePptrs`
still fails, and its count moved 9 → 10. It asserts every texture property indexes a non-null PPtr;
unresolvable references are now explicitly `(0,0)` instead of a non-null pointer that resolved to
nothing, so one more is counted. The test was already failing before this work; the 10 are real
material properties pointing at textures that do not resolve, and identifying them is open.

### Statically batched nodes must not be transformed again **[C]**

Unity static batching pre-transforms a batched renderer's vertices into one shared frame. Measured on
`level12`: all 24 batched nodes index a mesh whose vertices span `X[-27.1, 27.2]` — the entire hangar
— while their own node transforms carry non-identity positions and, on `SPH_1_concrete_platform`, a
scale of **5796**. Applying those on top double-transforms already-placed geometry, which is what
pushed the SPH interior's world bounds to **314 km** across.

The loader now gives a batched node the identity transform and an unbatched node its own TRS. The
flag and the ground plane rely on the latter; everything in the shared batch relies on the former.

### Framing is derived from the room, not from constants

`DeriveFloorHeight` took the lowest Y of *any* mesh, which is the ground backdrop — `SPH_lev1_ground`
spans 440 m against a ~54 m hangar — so the derived floor sat metres below the real one and the craft
was buried. Backdrop pieces (`*ground*`, `ShadowPlane`) are now excluded from the room bounds by name,
the same basis 038a used for the crew and baked-light groups.

The room is then moved so its floor centre lands on the assembly origin — the craft is not moved,
because the presentation root carries the hangar's 90° rotation and shifting it is how a craft ends
up somewhere unexpected. The camera sizes itself off the room's **short** horizontal axis: fitting
the long axis of a hangar puts the camera outside the building looking at its shell.

### The black floor was a normal-channel decode bug, not lighting **[C]**

**Correction.** 038e above first attributed the black interior surfaces to the missing baked lightmaps
and the placeholder light parameters. That was wrong, and the giveaway was in the symptom: the
transitions between lit and unlit were *hard*, and dim lighting falls off smoothly. Measuring instead
of reasoning from the plausible cause settled it in one step.

`SceneMeshGeometry.ToMeshData` returned each vertex channel's raw buffer and ignored the channel's
own `ComponentCount`. `level12`'s combined interior mesh stores **normals with dimension 4**, so the
buffer held `17,022 × 4` floats while every consumer reads normals as 3-per-vertex:

| | before | after |
|---|---|---|
| vertices / normals on that mesh | 17,022 / **22,696** | 17,022 / **17,022** |
| degenerate (zero-length) normals | **5,429** | **0** |

Every normal after the first was misaligned and roughly a third were zero-length, which shades as a
hard patchwork of lit and unlit faces — exactly what it looked like.

`GetChannel` now repacks to the component count each consumer assumes (positions 3, normals 3,
tangents 4, colours 4, UVs 2), dropping extra components and leaving missing ones at zero.
**Across the corpus this reaches 244 of 244 meshes with normals matching vertex count and 0
degenerate normals** — 110 interior meshes across all six scenes, plus 134 hub facility meshes.

This was latent for anything reading normals, tangents, colours or UVs, not just the interiors; the
hub simply had no dimension-4 normal channel to trip over.

### Skipping a childless husk is fine; skipping a structural group is not **[C]**

The husk-skip dropped **any** node with no mesh and reparented its children onto the grandparent,
which silently discards that node's transform. `level15`'s `INTERIOR_VAB_lev2 1` carries
`pos = (-3.07, 33.70, -0.08)` and no mesh of its own, so the VAB's main structure lost its 33.70 m
lift and sank exactly that far while the floor, props and ground around it stayed put — the building
buried in its own ground plane.

The mesh decode was *not* at fault, and the shipped data proves it: `INTERIOR_VAB_lev2_MeshPart0` in
`sharedassets15.assets` declares `m_LocalAABB` **Y = [−34.18, +34.18]**, which is exactly what the
decoder produced. The geometry is centred on its own origin by design and depends on the parent for
placement. Using the shipped AABB as an oracle settled in one step what the symptom alone could not.

The rule is now: skip a node only when it has **no mesh and no children** — a true childless
remainder of 038a's exclusions. A structural group is built as an empty GameObject so its transform
composes. The batched-node rule interacts with this and is stated separately, because a batched
node's vertices are baked into the **scene root's** space: such a node is parented to the interior
root with identity rather than to its own parent, so it does not inherit ancestor transforms that
would move already-placed geometry.

Verified in the editor: ground plane top `0.55`, floor `0.53`, main structure base `0.00` rising to
`68.36`.

**Lens-flare billboards are excluded; floodlight housings are not.** The
`model_runway_new_fx_flare_wide_01` quads rendered as opaque black octagons hanging in mid-air:
additive glow sprites drawn with an opaque shader. Measured before removing them — **12 of 12**
children of `SpotlightFlares` (`level15`) and **1 of 1** under `lamp_flare1` (`level17`) carry a
`MeshFilter` and **no `Light` component**, so they are decoration rather than illumination and
dropping them costs no light. Both groups are now in the exclusion set.

`FloosLights` (`level16`, 13 × `model_vab_interior_lights_flood_single`) is deliberately **kept**:
despite the name it is the physical floodlight housings, real building geometry, not sprites. Judging
the three groups by name alone would have removed it too.

Restoring the flares properly is a transparent/additive material-mapping job, not a placement one.

## 038f — `Light` (classId 108) decoded; the interiors light themselves

The remaining lighting complaint was that a global light shone through the wall behind the camera
while the rooms sat unlit. Both halves were real and both are fixed.

### The Light layout, and how it was established **[C]**

Every `Light` object in the corpus is **exactly 264 bytes — 681 of 681** across `level12`–`level17`,
so the layout is fixed with no variable-length members and offsets are constants. After the standard
12-byte `PPtr<GameObject>` component prefix, each field was identified by a property only one reading
satisfies, checked against the owning node's name:

- `m_Type` reads **0** on `Realtime_Spotlight*` (Spot), **2** on `indoorlight*` (Point) and **3** on
  `PortalWindow*` (Area) — three names, three values, each the one the engine's enum assigns.
- `m_Color` reads `(1.000, 0.334, 0.000, 1)` on the node named **`indoorlightOrange`**. An orange
  colour on a node called "orange" is not something a wrong offset produces.
- `m_SpotAngle` / `m_InnerSpotAngle` hold `(82, 63.99)` and `(30, 21.80)` — inner below outer in
  both, the invariant that separates this pair from any other two adjacent floats.
- The shadow block then reads `resolution −1`, `customResolution −1`, `strength 1`, `bias 0.05`,
  `normalBias 0.4`, `nearPlane 0.2` — Unity's documented defaults, in order.

**Falsification run over all 681 objects:** parsed 681 of 681; **0** violations of
`type ∈ {0..4}`, `colour ∈ [0,1]`, finite non-negative `intensity`, `spotAngle ∈ (0,180]`, and
`innerSpotAngle ≤ spotAngle` (**92 of 92** spots). Type distribution: Point 562, Spot 92, Area 19,
Directional 8.

**The four residuals, reported individually per `05` §5:** four lights have `range = 0`, which the
range check flags. They are `PortalWindow{TR,TL,BL,BR}` in `level12` — all `Area`, all
`m_Enabled == false`, all `intensity 0`. They are the **same four** objects as the corpus's only four
disabled lights (677 of 681 enabled), so range 0 on an authored-off zero-intensity light is
consistent rather than anomalous. **Zero unexplained anomalies.**

### Consequences

- Light parameters are no longer invented. Type, colour, intensity, range, spot and inner angle, and
  the shadow settings all come from the file. The name-substring type guess is gone: a node is a
  light because it carries a `Light`, not because of what its parent is called.
- **The baked-light groups are no longer excluded.** They were dropped while parameters were
  placeholders, on the reasoning that they only supplement a lightmap this project does not load.
  With the real values they *are* the interiors' illumination — 386 of `level16`'s lights live in
  that group — and without them a room lit by the handful of "realtime" lights stays dark. That is
  what sent the first diagnosis looking for a missing global light.
- **The editor scene's own directional light is switched off** once an interior is built. Indoors it
  is wrong twice over: a directional light has no position, so it passes straight through the walls
  from behind the camera, and the room now carries the lights the building was authored with.

Enabled lights built, per scene: SPH **15 / 4 / 52**, VAB **75 / 386 / 134** — **666** in total.
Node counts rise accordingly (SPH 48→62, 61→107; VAB 24→94, 45→428, 198→330) while MeshFilters,
batched renderers, null and dangling are untouched, which is why those are asserted separately.

*Known gap:* `level13`'s `Bakelights` is a **root-level sibling** of `SPHlvl2`, not a child, so the
"take the named facility root only" rule does not reach its 11 point lights — SPH tier 2 builds 4
lights where the file holds 15. Fixing it means deciding which sibling roots belong to the room.

### The floor datum is the surface you stand on, and the craft rests on it **[C]**

A pod placed in the assembly building appeared sunk into the floor. Two independent faults, both
measured with a downward raycast at the assembly origin rather than reasoned about:

**1. The datum was the wrong surface.** The floor height came from the room bounds' minimum — the
*lowest* geometry anywhere in the room, which in the VAB is the structure's foundation, **0.828 m
below the walkable floor**. The datum is now the highest interior surface a ray dropped at the
assembly origin actually hits, ignoring backdrop pieces for the same reason they are excluded from
the room bounds. Verified: `INTERIOR_VAB_floor` now reports `y = 0.000` exactly, with
`VAB_lev1_groundPlane` correctly beneath it at `−0.276`.

**2. A part's origin is its centre, so even a correct datum buries half of it.** The pod spanned
`−0.478 … 0.661` about an assembly origin at `y = 0`.

**First attempt, and why it was wrong.** The presentation root was lifted every frame so the lowest
point of the craft rested on the floor. That is wrong for how these editors are used: **a rocket is
assembled downward from its pod**, so keeping the lowest part on the floor made the whole craft jump
upward each time a part was added beneath it. The assembly origin has to be a fixed point with room
below it, not a function of the current craft.

### `EditorBounds` declares the build volume **[C]**

The height is not a number to invent — the scenes state it. `EditorBounds` carries one 164-byte
`MonoBehaviour` in all six interiors, whose payload opens (past the standard header and an empty name
string) with two `Vector3`s: a centre and its **half-extents**.

The reading is settled by an invariant only it produces — **`centre.y == extent.y` in 6 of 6 scenes**,
which puts the volume's floor at exactly `y = 0`, the same plane the floor raycast independently
finds:

| scene | centre | half-extents | volume (m) | floor |
|---|---|---|---|---|
| `level12` SPH t1 | `(0, 8, 0)` | `(25, 8, 35)` | 50 × 16 × 70 | 0 |
| `level13` SPH t2 | `(0, 11, 0)` | `(31, 11, 42)` | 62 × 22 × 84 | 0 |
| `level14` SPH t3 | `(0, 16, 0)` | `(48, 16, 58)` | 96 × 32 × 116 | 0 |
| `level15` VAB t1 | `(0, 32, 0)` | `(32, 32, 26)` | 64 × 64 × 52 | 0 |
| `level16` VAB t2 | `(0, 41.5, 0)` | `(45.6, 41.5, 34.4)` | 91 × 83 × 69 | 0 |
| `level17` VAB t3 | `(0, 39, 0)` | `(32, 39, 26)` | 64 × 78 × 52 | 0 |

Read as full sizes instead, the bottoms would be 4, 5.5, 8, 16, 20.75 and 19.5 — a set with no
pattern and no relation to the floor. The shapes are also the expected ones: the hangar's volume is
wide and low, the assembly building's tall and narrow, and both grow with tier.

**The assembly origin now sits at the volume's centre height**, which leaves exactly half the
authored build height below it to build into — 8 m in the tier-1 hangar, 32 m in the tier-1 assembly
building. Verified in the editor: floor `0.000`, assembly origin `32.000`. The camera's orbit centre
follows the same anchor, so it frames where the craft actually is instead of a fraction of the room.

### Still open
- The tier mapping (plan questions 1 and 2) remains unsettled.

## Out of scope

- Crew / ground-staff characters (`SkinnedMeshRenderer`, `Animation`, `Animator`).
- Baked lighting and lightmaps.
- Hangar-door and elevator animation (`level13` has four animated door nodes per §7.19.3).
- Any SPH-specific *attachment* rule. The two editors differ in scenery, in the recorded craft type,
  and in the two starting defaults above (assembly orientation, symmetry method). How parts attach to
  each other, node matching, and surface attachment are identical in both.
- Enforcing the craft type on load.
