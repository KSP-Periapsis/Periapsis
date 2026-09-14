# 037-ksc-facility-navigation — Task

Read `docs/plans/037-ksc-facility-navigation.md` and `docs/plans/022-scene-flow-and-interaction.md`
for full architectural context before touching anything. Implement every block below. Follow existing
conventions strictly. **No code in this doc is prescriptive — read the actual files.** Stop before
committing.

## Context to read first

- `unity/Assets/Periapsis/Scripts/SpaceCenter/InteractiveMarker.cs` — marker to rework (hover scale,
  collider, label).
- `unity/Assets/Periapsis/Scripts/SpaceCenter/SpaceCenterController.cs` — the 2-entry roster +
  action handlers to expand.
- `unity/Assets/Periapsis/Scripts/SpaceCenter/SpaceCenterUI.cs` — hub text; add the notice mechanism.
- `unity/Assets/Periapsis/Scripts/SolarSystemCamera.cs` — `ToggleMapView` (private) to extract from.
- `unity/Assets/Periapsis/Scripts/DemoFreePlayHost.cs` — `ResumeFlightFromHub` / `ExitHubCamera`
  sequence the tracking-station entry reuses; also contains one of the two `AddComponent<LaunchPad>()`
  fallback sites to remove.
- `unity/Assets/Periapsis/Scripts/LaunchPad.cs` — the plan-011 placeholder deck to delete outright
  ("we require a KSP path, we need no fallbacks").
- `unity/Assets/Periapsis/Editor/SceneBuilder.cs` — the other `AddComponent<LaunchPad>()` site to
  remove; also the generator that must be re-run so committed scenes stop referencing the deleted
  script.
- `unity/Assets/Periapsis/Scripts/HubCameraOrbit.cs` — the hub camera; its look-at target and
  `lookAtHeight` are what the flag-pole focus retargets.
- `unity/Assets/Periapsis/Shaders/DebugMarker.shader` and `GroundSplat.shader` — house shader style
  (SubShader/Pass layout, property naming) to mirror in the new outline shader.
- `docs/plans/036d-space-center-site-build.md` — where the facility roster and marker wiring came from.
- `unity/Assets/Periapsis/Scripts/SpaceCenter/FacilityDataLoader.cs` — extraction seam + the new template store (Block 8).
- `unity/Assets/Periapsis/Scripts/LoadingSceneManager.cs` — the parts phases the facility prewarm mirrors; the new Facilities phase.
- `unity/Assets/Periapsis/Scripts/SpaceCenter/FacilityTextureLoader.cs` — worker preheat / main-thread apply, reused by the prewarm phase.

## Blocks

### Block 0 — Delete the placeholder launch-pad deck

Delete `unity/Assets/Periapsis/Scripts/LaunchPad.cs` and `LaunchPad.cs.meta`. Remove both
`AddComponent<LaunchPad>()` sites: `SceneBuilder.cs` line 152 and the `DemoFreePlayHost` "Added
LaunchPad" block (lines 529-533). Reword the orphaned `LaunchPad` reference in `SolarSystemCamera.cs`
(the comment at line 538) to describe the inline pad computation instead of the deleted class. Verify
with grep that no other C# file references `LaunchPad` / `ScreenFraction` / `DeckMetres` /
`MaxExaggeration` / `ThicknessMetres` in a `LaunchPad`-qualified way.

**Do not touch any `.unity` file.** The committed `WorldScene.unity` / `FreePlay.unity` still serialize
the deleted component (GUID `5cc3cf5c3449f5241ae9c11171c2ce1c`); the user regenerates those scenes via
`Periapsis/Build Scenes` after this branch lands.

### Block 1 — `unity/Assets/Periapsis/Shaders/BuildingOutline.shader` (New)

Shader name `Periapsis/BuildingOutline`. Properties: `_OutlineColor` (colour) and `_OutlineWidth`
(world-space metres). Single pass matching house style:

- `Cull Front`, `ZWrite Off`, `ZTest LEqual`, queue `Overlay` (this is a depth-tested highlight shader,
  deliberately **not** `ZTest Always` — see plan §1).
