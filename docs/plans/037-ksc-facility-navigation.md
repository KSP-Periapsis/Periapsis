# 037-ksc-facility-navigation.md — KSC Facility Navigation & Hover Outline

**Part of:** `docs/plans/022-scene-flow-and-interaction.md` (read it first — hub architecture lives there)
**Replaces:** the two-marker hub wiring delivered by `022c` and the marker visuals shipped in `036d`
**Created:** 2026-09-14

## Goal

The space-centre hub becomes a complete navigation surface. Every main facility building is
clickable and goes somewhere (a scene, the map view, or a "not implemented yet" notice); hovering a
building shows a cyan silhouette outline instead of scaling the building geometry; and clicking the
tracking station opens the map view, exactly as `M` does in flight. The hub camera's default framing
centres the space centre's flag pole instead of the launch pad. And the plan-011 placeholder launch-pad
deck is deleted outright — the game now always operates against a configured reference install, so no
procedural stand-in for the pad is needed.

## Problem

Three gaps remain in the hub built by `036d`, plus one leftover from `011`:

0. **The plan-011 placeholder launch-pad deck renders before the real site does.** `LaunchPad.cs`
   (`DemoFreePlayHost` line 529 / `SceneBuilder` line 152) draws a 40×40×30 m grey cube at the session
   pad and only hides it once `SpaceCenterController.HasVisibleSite` is true. On a cold hub entry the
   site builds progressively, so for those first frames a box sits at the pad and then pops away when
   `LaunchPad.LateUpdate` (`HasVisibleSite`) hides it. The user's requirement is unambiguous: the game
   requires a configured reference-install path and takes **no fallbacks** — the deck is a leftover from
   before the data-driven site existed and must be deleted, not hidden.
1. **Only two of the eleven roster nodes are interactive.** `SpaceCenterController` keyed on
   `MarkerIdByFacilityName` (`VehicleAssemblyBuilding`, `LaunchPad`) runs exactly two marker clicks
   (`OnAssemblyClicked`, `OnPadClicked`). Every other main facility — `TrackingStation`,
   `SpaceplaneHangar`, `MissionControl`, `ResearchAndDevelopment`, `Administration`,
   `AstronautComplex`, `Runway` — is built and textured but inert: hovering and clicking do nothing,
   despite the hub hint saying "Click a building to enter it". There is no way to reach the map view
   from the hub, because the `M` binding is gated on `!HubMode` (`SolarSystemCamera` line 332) and
   hub entry forces `_mapView = false` (`ApplyHubOrigin`).
2. **Marker hover scales a building sub-mesh.** `InteractiveMarker.EnsureVisual` grabs the *first*
   `GetComponentInChildren<Renderer>()` and treats it as the marker "visual"; `BeginHover` multiplies
   that single child transform's scale by 1.12× and raises its emission. On a whole facility this
   reads as the building expanding (one big mesh inflates). The user explicitly does not want any
   scale change on hover — only a highlight outline. The click collider has the same defect: a
   `BoxCollider` is added to that same arbitrary first sub-mesh, so the clickable region is one small
   box somewhere on the building, not the building itself. On the launch pad this binds the hover and
   click target to a small tank section of the pad's prefab instead of the whole pad.
3. **The hub camera frames the launch pad, not the complex's landmark.** `HubCameraOrbit` looks at the
   KSC anchor, and the anchor is deliberately placed on the pad
   (`DemoFreePlayHost.PlaceKscAnchor` → `PadBodyFixedPosition`); its look-at is
   `anchor.position + up × lookAtHeight`. The site is anchored to the pad so the resting hub view is
   dead-centre on the pad. The obvious centrepiece of the complex is the flag pole (at
   `(−556.5, 21.4, 24.8)` in the space-centre frame, docs/17 §5.3), which is where the camera should
   settle.

## Solution

### 0. Delete the plan-011 placeholder launch-pad deck

`LaunchPad.cs` is a 141-line leftover: one pragmatic cube under `DemoFreePlayHost` that pretends to be
the pad until the real site exists. It was added defensively in two places, both of which go away with
it:

- `SceneBuilder.cs` line 152: `simHostGo.AddComponent<LaunchPad>()` — remove the line.
- `DemoFreePlayHost.cs` lines 529-533: the "Added LaunchPad" belt-and-braces — remove the whole block.

