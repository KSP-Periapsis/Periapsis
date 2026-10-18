# 352-crew-portraits.md — Live crew portraits in the flight Crew window

**Status:** DONE (2026-10-18). Godot head (Unity frozen, ADR-017); the reader and the rules are in `data/` and `sim/`. **Branch:** `352-crew-portraits`. Picks up the backlog stub `crew-iva-portraits`; what is left of it (the interior spaces) stays there.

## Goal

In flight, the Crew window shows every person aboard as a small live portrait: the install's in-cockpit figure (`kerbalMale` or `kerbalFemale` by the roster's sex), head and shoulders, drawn in a viewport of its own with its own light and backdrop, name and trait under it. The figure idles, looks around, blinks and makes faces from the install's non-legacy clips, crossfading by state; a high g-load or a fast spin makes it afraid. Clicking a portrait shows that person's details and the EVA button.

## Problem

- `docs/30` §5.5 decodes the non-legacy clip values and §5.4 the CRC-32 binding of a clip's curves to nodes, but the product reader (plan 348) reads legacy clips only, so nothing can play the 132 non-legacy clips (`head_idle`, the `head_rotation_*` look-ats, the `facialExp_*` and `head_faceExp_*` expressions, the `idle_anim*` body idles).
- The Crew panel (plan 285) is a list of text rows with EVA buttons; no head draws a crew portrait.
- The sim has no g-load figure: nothing says "this person is being pressed into the seat".

## Solution

**Reader (`data/Scene`, shared).**
- `MecanimClip` / `FigureClipParser.ParseNonLegacy`: name, start and stop, loop flag, the `GenericBinding` list (path hash, attribute, type, first curve, width), the streamed cubic keys per curve, the dense frame-major samples, the constants and the clip's own first/last value array. `Evaluate(curve, t)` reads any curve; the object must end exactly where its events do. (`m_MuscleClipSize` runs 388 bytes over the serialized length on every clip, so it is not used as an oracle.)
- `PathHash.Crc32` and `MecanimClip.ToFigureClip(nodePaths)`: each transform binding whose hash matches a node becomes a `FigureCurve` (position, rotation, scale) on that node. A streamed cubic is reproduced exactly by a Hermite spline from the key values and the slopes at both ends of the piece (the derivative of `((k0 dt + k1) dt + k2) dt + k3`); the components of one binding join on the union of their key times. Animator-level values (type 95), sprite swaps and unresolved hashes are dropped. The quaternion order is x, y, z, w (`[P]` in `docs/30`; the first picture decides it).
- `CrewFigureReader.Read(dataDirectory, root, includeNonLegacy: true)` adds every non-legacy clip of the file with at least one transform binding and every binding resolving against the prefab's nodes (`kerbalMale`: 69, `kerbalFemale`: 41).
- `FigureAnimator.EvaluateOver(pose, weight)`: plays a clip over a pose another animator wrote (the head and face layers over the body).

**The state table, `[H]`** (`sim/Presentation/CrewPortraitRules.cs`; the data does not say which clip goes with which state, `docs/30` §9 q5): `CrewMood` (calm, strained, afraid, panicked) from the vessel's g-load and spin rate with a hysteresis; `CrewPortraitController` picks three layers by clip name and by what the figure has: body (`head_idle` loop, with an `idle_anim*` one-shot now and then), head (`head_rotation_*` look-arounds when calm, the `panicLookingUp` / `panicShake*` ones when afraid) and face (`facialExp_*` / `head_faceExp_happy*` now and then when calm; `head_faceExp_panic_*` in the three stages of fear; the female rig has no fear face and shows the head shakes only). Timings come from a deterministic generator seeded by the person's name.
- `DemoFreePlaySession.CrewGLoad` / `CrewSpinRate`: proper acceleration of the controlled vessel (thrust + drag + lift over mass, in g) and the body rate.

**Godot (`godot/Scripts`).**
- `CrewFigureActor.BuildPortrait` builds the in-cockpit prefab as the walking figure is (same node and skin code) and plays the three layers.
- `Ui/CrewPortraitTile`: a `SubViewport` of its own world (own camera, one directional light, a flat dark environment as the backdrop; 112 x 112), the head and shoulders framed from the head bone, name and trait labels. It updates at 15 fps and only while the tile is visible in the tree; a hidden panel updates nothing. `CrewPanel` shows 6 tiles per page (3 columns) with a pager when more people are aboard; a click on a tile shows the person's details (role, status, mood, g-load) and the EVA button.
- `Boot` prefetches the in-cockpit prefabs and their textures in the background with the walking figures.

