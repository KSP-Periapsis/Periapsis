# 038d-interior-in-editor — Task

> **Status: done.** Interiors built into both scenes, textured and lit.

Read `docs/plans/038-editor-interiors.md` first — the **038a measurement** section and the two still-
open questions about tier mapping are load-bearing here. This is the milestone that puts geometry on
screen, so it is the first time anyone can *look* at the thing and judge it.

**Unity scripts are C# 9.** No file-scoped namespaces, no `with` on structs, no raw strings, no
`global using` under `unity/Assets/`. `sim/` and `data/` may use modern C#.

No code in this doc is prescriptive — read the actual files. **Stop before committing.**

## Context to read first

- `unity/Assets/Periapsis/Scripts/SpaceCenter/FacilityDataLoader.cs` — the extraction seam and the
  template store. The interior loader is its sibling, not its replacement.
- `unity/Assets/Periapsis/Scripts/SpaceCenter/SpaceCenterController.cs` — `BuildFacilityNode` and
  the progressive build loop with a per-frame millisecond budget. The interior build should follow
  that pattern rather than freezing on entry.
- `unity/Assets/Periapsis/Scripts/SpaceCenter/FacilityMaterialBuilder.cs` and
  `FacilityTextureLoader.cs` — reuse both unchanged. The interiors' materials and textures are
  ordinary objects in the same `.assets` family.
- `data/Scene/EditorInteriorCatalogue.cs` — 038a's entry point, and the placeholder tier table.
- `unity/Assets/Periapsis/Scripts/VesselEditor/VesselEditorController.cs` — `PresentationRoot` and
  the facility value; the interior is a *sibling* of the presentation root, not a child of it.
- `unity/Assets/Periapsis/Scripts/VesselEditor/EditorOrbitCamera.cs` — framing to adjust.

## Blocks

### Block 1 — Build the interior into both editor scenes

A loader component that, given the facility and tier, extracts through `EditorInteriorCatalogue` and
instantiates the node tree with real materials and textures, reusing the hub's builders.

**The interior must not be parented under `PresentationRoot`.** That root carries the hangar's 90°
lay-along-the-floor rotation, which applies to the craft being assembled, not to the building around
it. Parent the interior to the scene root or to a dedicated sibling transform.

Build progressively with a per-frame budget, as the hub does, so entering the editor does not freeze.

### Block 2 — Do not build what 038a deliberately excluded

038a's exclusions leave **childless husk nodes** in the tree (`SPHCrew`, `VABCrew`, `Bakelights`,
`VAB_Interior_BakeLights`, `Lighting_Baked`, `ShadowPlane`, `EditorBounds`, `Sphere`). They carry no
geometry. Skip them rather than creating empty GameObjects for them, and say in a comment that they
are husks from the extraction exclusion rather than nodes that happen to be empty.

### Block 3 — Lights: realtime only

Build the realtime light group (`Editors_DayLights` / `Day Lights` / `Lighting_Realtime`) as real
lights. The baked groups are excluded at extraction and stay excluded — they supplement a lightmap
this project does not load, and instantiating 386 point lights in their place would be both wrong and
expensive. Report how many realtime lights each scene contributes.

If the result looks too dark or too flat without the bake, **say so in your report rather than
inventing compensating lights**. That is a judgement for the user to make by looking.

### Block 4 — Floor datum and camera framing

The craft must sit on the interior's floor, not at the scene frame's origin. Derive the floor height
from the built geometry's own bounds — the concrete-platform / ground-plane node is the obvious
source — rather than from a constant, and offset so craft and floor agree. Say which node you used.

Camera: the hangar's usable volume is wide and low, the assembly building's narrow and tall. Give
each a default distance and pitch that frames its own interior, and make sure the existing orbit and
zoom limits do not trap the camera inside a wall.

### Block 5 — The tier question, settled by looking

Plan questions 1 and 2 are still open: the ordinal tier mapping in `EditorInteriorCatalogue` is a
**placeholder**, and the measurements argue against it (vertex counts and bounds do not increase with
the assumed tier).

Make the tier selectable — a serialized field on the loader, like `SpaceCenterController.facilityTier`
— so all three can be viewed without a rebuild. Then, for **each of the six interiors**, capture what
it actually looks like and report it, so the user can identify which is which.

**Do not decide the mapping yourself from names, node names, or file order.** Report what you
observed and hand the identification to the user. This is the project's standing rule about dumping
candidates and asking rather than inferring.

## Done when

- [x] Both editor scenes open inside a real, textured interior.
- [x] `dotnet test` green except the one known pre-existing failure
  `FacilityTextureDecoderTests.MaterialTextureProperties_IndexIntoEntryTexturePptrs`. Run it; report
  actual output.
- [x] `unity/sync-plugins.ps1` run if `sim/` or `data/` changed, and you say so.
- [x] Everything under `unity/Assets/` compiles as C# 9.
- [x] No `.unity` file hand-edited; note that the user must run `Periapsis/Build Scenes`.
- [ ] Your report states, per scene: realtime light count, node count built, which node gave the floor
  datum, and what the interior looks like.

Then **stop and report**. Do not commit.

**Outcome.** Delivered, after substantial repair. Six C# compile errors in the new loader
were invisible to `dotnet test`; a compile of `Assets/Periapsis/Scripts` and `.../Editor`
against the real Unity assemblies is now the standard check for Unity-side work.

**Not done, and deliberately left open:** the tier mapping (Block 5). The ordinal map stands
as a labelled placeholder and needs a look in the editor, not an inference.