Delete `unity/Assets/Periapsis/Scripts/LaunchPad.cs` and its `.meta`. Nothing else references the class
or its constants (`VesselDisplay` carries its own `DisplayScaleUniform`; `BodyRenderer` its own
`TaperedScreenFraction`). The `SolarSystemCamera` comment at line 538 saying the hub origin is "computed
exactly as LaunchPad computes" becomes an orphaned reference — reword it to describe the inline pad
computation instead of the deleted class.

*Scene consequence:* both `WorldScene.unity` and `FreePlay.unity` serialize the component by GUID
(`5cc3cf5c3449f5241ae9c11171c2ce1c`). Deleting the script without regenerating the scenes leaves a
stale script reference. The scenes are generated exclusively by `Periapsis/Build Scenes`, so the user
runs that once after this change (never hand-edit the `.unity` files) — the deck also stops being added
to any freshly generated scene because `SceneBuilder` no longer adds the component.

### 1. Hover highlight = silhouette outline, never scale

Replace `InteractiveMarker`'s hover scale/emission with a rim outline applied to **every** renderer
under the marker root.

- New shader `Periapsis/BuildingOutline`: a single pass that draws only the inflated back-face shell
  in a solid colour — `Cull Front`, `ZWrite Off`, `ZTest LEqual`, vertex positions extruded along the
  *world-space* normal by a serialized width in metres. `ZTest LEqual` (not always-on-top) is what
  makes the rim effect work: the inflated shell inside the object's own silhouette fails the depth
  test against the object's front faces and is hidden, while the shell that peeks out at the
  silhouette passes and renders the outline. World-space extrusion is deliberate: site children carry
  non-unit, per-node scales (`FlagPole` 0.15, `monolith00` 8), so object-space width would be
  distorted; computing the shell in `unity_ObjectToWorld` space keeps one serialized metre-wide width
  uniform across the whole site regardless of parent scale.
- This does **not** violate the repo rule against a second always-on-top shader (`DebugMarker` is
  `ZWrite Off` *and* `ZTest Always`; this shader is depth-tested, which is load-bearing to its look,
  and it is a highlight, not a marker).
- Hover apply/clear: on enter, append the outline material as an extra slot in each renderer's
  `materials` array (cached base arrays); on clear, restore. Applied only on hover transitions, never
  per-frame. One facility is hovered at a time.

*Alternatives rejected:* pure emission tint (user asked for an outline); replacing base materials on
hover (would lose the 036e Standard/GroundSplat surfaces); a line-box around the bounds (not a
per-silhouette outline).

### 2. One click collider over the composed building bounds

Compose the facility AABB from all child `Renderer.bounds`, transform the eight world corners into
the marker-root's local space, and put a single `BoxCollider` on the marker root sized/positioned to
that AABB. Delete the per-child-renderer collider hack. The label's vertical offset currently uses
`size.y * 0.5f + 3f`; switch it to sit above the composed AABB's top instead. `size` remains only as
the fallback cube path for markers that find no renderer (unchanged behaviour otherwise).

### 3. Facility → action roster expands

Replace the two-entry marker table with a full roster mapping in `SpaceCenterController`:

| Facility node | Action |
|---|---|
| `VehicleAssemblyBuilding` | Load `VesselEditor` (existing) |
| `SpaceplaneHangar` | Load `VesselEditor` — same scene; plane-mode toggle is explicitly future work |
| `LaunchPad` | Resume flight, or craft picker (existing) |
| `TrackingStation` | Enter tracking/map view (below) |
| `MissionControl`, `ResearchAndDevelopment`, `Administration`, `AstronautComplex`, `Runway` | Show a "not implemented yet" notice |
| `FlagPole`, `Crawlerway`, the 8 connectors | No marker — decoration, not a destination |

Markers keep the existing construction path (`marker.BindLabelRoot`, tint colour, display-name
label from `FacilityDataLoader.DisplayNameFor`). The roster rework is a node-name → (marker id,
action role) table; the action switch lives in the controller, not the marker.

### 4. Generic transient notice in `SpaceCenterUI`

Add `ShowNotice(string)` for both the "not implemented" buildings and "nothing to track": amber text
in the existing hub message slot, auto-cleared after a few seconds, overwritten by any newer notice.
The existing pad no-craft message path is untouched.

### 5. Tracking station opens the map view

New `DemoFreePlayHost.EnterTrackingStation()`:

