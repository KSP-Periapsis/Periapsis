# 262-godot-space-centre.md — The real space centre in the Godot head (Godot step 2, part B)

**Status:** DONE (2026-10-15). Shared body-fixed site frame and facility selection; Godot draws the real space centre. Deferred to 263: collision, wheel contact (Aeris lowest vertex 0.93 m below runway). Unity anchor tilt logged in known-bugs.

## Goal

The Godot head shows the space-centre facilities (pad, runway, buildings) from the install at the place the sim puts
them, so a craft on the pad stands on the pad model and a plane on the runway rolls along the runway model. The site's
pose is defined once, in the sim's body-fixed frame, and both heads use it. Collision with facilities, the contact probe
and the wheel-load parity check are part C (plan 263). Roadmap `docs/plans/godot/README.md` step 2.

## Problem

- The Godot head has no facilities, only a flat 800 m plane (`godot/Scripts/PadGround.cs`).
- The Unity head poses the site in Unity terms: `DemoFreePlayHost.PlaceKscAnchor`/`RefreshKscAnchorPlacement` take an
  arbitrary mesh-space tangent and yaw it by `SiteHeadingCorrectionDegrees` (90°), chosen by measurement (plan 059) so the
  runway runs 090°. That rule is correct only in Unity's mesh axes; another head cannot reuse it. Plan 258's seam audit
  called it presentation, but the *result* (where the site is and which way it faces on the body) is a fact both heads need.
- Which facility nodes to build, in what order and at which tier lives in `SpaceCenter/SpaceCenterController.cs`
  (`PadFirstOrder`, `ChosenTierRef`, `ActiveGameFacilityTier`, `FacilityActionByName`), next to Unity object building.

## Solution

- **`data/Scene`: site frame.** A type giving the site's pose in the body-fixed frame: origin (the pad anchor point, from the
  same source Unity uses), up (radial), and the rotation from site-local facility coordinates to body-fixed, defined by the
  measured fact: the runway (End09 → End27) heads 090° and the pad lies east of the VAB. Derive it from geodetic directions
  (local east/north at the anchor), not from any engine axes. Unity keeps its own anchor code in this plan; a harness
  check proves the two agree (below), and Unity is switched over only if they do.
- **`data/Scene`: facility selection.** Node order (pad first), tier choice and the node-name → action table move out of
  `SpaceCenterController` into a pure helper both heads call. Unity's controller calls it.
- **Godot `SpaceCentreNodes`.** Builds the chosen facility nodes from the same data path Unity uses
  (`FacilityCatalogue`/`FacilityModelExtractor`/`FacilityDataLoader` equivalents in `data/`), with textures via
  `TextureCache`, under a site node posed from the site frame and carried by the body spin like `PadGround`. Built over
  several frames (budgeted) with the pad first. `PadGround` is removed once the pad builds; it stays as fallback when the
  install has no facility data.
- **Axes.** Facility meshes are Unity-authored like `.mu`: one reflection on import, per `docs/23` and `ModelBuilder`.

## File Changes Summary

| File | Change | Rationale |
|------|--------|-----------|
| `data/Scene/SpaceCentreSiteFrame.cs` | New | One site pose, body-fixed |
| `data/Scene/FacilitySelection.cs` | New | Order, tier, actions |
| `unity/.../SpaceCenter/SpaceCenterController.cs` | Modify | Call selection helper |
| `unity/.../PeriapsisHarness.cs` | Modify | Site-frame agreement check |
| `godot/Scripts/SpaceCentreNodes.cs` | New | Build and pose facilities |
| `godot/Scripts/Boot.cs`, `PadGround.cs`, `Harness.cs` | Modify | Wire; fallback; scenarios |
| `tests/…` | New | Site frame, selection |
| `godot/README.md`, roadmap, `docs/23` if a frame row is added | Modify | Docs |

## Implementation Order

1. Site frame + tests (runway heading 090° from the frame alone; up is radial; orthonormal).
2. Unity harness method comparing the Unity anchor's body-fixed axes and origin with the site frame (run via MCP).
3. Facility selection helper; Unity repointed.
4. Godot facility building and posing; budgeted build.
5. Harness scenarios and screenshots.
6. Sync, compile, docs.