**Extra (owner, plan 350's flag buttons).** The New Game page's and the hub's flag buttons show only the flag image (no text) with the tooltip "Change flag"; the editor top bar's button already had no text and gets the same tooltip. The flag's name is kept as button meta `flagName` for the harness checks.

**Extra (owner, launch sites).** In the VAB and SPH the Launch button opens a list of launch sites on a press held about 0.4 s or a right click (`EditorTopBar.SetLaunchSites`, `VesselEditor.LaunchSites` / `LaunchAt`): the space centre's own site first, then the pads (VAB) or runways (SPH) of `SurfaceSites.LaunchSitesFor`, as plan 346 classifies them. A plain click still launches at the default; a held press that opened the list does not launch.

## File Changes Summary

| File | Change | Rationale |
|------|--------|-----------|
| `data/Scene/MecanimClip.cs` | New | Non-legacy clip, `PathHash`, parser, `ToFigureClip` |
| `data/Scene/FigureClip.cs`, `FigureAnimator.cs`, `CrewFigureReader.cs` | Modify | Partial parser; `LoopFlag`; `EvaluateOver`; `includeNonLegacy` |
| `sim/Presentation/CrewPortraitRules.cs`, `DemoFreePlaySession.CrewLoad.cs` | New | Mood, layered clip table (`[H]`), g-load and spin |
| `sim/Presentation/DemoFreePlaySession.cs` | Modify | One call in `CaptureFrame` |
| `godot/Scripts/CrewFigureActor.cs`, `CrewFigureLibrary.cs` | Modify | Portrait figure, in-cockpit prefab, prefetch |
| `godot/Scripts/Ui/CrewPortraitTile.cs`, `Ui/CrewPanel.cs`, `Hud.cs` | New / modify | Tiles, paging, details |
| `godot/Scripts/EvaCheck.Portraits.cs`, `EvaCheck.cs` | New / modify | `-eva-script portraits`: pictures, expression change, frame cost |
| `tests/Periapsis.Data.Tests/MecanimClip352Tests.cs`, `tests/Periapsis.Sim.Tests/CrewPortraitRules352Tests.cs` | New | Against the spec's numbers; the rules |
| `docs/30-crew-figure.md`, `docs/00-project-plan.md`, `godot/README.md`, `docs/plans/backlog/*` | Modify | §11 reader, `[H]` table, the remainder as a stub |

## Verification

- Data tests: 167 of 167 non-legacy clips parse and S+D+K equals the delta count and the binding widths; each curve's first and last value equals the clip's own delta (87,636 curves, 0 failing); 127 of the 132 clips of the player file bind to an Animator's hierarchy; hand-built bytes, the cubic and the CRC-32 check value.
- Sim tests: the mood thresholds and hysteresis, the controller's layers, one-shots ending, a missing clip skipped, determinism.
- Harness `eva -eva-script portraits`: pictures of 1 and 3 crew, a forced fear expression against calm, frame time with the panel closed, open at 3 portraits, and open with a hidden panel; clips read from the drawn figures.

## Outcome

(Pictures show install content and are not committed.)

- **Reader:** 167 of 167 non-legacy clips parse; `S + D + K` equals the delta count and the binding widths on 167 of 167; every curve's first and last value equals the clip's own delta (87,636 of 87,636, worst relative error 0); 127 of the 132 clips of `sharedassets0.assets` bind completely to one of its 27 Animator hierarchies (15,834 transform bindings); `kerbalMale` binds 69 clips, `kerbalFemale` 41. `m_MuscleClipSize` is 388 bytes over the serialized length on every clip and is not an oracle (the end after the events is).
- **Portraits:** `eva -site pad -eva-script portraits` with the Kerbal X (3 crew: two male, one female) and the Aeris 4A (1 crew): every person aboard has a 112 x 112 portrait with a built figure; the calm pictures (`crew-portraits-3.png`, `-1.png`) show the heads and shoulders in the window; forcing the panicked mood changes the layers to `head_rotation_panicShakeCircle` and, on the male rigs, `head_faceExp_panic_extremeVar2` (the picture shows the open mouths; the female rig, which has no fear face, only shakes her head); a click on a portrait shows the details and the EVA button; the hatch script (out and back in through the panel buttons) still passes.
- **Cost:** a portrait update (clip choice, three layers, pose, CPU skin) is 0.8 to 1.4 ms of script time; the viewport's own render is 0.13 ms CPU and 0.26 ms GPU for one portrait on the iGPU (a render measured at 7.5 ms CPU while three redraw at once and other agents' runs shared the machine). Tiles redraw at 15 Hz at most, one tile per frame in turn, only while visible: the closed window had 0 redraws in 120 frames. The frame-time readings of the harness (closed 31.5 ms, open 59.2 ms; with one crew 25.9 and 51.6) are **not usable** as a cost figure: four other Godot runs shared this machine, and the same scene read 126 ms per frame after the window was closed again; the numbers above are per render and per update, which do not depend on that load.
- **Tests:** see the report (full `dotnet test` once at the end). New: 7 Data (`MecanimClip352Tests`) and 22 Sim (`CrewPortraitRules352Tests`).
- **Extras:** the flag buttons show only the flag with the tooltip "Change flag"; the Launch button's site list (press held 0.4 s or right click) is built, but not pushed through a harness run (a plain click path is unchanged).

## Not done

- Interiors, a first-person camera, the slim-suit in-cockpit rigs, the five unbound clips (`docs/plans/backlog/crew-iva-portraits.md`).
- The Launch site list and the flag button text were not exercised by a run of their own beyond the existing editor and hub scenarios compiling.