- Guards like `ResumeFlightFromHub` (requires a session with ≥ 1 vessel). With no vessels it returns
  false / leaves the hub untouched and the controller shows the "nothing to track" notice — the same
  honest early-out `M` already has when there is no craft focus.
- Runs the resume-flight sequence (Flight mode, unfreeze, `ExitHubCamera`, focus primary vessel) and
  then enters map view instead of the close-up.
- To share one code path with `M`, extract the *entering-map-view* side of `SolarSystemCamera`'s
  private `ToggleMapView` (set map flag, save orbit state, start the animated lerp to map framing)
  into a reusable entry point; `M`'s toggle and its `!HubMode` gate stay untouched. `ToggleMapView`
  and the new entry must produce identical framing, so a tracking-station click then the `M` key
  behaves exactly like `M` twice in flight.
- After entry the flight `M` binding toggles back to close-up as usual, and the existing return-to-hub
  paths are unchanged.

### 6. Hub camera settles on the flag pole

Retarget the hub orbit camera's look-at from the pad anchor to the built `FlagPole` structure once it
exists.

- `SpaceCenterController` already builds a `FlagPole` facility GameObject (`_structureGo["FlagPole"]`)
  as part of the roster; its transform is exactly the rendered pole's position. When
  `BuildFacilityNode` builds it and a new serialized `focusCameraOnFlagPole` toggle (default on) is
  set, the controller re-targets the anchor's `HubCameraOrbit` to the pole.