- Vertex: transform vertex into world space, push along the world-space normal by `_OutlineWidth`
  (normalize first; handle zero-length normals).
- Fragment: return `_OutlineColor`.

### Block 2 — `InteractiveMarker.cs` (Modify)

Replace the hover visual and collider regime; keep sounds, label, click event, and the
SpaceCenter-mode-only interactivity gate.

- **Remove hover scale.** Drop the `hoverScale` scale application (and its field) from
  `BeginHover`/`ClearHover`. The building must not change size on hover.
- **Outline highlight.** Add serialized `outlineColour` and `outlineWidthMeters`. On hover enter,
  for every `Renderer` under this transform create lazily (once, then reused) a child "ghost"
  GameObject — a `MeshFilter` sharing the renderer's `sharedMesh` plus a `MeshRenderer` whose only
  material slot is the shared `BuildingOutline` material (a single runtime instance, per-marker is
  fine) — and `enabled = true`; on hover clear, `enabled = false`. One outline material on a fresh
  `MeshRenderer` maps to **every** submesh (Unity's last-material-fallback rule), so the whole
  silhouette inflates. The earlier material-append approach (extra last slot of `materials` array)
  re-rendered only the LAST submesh and lit just patches of the multi-submesh facility meshes
  (largest: 27 submeshes) — superseded in-editor after verification. Toggling happens only on hover
  transitions. Remove the old emission toggle path (it is superseded by the outline).
  **Adaptive width.** `outlineWidthMeters` alone reads fine on compact buildings but is sub-pixel
  on the site's big flat ones — the runway is 190 × 2,745 m with essentially zero vertical
  thickness (`docs/20` §10), so a 1 m rim vanishes at hub distance. On each hover transition the
  width is recomputed as `max(outlineWidthMeters, worldDiagonal × outlineWidthRatio)` (default
  ratio 0.04), using the live world-space bounds union (they track the site root's per-frame
  scale fit); the metre field stays the floor so small buildings are unchanged.
- **Composed collider.** At start, if any child `Renderer` exists, compute the union of `Renderer.bounds`
  in world space, transform the 8 corners into this transform's local space, and place a single
  `BoxCollider` on this root sized/positioned to that AABB. Remove the old per-child-renderer
  `Collider`/`BoxCollider` logic. Keep the fallback cube (and `size`) only for the no-renderer case.
- **Label anchor.** Use the composed AABB's top (plus a small margin) for the label's vertical offset
  instead of `size.y * 0.5f + 3f`; keep the existing billboarding and SimHost parenting.

### Block 3 — `SpaceCenterUI.cs` (Modify)

Add `ShowNotice(string text)`: writes into the existing hub message slot (reuse `_messageGo`/`_messageText`
and its construction), amber colour, auto-clears after a few seconds (e.g. coroutine), and is
overwritten by any newer notice. Repeat calls reset the timer. `ShowNoCraftMessage`/`HideNoCraftMessage`
behaviour is unchanged.

### Block 4 — `SolarSystemCamera.cs` (Modify)

Extract the *entering-map-view* side of the private `ToggleMapView` (set map flag, save orbit values,
stop any in-flight lerp, start the map lerp to map framing) into a small internal method that the
tracking station can call. `ToggleMapView` keeps its toggle semantics and its `!HubMode` gate; the
extracted path and `ToggleMapView`'s entering branch must yield identical framing.

### Block 5 — `DemoFreePlayHost.cs` (Modify)

Add `EnterTrackingStation()`:

- No-op (and let the caller know there is nothing to track) when the session is null or has no vessels.
- Otherwise run the same sequence as `ResumeFlightFromHub` (Flight mode, unfreeze, `ExitHubCamera`,
  focus the primary vessel) and then enter map view via Block 4's method.
- Leave `ResumeFlightFromHub`, `ReturnToHubKeepingFlight`, `ReturnToHubKeepingFlight`-adjacent
  behaviour, and all other hub/flight paths untouched.

### Block 6 — `SpaceCenterController.cs` (Modify)

Expand the marker roster from the two-entry table to all main facilities and wire the actions:

- Roster: `VehicleAssemblyBuilding` → editor; `SpaceplaneHangar` → editor; `LaunchPad` → existing pad
  action; `TrackingStation` → tracking-station action; `MissionControl`, `ResearchAndDevelopment`,
  `Administration`, `AstronautComplex`, `Runway` → stub-notice action. `FlagPole`, `Crawlerway`, and
  the connector pieces get **no** marker.
- Tracking-station handler: hide the no-craft message, then call the host's `EnterTrackingStation()`;
  if nothing to track, `ShowNotice` ("No vessels in flight..." in your own words; no trademarks).
- Stub handler: `ShowNotice` naming the facility (e.g. display name) as not implemented yet.
- Keep the existing per-marker construction (tint, display-name label, `BindLabelRoot`,
  SpaceCenter-mode interactivity) working for all new markers.

### Block 7 — `HubCameraOrbit.cs` + `SpaceCenterController.cs` (Modify)

Flag-pole camera focus:

- `HubCameraOrbit`: extend `Initialize` with an optional look-at height (existing
  `DemoFreePlayHost` call sites unchanged) so a retarget can look at a low landmark instead of 10 m
  above it. Retarget must reuse the same `_target.position`/`up`/`rotation` surface frame — the new
  target's world frame is used directly, exactly as the anchor's is today.
- `SpaceCenterController`: serialized `focusCameraOnFlagPole` (default on) and a serialized
  flag-pole look height. When `BuildFacilityNode` builds the `FlagPole` structure and the toggle is
  on, retarget the anchor's `HubCameraOrbit` (resolve via `_host.KscTransform`) to the pole with the
  serialized look height. If `FlagPole` is absent or failed to extract, do nothing — the camera
  stays on the pad.
- Structures persist across hub round trips, so the retarget fires on first build only; a
  revisit to the hub must not need to re-apply it.

### Block 8 — Facility prewarm during the LoadingScene (fold-in, decided with user)

Fold the KSC pop-in fix into this branch: pre-build the site's structures as **inert templates**
during the LoadingScene so Space Center entry attaches them instead of extracting them
progressively. This is the prewarm half of `docs/plans/036d-space-center-site-build.md`'s
"Progressive build" section — that section's whole point is that progressive building is the
*no-prewarm* fallback — and it mirrors the parts pipeline (`RunPartWarmingPhase` /
`RunPartConstructionPhase`). Plan 030's rule governs: **loading is the only place slow work
happens; loading time is allowed to grow.**

- **`FacilityDataLoader.cs`** — add `StructureTemplate` (inert GO `Root`, `Tint`, connector-only
  `PieceName` + own-placement) and a template store keyed by prefab pathId:
  `StoreStructureTemplate` / `HasStructureTemplate` / `TakeStructureTemplate` (take = remove,
  single-use). `ParsedTierPrefab` gains `PrefabPathId`, populated by `ExtractTierPrefab`.
- **`LoadingSceneManager.cs`** — new "Facilities" phase between part construction and previews
  (`RunFacilityPrewarmPhase`, main-thread under an 8 ms/frame budget): ① extract the whole roster
  in `PadFirstOrder` order (tier **3** only — the serialized default `SpaceCenterController`
  bakes; connectors for every piece), ② `FacilityTextureLoader` worker preheat → main-thread apply,
  ③ build inert GO trees via `FacilityModelBuilder.BuildHierarchy` (MeshCollider cooking included),
  and keep them inactive under a `DontDestroyOnLoad` "KSC_FacilityTemplates" holder. Phase weights
  rebalanced (Constructing 0.35→0.30, Facilities 0.10, Previews 0.30→0.25).
- **`SpaceCenterController.cs`** — `TryBuildFromTemplate` fast path at the top of
  `BuildStructuresCoroutine`: peek the whole node first (facility's chosen tier ref, or every
  connector piece); on a hit, `TakeStructureTemplate` + reparent under `_siteRoot` + set the site
  transform + `SetActive(true)` + `WireFacilityMarkers` + occlusion toggle; on a miss, fall through
  to the **unchanged** cold extract path. Extracted `ChosenTierRef`, public `PadFirstOrder`, public
  `StructureTint(index, connector)` shared with the loader so prewarmed and progressive sites tint
  identically; marker wiring extracted into `WireFacilityMarkers` used by both paths.
- **Fallback contract.** Tier ≠ 3, a missed prefab, or a session that never ran the LoadingScene
  (in-Editor direct launch) all keep the progressive build — nothing in the cold path changes.

## Acceptance criteria

- [ ] `LaunchPad.cs` and its `.meta` are deleted; no C# reference to `LaunchPad` remains (grep clean).
- [ ] Hub entry (boot and return-to-hub) shows no grey box at the pad before the site appears.
- [ ] The user regenerated scenes (`Periapsis/Build Scenes`); no missing-script reference to
      `LaunchPad` remains in WorldScene/FreePlay.
- [ ] Hovering any marked facility shows the cyan outline; the building's geometry/scale never changes.
- [ ] Hovering away hides the outline entirely (ghosts disabled; no leftover outline material slot).
- [ ] Clicking anywhere on a building hits the building (collider spans the composed bounds) — the
      LaunchPad's tank sub-mesh is no longer the hit target.
- [ ] The hub camera settles centred on the flag pole (whole complex in frame) on boot and on
      return-to-hub; the pad is not dead-centre.
- [ ] If `FlagPole` is unavailable, hub entry still works and the camera stays on the pad.
- [ ] VAB and LaunchPad clicks behave exactly as before 037.
- [ ] SpaceplaneHangar opens `VesselEditor`.
- [ ] Tracking Station with ≥ 1 vessel enters Flight map view with framing matching `M`.
- [ ] Tracking Station with no vessels shows the notice and stays in the hub.
- [ ] The five stub buildings show the "not implemented" notice and nothing else happens.
- [ ] FlagPole / Crawlerway / connectors are not clickable and show no marker.
- [ ] `M` from flight still toggles map view (framing identical to tracking-station entry).
- [ ] Flight ↔ hub round trips still work after the tracking-station entry.
- [ ] On a session that ran the LoadingScene (boot path), first hub entry shows **no progressive
      fill-in** — the whole site attaches within the first frame(s) and the console logs "Facility
      prewarm complete: N/M templates". Direct-launch sessions (no LoadingScene) still build
      progressively, unchanged.
- [ ] No `sim/`/`data/` files changed (nothing to rebind, no `dotnet test`, no `sync-plugins.ps1`).

## Implementation notes

- Unity scripts are **C# 9** — no file-scoped namespaces, no `global using`, no `with` on structs.
- No trademarks in anything you author — UI strings are prose and must avoid the original game's
  names; display-name labels come from corpus data and are quoted at the call site, never authored.
- Do not hand-edit any `.unity` file. `SceneBuilder.cs` is touched only in Block 0 (remove the
  `AddComponent<LaunchPad>()` line); everything else about it is unchanged — markers are runtime-built.
- Keep float comparisons epsilon-safe (`Mathf.Abs(...) < eps`) per repo rule.
- When adding fields that exist on a committed scene, remember regenerating scenes is out of scope and
  may be needed later — but `InteractiveMarker` state is runtime-set in `SpaceCenterController`, so
  field changes here do **not** require a scene rebuild.
- Verify in the Editor yourself is **not** possible from automation here — the user will run the
  verification table from the plan. Make sure nothing in Blocks 1–6 needs me to launch Unity.
- The Facilities phase's 0.10 bar weight is provisional until its loading-time duration is measured
  (same caveat as Previews). The prewarm is main-thread-only because `FacilityDataLoader` holds a
  single shared `SerializedFile` handle — do not "parallelise" it by sharing that handle across
  workers. Textures are the parallel part, and they match the hub path.

## Stop

Do not commit. Report which acceptance criteria you could confirm and which need the user's in-Editor
pass (per the plan's verification table).