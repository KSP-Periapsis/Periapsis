# 398-animated-facilities.md - The flags wave and the island beacon blinks

**Status:** DONE (2026-10-19). Godot head and shared `data/`; Unity frozen (ADR-017), nothing under `unity/`. Branch `398-animated-facilities`.
**From backlog:** `animated-facilities` (deleted with this plan). **Fixes:** nothing in `known-bugs.md`.

## Goal

The space centre's buildings are posed by their animation instead of drawn in their bind pose: the flag poles' cloth waves and their ropes move, and the island airfield's beacon blinks. Everything is read from the
install at run time, nothing is copied (clean-room): the formats are the ones `docs/30` and `docs/17` already specify, and what this plan adds to the spec is what each facility component does.

## Re-measured against `main` (the stub's claim)

The stub said "12 facility prefabs carry skinned meshes, bind-pose order undetermined, they render in their rest pose". Measured:

| Claim | State | Evidence |
|---|---|---|
| 12 skinned renderers, bind-pose order open | 12 are 8 `Flag` and 4 `Rope` meshes; the bind order is row-major (`30` §3 closed it for the figure, the same on the 128 facility bones) | `FacilityAnimation398Tests` |
| They draw in the rest pose | the Godot head drew the mesh at its carrier's transform (the flat bind pose), no skin at all | `FacilityTreeBuild` before this plan |
| "31 `Animator`" components animate | none does: **56 of 56** `Animator` components of the file have a null controller | `assetprobe animatorscan`, `17` §8.5 |
| "8 `Animation`" components | **8 of 8** are flag poles (one clip each, playing automatically, looping), and each skinned mesh hangs under one (12 of 12) | `17` §8.5 |
| (not in the stub) | one float curve in the placed scenery: the island's beacon, `_Color.a`, a 7 s blink | `17` §8.5 |

So the feature is small and exact: eight flag poles and one beacon. Nothing else in the buildings animates (the occlusion proxies, wrecks and ground planes carry inert `Animator`s).

## Solution

- **`data/Scene`.** `FigureClipParser` keeps a clip's float curves (`FigureFloatCurve`: path, attribute, class id, keys) which it used to walk past. `FacilityNodeAnimation` (clips, default clip, play-automatically, wrap, and
  whether the default clip loops: the clip's own non-default wrap mode wins over the component's) hangs on `ObjectNode.Animation`. `FacilityModelExtractor` gains `IncludeAnimation`, reading the `Animation` component of every
  node it walks; `FacilitySiteSource` and `SurfaceObjectSource` switch it on, and `IncludeSkin` too, so the skinned meshes carry their bones, weights and bind poses.
- **Godot, build.** `FacilityTreeBuild` gives every object holder its name in the data (`ModelNodeNameMeta`), draws a skinned mesh as a mesh of its own under its carrier, and once the tree is complete attaches the
  existing `SkinNodes` (plan 335/348: CPU skin from the bone nodes) and creates a `FacilityAnimator` for each object whose component plays by itself.