- `HubCameraOrbit` gains a retarget path (its `Initialize` extended with an optional look-at height
  so existing `DemoFreePlayHost` call sites need no change): retargeting hands it the pole transform
  and a serialized pole look height (a few metres, so the camera looks at the pole, not 10 m above
  it; `lookAtHeight`'s 10 m default stays correct for the pad and for flight-time site views).
- The camera re-centres only on the *first* build (structures persist across hub round trips, so no
  re-apply on return-to-hub), and if `FlagPole` is absent from the catalogue or fails to extract it
  stays on the pad — a safe fallback, never a crash.
- `HubCameraOrbit` uses the target's world `up`/`rotation`, so the pole-as-target keeps the correct
  surface frame automatically (no new orientation logic).

*Framing note:* default distance stays `DefaultDistance` (100 m), so the resting view is the whole
complex centred on the pole — an establishing shot. Distance/pitch/yaw remain in-Editor tunables.

## File Changes Summary

| File | Change | Rationale |
|------|--------|-----------|
| `unity/Assets/Periapsis/Scripts/LaunchPad.cs` | Delete (and its `.meta`) | Plan-011 placeholder deck; superseded by the data-driven site. "No fallbacks" requirement |
| `unity/Assets/Periapsis/Editor/SceneBuilder.cs` | Modify | Stop `AddComponent<LaunchPad>()` |
| `unity/Assets/Periapsis/Scripts/DemoFreePlayHost.cs` | Modify | Stop the "Added LaunchPad" fallback; add `EnterTrackingStation()` orchestration |
| `unity/Assets/Periapsis/Shaders/BuildingOutline.shader` | New | Rim outline highlight (`Periapsis/BuildingOutline`) for hover |
| `unity/Assets/Periapsis/Scripts/SpaceCenter/InteractiveMarker.cs` | Modify | Hover → outline apply/remove instead of scale/emission; composed-bounds collider + label anchor |
| `unity/Assets/Periapsis/Scripts/SpaceCenter/SpaceCenterController.cs` | Modify | Full facility → action roster; TrackingStation / SPH / stub-notice handlers; flag-pole camera focus |
| `unity/Assets/Periapsis/Scripts/SpaceCenter/SpaceCenterUI.cs` | Modify | Generic transient notice for unavailable destinations |
| `unity/Assets/Periapsis/Scripts/SolarSystemCamera.cs` | Modify | Extract reusable map-view entry shared by `M` and the tracking station; reword the orphaned `LaunchPad` comment |
| `unity/Assets/Periapsis/Scripts/HubCameraOrbit.cs` | Modify | Retarget-able orbit target (optional look-at height) for the flag-pole focus |

No `sim/` or `data/` change — this plan is Unity-only. Markers and the controller state are
runtime-built (`SpaceCenterController.AddComponent`, not scene-serialized fields). **One scene
regeneration is required:** deleting `LaunchPad.cs` leaves a stale serialize reference in the two
committed world scenes, so the user runs `Periapsis/Build Scenes` once after this branch lands —
`SceneBuilder` no longer adds the component, so the regenerated scenes come out clean.

## Implementation Order

0. Delete `LaunchPad.cs` + `.meta`; remove both `AddComponent<LaunchPad>()` sites; reword the
   `SolarSystemCamera` comment; note the scene rebuild for the user.
1. `BuildingOutline.shader` standalone (can be inspected in any scene with a test cube before wiring).
2. `InteractiveMarker` hover rework + composed collider + label anchor.
3. `SpaceCenterUI.ShowNotice`.
4. `SolarSystemCamera` map-view entry extraction; `DemoFreePlayHost.EnterTrackingStation()`.
5. `SpaceCenterController` roster + handlers.
6. `HubCameraOrbit` retarget path + flag-pole focus application.
7. In-Editor verification; tune outline width/colour and flag-pole framing.

## Verification

In-Editor (no automated equivalent exists for Unity visuals — the user verifies):

| Step | Expected |
|------|----------|
| Boot / enter the hub cold | No grey box at the pad before the site pops in — the site appears on its own |
| Rebuild scenes (`Periapsis/Build Scenes`) after the branch | No missing-script reference to `LaunchPad` in WorldScene/FreePlay |
| Hover any facility | Cyan outline hugs the building silhouette; the building does **not** scale or glow; leaving restores exactly |
| Hover the LaunchPad | The whole pad (not just a tank sub-mesh) outlines and is clickable anywhere on its bounds |
| Enter the hub (boot or return-to-hub) | Camera settles centred on the flag pole, whole complex in frame |
| Orbit/zoom while centred on the pole | Rotates about the pole; surface frame stays correct |
| Click LaunchPad | Flight resume or craft picker — unchanged |
| Click VAB | `VesselEditor` loads — unchanged |
| Click SpaceplaneHangar | `VesselEditor` loads |
| Click Tracking Station with ≥ 1 vessel in the world | Enters Flight in map view — animated zoom-out to map framing, HUD present, `M` toggles back to close-up |
| Click Tracking Station with no vessels | "Nothing to track" notice; stays in hub |
| Click Mission Control / R&D / Administration / Astronaut Complex / Runway | "not implemented yet" notice |
| FlagPole / Crawlerway / connector grounds | No marker, not clickable |
| New marker labels | Billboard, readable, positioned above each building's real top |
| Flight → hub (Return to hub, vessel kept) then Tracking Station | Map view opens on the retained vessel |
| `M` from flight | Framing identical to the tracking-station entry |

**Performance** (measure `Time.smoothDeltaTime` per `CLAUDE.md`): no visible frame hit while hovered;
outline materials exist only during hover and toggle only on transition.

**Unit tests:** none — no `sim/`/`data/` code touched, so `dotnet test` and `sync-plugins.ps1` are
both out of scope. Compile-check the Unity scripts with the external csproj harness if desired.

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---------|--------|-----------|
| Stale `LaunchPad` script reference in committed scenes after deletion | Medium | User runs `Periapsis/Build Scenes` once; missing component is cosmetic and non-crashing until then |
| Outline seams where separate building meshes meet (each is its own extruded shell) | Medium | Small serialized width; accept the cosmetic artifact; tune in Editor |
| Outline width vs the site's non-uniform per-node scales | Medium | Extrude in object→world space — one metre-wide serialized width holds everywhere |
| Tracking station needs vessels | Low | No-vessel → notice + stay in hub, mirroring `M`'s no-focus early-out |
| `FlagPole` missing/fails extraction → camera fallback | Low | No retarget if the structure is absent — camera stays on the pad |
| Flag-pole look height wrong for the pole's real size (scale 0.15) | Low | Serialized height + distance/pitch remain in-Editor tunables |
| Material-array churn on hover | Low | Only on enter/exit; cache base arrays |
| New markers change click behaviour for previously-inert buildings | Low | Straightforward roster expansion; no existing action changes |
| `M` regression from map-view extraction | Low | Extraction is a no-op refactor; verify framing is byte-identical |

## Future Enhancements

1. Plane-mode toggle so `SpaceplaneHangar` → `VesselEditor` differs from the VAB.
2. Real career content behind Mission Control / R&D / Administration / Astronaut Complex.
3. Runway launch (End09/End27 markers, `docs/36` umbrella future-enhancement list) — then the Runway
   notice becomes a real destination.
4. Animated facility geometry (31 Animators, 8 Animations) — outline apply/clear must survive those.