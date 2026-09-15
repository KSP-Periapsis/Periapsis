# 038c-two-editor-scenes — Task

> **Status: done.** Two editor scenes, facility defaults, craft type. Sim 1061/1061.

Read `docs/plans/038-editor-interiors.md` first — Solution §1 and especially **the dated correction
about where the 90° rotation goes** are binding. Getting that wrong is the single biggest risk in
this milestone.

**No interior geometry in this milestone.** That is 038d. Here the two scenes exist, route correctly,
carry the right defaults, and record the right craft type — against the current empty backdrop.

**Unity scripts are C# 9.** Anything under `unity/Assets/` must compile as C# 9: no file-scoped
namespaces, no `with` on structs, no raw strings, no `global using`. `sim/` and `data/` may use
modern C#. See `unity/README.md`.

No code in this doc is prescriptive — read the actual files. **Stop before committing.**

## Context to read first

- `unity/Assets/Periapsis/Editor/SceneBuilder.cs` — `BuildVesselEditorScene` (~line 223) and how
  every other scene is emitted. This generator is the **only** way scenes are produced; never
  hand-edit a `.unity` file.
- `unity/Assets/Periapsis/Scripts/SpaceCenter/SpaceCenterController.cs` — `FacilityActionByName`
  (lines 316-317, both entries currently `VesselEditor`), `WireFacilityMarkers` (~line 627) and
  `OnAssemblyClicked` (~line 854).
- `unity/Assets/Periapsis/Scripts/VesselEditor/VesselEditorController.cs` — where the facility value
  is serialized and from where everything else reads it.
- `unity/Assets/Periapsis/Scripts/VesselEditor/EditorSaveLoadUI.cs` — `SaveDraft`, which currently
  calls the craft writer with no `type`.
- `unity/Assets/Periapsis/Scripts/VesselEditor/EditorPreviewRenderer.cs` and
  `EditorOrbitCamera.cs` — the presentation root and the camera that must inherit the rotation.
- `unity/Assets/Periapsis/Scripts/VesselEditor/SymmetryToolbar.cs` — reads `draft.ToolMethod`.
- `sim/Craft/EditorAssemblyDraft.cs` — `_toolMethod` default at **line 60** and the reset path at
  **line 334**. Both.
- `sim/Craft/EditorAssemblyDraftCraftWriter.cs` — the `type` parameter that already exists.
- `sim/Craft/EditorAssemblyDraftCraftLoader.cs` — which does not read `type` back.
- `sim/Craft/CraftAssembly.cs` lines 340-390 — **read this to understand why you are NOT touching
  it.**

## Blocks

### Block 1 — `EditorFacility` and two scenes

Introduce the facility value (assembly building / spaceplane hangar). It needs to be visible to both
`sim/` and the Unity scripts — decide where it lives based on what already crosses that boundary, and
say why in a comment.

`SceneBuilder` emits `VesselEditorVAB.unity` and `VesselEditorSPH.unity` from one parameterised
routine. The old `VesselEditor.unity` goes away; grep for every string reference to it and update all
of them. Both scenes get identical component wiring — the facility value is serialized on the
controller and is the only structural difference.

Register both scenes wherever the build settings / scene list is maintained, the same way the
existing scenes are.

### Block 2 — Route from the hub

`SpaceCenterController` must send the assembly building to one scene and the spaceplane hangar to the
other. `FacilityActionByName` has one `VesselEditor` action serving both; split it, or carry the
target with the action — your call, but the action switch stays in the controller, per 037's note.
Do not regress 037's marker/outline/notice behaviour.

### Block 3 — Per-facility symmetry default

`EditorAssemblyDraft._toolMethod` is hardcoded to `EditorSymmetryMethod.Mirror` in **two** places
(field initialiser line 60, reset path line 334). Both must take a facility-supplied default:
assembly building → `Mirror`, spaceplane hangar → `Radial`.

Missing the reset path means a reset silently reverts the hangar to mirror — assert both in tests.
The default must not change what the toolbar can switch to at runtime.

*Note for your own sanity: this is deliberately the reverse of the original game's pairing. It is
what the user asked for. Do not "fix" it.*

### Block 4 — Hangar builds along the floor, in presentation only

Read the plan's dated correction before writing a line of this.

**Do not touch `CraftAssembly.AssemblyToBodyBasis` or any of its 79 usages.** The assembly frame,
the attach pipeline and the `.craft` geometry are identical in both editors. The hangar differs only
in how that frame is *presented and framed*: the editor's presentation root is rotated 90° so the
craft lies along the floor, and the camera's default framing suits a long low volume rather than a
tall narrow one.

Rotate **the presentation root itself** — one parent transform that the parts, the offset gizmo, the
symmetry ghosts and the CoM/CoT markers all inherit. Rotating children individually is a known
failure mode in this project and will silently break as soon as anything else is added.

### Block 5 — Craft type round trip

`EditorSaveLoadUI.SaveDraft` passes the facility as the writer's `type`.
`EditorAssemblyDraftCraftLoader` reads the field back and exposes it. Loading a hangar craft in the
assembly building is **not** blocked — recording the field honestly is the whole scope.

## Tests

In `tests/Periapsis.Sim.Tests/`, following existing conventions:

- symmetry default is `Mirror` for the assembly building and `Radial` for the hangar, **and survives
  a reset** in both cases
- writer records the facility as `type`; loader reads it back; round trip through both facilities
- **the equivalence test that protects Block 4:** an identical part layout produces byte-identical
  `.craft` geometry regardless of which facility the draft was created for. If this fails, the
  rotation has leaked out of presentation and into the model — stop and report rather than adjusting
  the test.

## Done when

- [x] `dotnet test` green across the solution, except the one known pre-existing failure
  `FacilityTextureDecoderTests.MaterialTextureProperties_IndexIntoEntryTexturePptrs`. Anything else
  is yours.
- [x] Everything under `unity/Assets/` compiles as C# 9.
- [x] `unity/sync-plugins.ps1` has been run (this milestone changes `sim/`), and you say so.
- [x] No `.unity` file was hand-edited. Note in your report that the user must run
  `Periapsis/Build Scenes` to regenerate scenes.

Then **stop and report**. Do not commit.

**Outcome.** Delivered, after repair: the milestone was reported green while the sim test
project did not compile. Fixed there — the craft writer taking its type from the draft, the
loader tests round-tripping through the writer, CoM/CoT markers parented to the presentation
root, and the duplicated EditorFacility enums collapsed to one.
