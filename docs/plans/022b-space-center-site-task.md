# 022b — Task: The Space Center Site

Read `docs/plans/022b-space-center-site.md` and its umbrella
`docs/plans/022-scene-flow-and-interaction.md` before starting. Process:
`docs/plans/how-to-implement-a-plan.md`. **Stop before committing.**

**Unity scripts are C# 9.** No `with` on structs, no file-scoped namespaces, no `global using`, no
raw strings. Match surrounding conventions.

**`022a` must be landed and verified before this part starts.**

## Context files to read first

| File | Why |
|------|-----|
| `unity/Assets/Periapsis/Scripts/Surface/SurfaceModeController.cs` | Source of the ground mesh this plan reuses. Read the class doc in full — it explains the coordinate conventions and why the origin is fixed rather than recentred |
| `docs/19-camera-and-origin-contracts.md` | **Read §1–§4 before writing any placement code.** Coordinate spaces, the six invariants, the two placement mechanisms, and the `Factor = 1` precision limit |
| `unity/Assets/Periapsis/Scripts/DemoFreePlayHost.cs` (`PlaceKscAnchor`, `KscTransform`, `EnterSpaceCenterMode`) | `022a`'s anchor and hub mode — what this plan builds on |
| `unity/Assets/Periapsis/Scripts/HubCameraOrbit.cs` | The existing hub camera; needs the ground clamp in Block 2 |
| `unity/Assets/Periapsis/Scripts/LaunchPad.cs` | Per-frame placement plus the screen-size floor and LOD culling. Copy the *culling*; do NOT copy the per-frame placement (see below) |
| `unity/Assets/Periapsis/Scripts/BodyRenderer.cs` | `BodyFixedToMeshLocal`, `TryGetBodyTransform`, `ComputeTier`, `ExaggerationCapDisplay` |
| `unity/Assets/Periapsis/Scripts/SolarSystemCamera.cs` | Produces `CameraOriginInertial`, consumed by `BodyRenderer` and `LaunchPad`. `022a` threaded a `HubMode` flag through it — do not add a seventh branch without reading `19` §6 first |
| `unity/Assets/Periapsis/Editor/SceneBuilder.cs` (`BuildFreePlayScene`) | Scenes are generated here. **Never hand-edit a `.unity` file** |

## Block 1 — SpaceCenterController skeleton

**File:** `Scripts/SpaceCenter/SpaceCenterController.cs` (new)

- `[RequireComponent(typeof(DemoFreePlayHost))]`, mirroring `LaunchPad` and `SurfaceModeController`.
- **Do not re-implement mode entry.** `022a`'s `DemoFreePlayHost.EnterSpaceCenterMode` already pins
  the close-up factor, freezes the session, sets the pad origin and starts the hub camera. This
  controller only owns the site's contents, attaching them to `DemoFreePlayHost.KscTransform` once
  that anchor exists (it is placed a few frames after entry — see `19` §I5).
- Handle the anchor not existing yet: poll `KscTransform` for null rather than assuming `Start`
  ordering.
- Site is empty at this block — verify attachment and teardown in isolation first.

**Acceptance:** entering the hub via the `022a` toggle attaches an empty site root under the anchor;
entering and exiting five times leaves no duplicate roots and a clean console.

## Block 2 — Ground clamp on the existing hub camera

**File:** `Scripts/HubCameraOrbit.cs` (modify)

`022a` already delivers orbit and zoom; do not write a second camera. What is missing is an altitude
clamp — it currently clamps `distance` only, so a low pitch drives the camera through the ground.

- Clamp against the **actual terrain** from Block 3, not an assumed flat plane or a fixed radius.
- Keep the existing serialized fields and conventions.

**Acceptance:** no camera position reaches below the ground mesh from any pitch or yaw.

## Block 3 — Terrain

**File:** `Scripts/SpaceCenter/SpaceCenterController.cs` (modify)

- Ground under the site comes from **Surface mode's existing ground mesh path**. Do not write a
  second terrain implementation and do not copy `SurfaceModeController`'s mesh code — call into it or
  factor the shared piece out.
- Note the class doc's warning about the two lat/lon conventions before touching anything that
  computes a surface position.

**Acceptance:** ground renders under the site, matches the body's terrain, and the camera clamp in
Block 2 works against it.

## Block 4 — Structures

**File:** `Scripts/SpaceCenter/SpaceCenterController.cs` (modify)

- A serialized list of structures — id, label, colour, size, body-fixed offset — so runway and
  tracking station can be added later without a code change. This part ships two entries: assembly
  building and launch pad.
- Placement: **parent each structure under `DemoFreePlayHost.KscTransform`** and set a local offset.
  That anchor is already parented to the body mesh, so position and rotation are inherited — no
  per-frame placement code, and nothing else writes those transforms. **Never a fixed Unity world
  position.**
- Do **not** use `BodyRenderer.TryPlaceOnBody` per frame here. It is correct for objects whose
  body-fixed position changes (a landed vessel) and wrong for a static cluster; `19-camera-and-origin-contracts.md`
  §3 has the comparison. The earlier draft of this task specified it — that guidance is superseded.
- If you need a radius for any reason, look it up **by id**, never `Bodies[bodyId]` — `World.Bodies`
  is a list and indexing it by id returns the wrong body (`19` §I3, and the bug that cost 022a a
  session).
- Apply the same screen-size floor and `BodyRenderer.ComputeTier` culling `LaunchPad` uses, with the
  same close/SOI multipliers, so the complex culls on the deck's tier.
- Placeholder cube meshes are fine; real models are a later plan.

**Acceptance:**
- Both structures visible, sitting on the terrain near the pad deck.
- **Rotation check (required):** time-warp the body through a fraction of a rotation — complex, deck
  and terrain stay rigidly together. Any relative drift fails this block.
- Zooming to system scale culls the complex on the same tier as the deck.

## Block 5 — SceneBuilder wiring

**File:** `Editor/SceneBuilder.cs` (modify)

- Add `SpaceCenterController` to the SimHost GameObject in `BuildFreePlayScene`, beside `LaunchPad`
  and `SurfaceModeController`, with a comment in the same style as the existing ones. No camera
  component is added — `HubCameraOrbit` is created at runtime on the anchor by `022a`.
- Guard at runtime too if the existing components do — `DemoFreePlayHost.EnsureRenderer()` shows the
  pattern for a scene that has not been rebuilt.
- Do **not** rename the scene here; that is `022e`.

**Acceptance:** `Periapsis → Build Scenes` produces all five scenes, leaves the Editor on
`LoadingScene`, and the rebuilt scene enters the hub correctly.

## Quality gate

- Compile clean — no new warnings.
- Rotation check passed and reported explicitly.
- Regression: Surface mode (G) still enters and exits; editor → Launch still reaches the pad.
- Touches only `unity/`; if any change reaches `sim/` or `data/`, run `unity/sync-plugins.ps1`.
- **Stop before committing.** Report which acceptance criteria pass and which do not.