- **Godot, play.** `FacilityAnimator` (a node) plays the default clip with the shared `FigureAnimator` bound to the owner's subtree, writes each driven node's local transform through `GodotFrames.ModelNodeTransform`
  (the one place Unity-authored numbers become Godot's) and re-skins in the same frame. A float curve `_Color.a` sets the alpha of the owner's own mesh materials (copied first: the flare material is shared). Others
  are not played; none occurs.
- **Presentation performance (AGENTS.md).** Re-skinning rebuilds the cloth mesh (about 0.4 ms for a flag and rope), so the pose is written every frame within 60 m of the camera, at 30 Hz out to 1.5 km (the clips were
  authored at 24 frames a second), at 12 Hz to 4 km and not at all beyond; the clock keeps running. An animator that drives no bone (the beacon) runs every frame, it costs nothing.
- **Flag painting** (plan 350) keeps working unchanged: it finds the cloth by object name and sets a material override on the mesh instance, which the skin leaves alone.
- **Not done, deliberately.** A clip that drives its owner's own transform (none does), a controller (none exists), the wrecks' and demolition effects (`docs/17` §8.1: a different feature), other float curves (none).

## File changes

| File | Change |
|---|---|
| `data/Scene/FigureClip.cs` | Float curves kept (`FigureFloatCurve`, `FigureClip.FloatCurves`) |
| `data/Scene/FacilityNodeAnimation.cs` | New |
| `data/Model/ModelExtract.cs` | `ObjectNode.Animation` |
| `data/Scene/FacilityModelExtractor.cs`, `FacilitySiteSource.cs`, `SurfaceObjectSource.cs` | Read the `Animation` component; skin and animation on for facilities and scenery |
| `godot/Scripts/FacilityAnimator.cs` | New |
| `godot/Scripts/FacilityTreeBuild.cs` | Skinned meshes, names, finish step |
| `godot/Scripts/SpaceCentreNodes.cs`, `SurfaceObjectNodes.cs` | `Animators()` |
| `godot/Scripts/LookCheck.Animation.cs`, `LookCheck.cs`, `Harness.cs`, `Boot.cs` | Scenario `facility-animation` |
| `godot/Scripts/SurfaceObjectsCheck.cs` | The beacon phase of `surface-objects` |
| `tests/Periapsis.Data.Tests/FacilityAnimation398Tests.cs` | New |
| `docs/analysis-tools/assetprobe/AnimatorScan.cs`, `Program.cs` | `animatorscan` |
| `docs/17-ksc-facility-data.md`, `docs/20-unity-mesh-format.md`, `docs/00-project-plan.md`, `godot/README.md`, `docs/plans/backlog/` | Spec section 8.5, a closed question, the plan, the scenario, the stub removed |

## Implementation order

1. Data: float curves, `FacilityNodeAnimation`, the extractor, the sources. Tests with the install's numbers (8 flags and 4 ropes under 8 owners, 480 of 480 curve paths, 128 of 128 bones, 56 of 56 inert animators, the beacon's keys).
2. Godot: the build, the animator, the skin hook.
3. Harness `facility-animation` (listing, stored keys, the cloth moves and holds together, the seam, the cost, live time) and the beacon phase; pictures.
4. Performance throttle; spec and docs.

## Verification

- **Data tests** (`FacilityAnimation398Tests`, 7): the denominators above.
- **Independent oracles in the harness**: the driven node's rotation read back into the model's axes equals the clip's stored key (not the player's evaluation) at a middle key; the cloth's vertices travel over the clip
  (they would not if it were drawn from its carrier) and no triangle edge stretches outside 0.6 to 1.7 of its length at the start (a skin with a wrong bind order tears the cloth); the first and last pose agree; the
  beacon's alpha equals the stored key values at 0, 2.5 and 4.98 s and the picture around it differs between lit and dark.
- **Visual**: `facility-anim-flag-0..3.png` (the flag at four moments), `facility-anim-pole.png`, `surface-beacon-0..2.png`.
- **Regression**: the facility build is otherwise unchanged (`site` scenario's deck gap and the facility collision world, plan 262 and 263); the plan 350 pole flag still paints (`PoleClothPainted`); `dotnet test`.

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---|---|---|
| Re-skinning cost in the hub | Medium | Distance throttle; measured cost reported by the harness |
| The skin is per-frame CPU work like the figure's | Low | Same node as plans 335 and 348 |
| Bind order wrong for the facility meshes | High | Row-major as `30` §3, checked by the cloth's edge ratios in the animated pose (the rest-hierarchy oracle does not apply: `17` §8.5) |
| Start phase of the clips | Low | Not in the data; all start at 0 |

## Future Enhancements

1. A wind direction that the cloth follows (the original's is the clip only, as far as the data says).
2. Demolition effects and wrecks (`docs/17` §8.1).

## Outcome

Built and measured 2026-10-19. See the numbers in the merge report; the pictures are in the session's scratch folder (`h398/out`).