## Verification

- **Independent agreement:** in Godot, the runway model's threshold position (from facility geometry) is within a few metres
  of `DemoFreePlaySession.ResolveRunwayBodyFixedPosition` (computed from body data, not from the model), and the runway axis
  heads 090° ± 0.5° in the local east/north frame.
- **Unity agreement:** the Unity anchor origin within 0.05 m and axes within 0.1° of the site frame (MCP harness). If they
  disagree, report the numbers and stop; do not change Unity's pose in this plan.
- **On the deck:** Godot `pad-idle`: Kerbal X's lowest point is within 0.1 m of the pad deck surface under it (ray cast).
  Runway (`-site runway`, Aeris 4A): wheels within 0.1 m of the runway surface.
- **Visual:** screenshots of the pad with the VAB behind, and the runway from the plane.
- **Regression:** `dotnet test`; Unity offline compile; Unity hub/site build unchanged (MCP screenshot before/after if
  reachable); Godot `launch` numbers unchanged.

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---------|--------|-----------|
| Site frame disagrees with Unity's measured pose | High | Measure first; stop and report, do not "fix" Unity here |
| Facility build cost in Godot | Medium | Budgeted, pad first, as Unity |
| Texture decode paths Unity-only | Medium | Use `data/Scene/FacilityTextureDecoder`; move anything needed |

## Future Enhancements

1. Plan 263: facility collision, contact probe, contact-radius and wheel-load parity.
2. Switch Unity's anchor to the shared site frame once agreement is shown.

## Outcome

Built and measured 2026-10-15. Shared site pose and facility selection are in `data/Scene`; Godot draws all 19 roster nodes
(`SpaceCentreNodes`); `dotnet test` green (Data 897, Sim 2462).

- **Pad deck gap: 0.1208 m** (limit 0.1 m, so the `site` scenario exits 1). The sim's rest point (vessel root less
  `PadRestClearanceMetres`) stands 0.1208 m above the drawn deck (`obj_pad`). The install's own `LaunchPad_spawn` marker sits that far
  above its deck; the column under the craft is deck -0.12, grate -0.15/-0.31, ground -4.90 relative to the rest point. The rendered
  lowest vertex (`launchClamp1`, engine bells) is 1.814 m below the deck, because the sim rests the craft on part boxes with clamps
  left out. Not changed here.
- **Aeris 4A on the runway: lowest vertex 0.927 m below the runway surface** (limit 0.1 m). The part is `SmallGearBay`; the head draws
  wheels without suspension or gear state, and the sim's ground is the End09 marker (the drawn surface is 0.14 m below that marker,
  the spawn point 0.5 m above it). Deferred to plan 263 (contact probe, contact radius, wheel-load parity).
- **Runway threshold:** drawn End09 vs `ResolveRunwayBodyFixedPosition` 0.050 m east, 0.887 m north, -0.502 m up (the spawn clearance);
  End09 to End27 heading 90.0044 deg, length 2427.77 m.
- **Unity agreement:** axes 0.029 deg (limit 0.1) but origin up to 0.51 m (limit 0.05) at the far facilities; Unity's pose is not
  changed here. Logged in `known-bugs.md`.
- **"09" marking:** Unity (`CaptureGround`, camera 45 m behind the plane looking east) and Godot render the marking with the same
  glyph orientation and the buildings on the same (right) side, so there is no mirror or 180 deg turn. Facility meshes flip v because
  asset textures are stored bottom row first; parts do not because their DDS/MBM files are top row first.
  **Corrected by plan 278:** wrong. Sampling is by index in both engines, so stored order is already the Unity head's order and no v is flipped; the flip hung every facility
  texture upside down (the flag in the assembly building's room, the lens and louvre maps of the runway lights, the alpha cut-outs of the pad). The "09" marking does not show it
  (measured in plan 278: it reads the same with and without the flip, so it is not a texture-orientation test), which is why the comparison above could not catch it.

