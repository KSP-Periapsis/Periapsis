# 031-start-menu-and-save-load-task.md — Implementation task

Read `docs/plans/031-start-menu-and-save-load.md` for full architectural context. Read
`AGENTS.md` before writing a line — three of its hard rules bite directly on this task and are
restated under "Conventions" below.

**Blocks 1–4 are one deliverable; blocks 5–7 are a second.** Do 1–4, stop, let the user verify the
menu in the Editor, then do 5–7. Do not commit anything. Do not merge.

## Source files to read first

Entry flow and handoff:
- `unity/Assets/Periapsis/Scripts/LoadingSceneManager.cs` — `Start()` at :57 (the PathPicker branch),
  and the terminal handoff at :452
- `unity/Assets/Periapsis/Scripts/EditorLaunchHandoff.cs` — the whole file, it is short
- `unity/Assets/Periapsis/Scripts/WorldState.cs` — `WorldMode`, `CurrentMode`, `SelectedCraftPath`
- `unity/Assets/Periapsis/Scripts/PathPickerUI.cs` — **both** its exits: `LoadNextScene()` (:246,
  serialised `nextSceneName`) and `OnDemoOnly()` (:226, which jumps straight to `WorldScene` and
  skips the loader). Also its `CreateButton` / `CreateText` / canvas-setup helpers, which are the UI
  idiom to copy
- `unity/Assets/Periapsis/Editor/SceneBuilder.cs` — all five existing `Build*Scene()` methods,
  `UpdateBuildSettings()`, `EnsureEventSystem()`, and the `EditorStartScene` class at the bottom

Backdrop:
- `unity/Assets/Periapsis/Scripts/BodyRenderer.cs` — `BodyTextureNames` (:512), `BodyColors` (:273),
  and `CreateBody` (:636) for how a body sphere and material are assembled. **Read it for the
  pattern; do not call into it.**
- `unity/Assets/Periapsis/Scripts/BodyTextureLoader.cs` — `EnsureCatalog`, `TryLoad`, `TryLoadFirst`
- `unity/Assets/Periapsis/Scripts/StarfieldSkybox.cs`
- `unity/Assets/Periapsis/Scripts/ContentRootService.cs` — `Instance`, `EnsureInitialized()`, `Roots`

Save/load:
- `sim/Save/FlightSave.cs`, `sim/Save/FlightVesselSnapshot.cs`
- `sim/World/World.cs` — `FromFlightSave` (:202, note `Inventory: null` at :231),
  `ToFlightStateTree` / `ToFlightSaveText` (:264)
- `tools/Headless/Program.cs` — the save/load call sites at :1387 and :2379, as usage precedent
- `unity/Assets/Periapsis/Scripts/VesselEditor/EditorSaveLoadUI.cs` — `SaveDraft` (:312),
  `RefreshFileList` (:353), `AddFileButton` (:396). This is the convention for a
  save-under-a-name / list-and-pick UI; follow it rather than inventing one.
- `unity/Assets/Periapsis/Scripts/SettingsUI.cs` — `Toggle()`, `BuildUI()`, `RefreshFromSettings()`

## Block 1 — `GameSaveService`

**File:** `unity/Assets/Periapsis/Scripts/GameSaveService.cs` (new), plus
`sim/Save/GameSave.cs` (new) for the format-version constant and the metadata model.

Responsibility: own the on-disk shape of a save slot and nothing else. No UI, no scene loading.

- Root is `Application.persistentDataPath/Saves/`. Mirror how `EditorSaveLoadUI` handles `Craft/` —
  create on demand, tolerate absent. **Never** the cache root from `UnityCachePathProvider`.
- One slot per subdirectory, holding `persistent.sfs` (world config text) and `meta.json`.
- `meta.json` carries: display name, format version (int), in-game UT, real write time (UTC, ISO
  8601), vessel count, world mode to re-enter.
- Enumerating slots reads **only** `meta.json` — never parse `persistent.sfs` to build the list.
- Slug the display name for the directory (lowercase, non-alphanumerics to hyphens, collapse runs);
  keep the unslugged name in `meta.json` for display. Handle a collision by suffixing.
- Reading a slot whose `meta.json` version is **greater** than the current constant fails with a
  clear message and does not attempt a parse. A lower known version is a migration point; for now
  there is exactly one version, so leave a documented `switch`/guard, not speculative migration code.
- A slot missing or with a corrupt `meta.json` is reported as unreadable and skipped from listings —
  it must not throw out of enumeration and take the whole menu down.
- `Newtonsoft.Json` is already used by `data/Content/ContentRootSettingsStore.cs`; match that.

## Block 2 — `MenuBackdrop`

**File:** `unity/Assets/Periapsis/Scripts/MenuBackdrop.cs` (new). Also widen `BodyColors` in
`BodyRenderer.cs` from `private static` to `internal static` — that one-word change is the whole
modification to that file.

Responsibility: a decorative rotating globe. No sim, no `World`, no `DemoFreePlayHost`, no quadsphere,
no LOD tiers, no ocean pass.

- `GameObject.CreatePrimitive(PrimitiveType.Sphere)`, positioned so it occupies roughly the right
  third of the frame and bleeds off the right and bottom edges. Serialised, tweakable fields for
  offset, scale, rotation rate and axial tilt — the user will want to nudge the framing, and
  recompiling for that is wasteful. Sensible defaults, not zeros.
- Rotate about its own tilted polar axis in `Update`, framerate-independent (`Time.deltaTime`), slow
  enough to read as a planet — a full revolution on the order of a couple of minutes, not seconds.
- One `Light` of type `Directional` aimed from screen left, so the terminator crosses the visible
  face. Without this the globe is flat and looks broken.
- Texture resolution, in order: call `ContentRootService.Instance.EnsureInitialized()`, then
  `BodyTextureLoader.EnsureCatalog(installRoot)`, then `BodyTextureLoader.TryLoadFirst` with the
  diffuse names from `BodyRenderer.BodyTextureNames[5]`. Normal map likewise, applied only if the
  shader takes one. On the normal path this is a **static-cache hit**: the loader runs first and
  `CollectTextureNames()` (:941) has already decoded exactly this map. Do not add a decode path or a
  coroutine for it — call the loader and use what comes back.
- Shader: `Shader.Find("Periapsis/BodyLOD")` with `Shader.Find("Standard")` as fallback, matching
  `CreateBody`'s pattern. If `BodyLOD` needs bindings the menu has no data for, use `Standard` — a
  correct-looking lit sphere beats a shader-parameter hunt.
- **Fallback:** if no texture resolves, set the material colour from `BodyRenderer.BodyColors[5]` and
  carry on. Rotation and lighting must be identical in this path. Log a warning naming every
  candidate texture name that was tried and the install root that was searched — this is the
  diagnostic that makes an invisible backdrop cheap to explain instead of expensive. This path is
  reached in demo-only mode, which skips the loader; it is not dead code.
- Also add `StarfieldSkybox` to the scene (block 3 wires it) so the globe is not on flat grey.

**Acceptance:** a rotating globe, right of frame, lit from the left, in both the textured (post-loader)
and the demo-only case. The user verifies this in the Editor.

## Block 3 — `StartMenuUI` and the scene

**Files:** `unity/Assets/Periapsis/Scripts/StartMenuUI.cs` (new),
`unity/Assets/Periapsis/Editor/SceneBuilder.cs` (modify).

`StartMenuUI` builds its canvas in code, exactly as `PathPickerUI` does — `Canvas` +
`CanvasScaler` (`ScaleWithScreenSize`, reference resolution `1280×720`) + `GraphicRaycaster`,
TMP text, `Image`-backed buttons. Reuse its helper shape (`CreateButton`, `CreateText`); do not
introduce a prefab.

Layout: menu column anchored **left**, vertically centred or top-aligned, occupying about the left
third and not overlapping the globe. Top to bottom:

- Header: the product name, large, bold.
- Subtitle beneath it, smaller and dimmer: **"Your lowest point. Mathematically speaking."**
- Vertical stack: **Resume**, **New Game**, **Load**, **Settings**, **Exit** — in that order.

Behaviour:

- **Resume** — most recently written slot by `meta.json` write time. `interactable = false` when no
  readable slot exists. Greyed, not hidden.
- **New Game** — a name prompt (a `TMP_InputField` panel, following `EditorSaveLoadUI`'s save-name
  flow), then create the slot and proceed.
- **Load** — a panel listing readable slots newest-first, one row each showing name, in-game time,
  real timestamp and vessel count. Follow `EditorSaveLoadUI.RefreshFileList` / `AddFileButton`.
  `interactable = false` when the list would be empty.
- **Settings** — call `Toggle()` on the scene's `SettingsUI`. Do not build a second settings surface.
- **Exit** — `Application.Quit()`, and inside `#if UNITY_EDITOR` also set
  `EditorApplication.isPlaying = false`, or the button does nothing in the Editor and reads as broken.

`SceneBuilder`: add `BuildStartMenuScene()` following the existing methods' shape — `NewScene`,
`EnsureEventSystem()`, a `ContentRootService` GameObject, then `MenuBackdrop`, `StarfieldSkybox`,
`StartMenuUI` and `SettingsUI`. Call it from `BuildScenes()`. Add `StartMenu.unity` to
`UpdateBuildSettings()` **between `LoadingScene` and `WorldScene`**, matching the runtime order, and
update that method's log line. Leave `PathPicker` as scene 0 — the built app's entry point is
existing behaviour this plan does not change.

Note the warning in `BuildWorldScene`'s navball comment: `AddComponent` serialises the field
initialisers as they are at that moment, and the scene's copy then wins over later source changes.
If a `MenuBackdrop` default needs correcting after the scene exists, set it explicitly in
`SceneBuilder` via `SerializedObject`, as that method already does for the navball.

## Block 4 — Entry-flow rewiring

**Files:** `LoadingSceneManager.cs`, `PathPickerUI.cs`, `EditorLaunchHandoff.cs`, `WorldState.cs`,
`DemoFreePlayHost.cs`.

The flow is **`PathPicker` (first run) → `LoadingScene` → `StartMenu` → `WorldScene`**. The loader
comes first so the backdrop's textures are already in `BodyTextureLoader`'s static cache when the
menu builds — see the plan's Solution section for why. Each scene has exactly one successor, so
there is no routing mode flag and no loop to guard against.

- `LoadingSceneManager`: at :452, **delete** the `EditorLaunchHandoff.RequestSpaceCenter()` call and
  change the scene load from `WorldScene` to `StartMenu`. The loader stops choosing a world mode
  entirely — that is now the menu's job. The no-install-root branch at :76 still goes to
  `PathPicker`, unchanged. Do not otherwise touch the nine-phase pipeline or its weights.
- `PathPickerUI`: `LoadNextScene()` keeps targeting the loader — no change to `nextSceneName` — but
  **drop its `RequestSpaceCenter()` call** (:246), since the menu now produces the intent.
  `OnDemoOnly()` (:226) must go to `StartMenu` instead of straight to `WorldScene`, and likewise stop
  producing an intent. Demo-only is the one path that reaches the menu with nothing decoded, so it is
  how you exercise the backdrop's colour fallback.
- `StartMenuUI` becomes the **sole** producer of a world-entry intent, and loads `WorldScene` itself.
  New Game produces a space-centre intent; Resume and Load produce a resume intent naming the slot.
  None of them re-enter the loader — the pipeline has already run.
- `EditorLaunchHandoff`: add a `Resume`-shaped intent carrying the save slot to load. Extend
  `WorldEntryIntent` and add a `RequestResume(...)`-style producer beside `RequestLaunch` /
  `RequestSpaceCenter`. **Keep `ConsumePendingRequest` and `ConsumePendingCraftPath` working
  unchanged** — `EditorLaunchUI` depends on the existing behaviour.
- `WorldState`: hold the active save slot so an in-game save knows where to write.
- `DemoFreePlayHost.Start()`: on a resume intent, build the `World` via `World.FromFlightSave` from
  the slot's `persistent.sfs` instead of constructing a fresh one. Report
  `World.SkippedUnknownRef` to the log if non-empty rather than dropping vessels silently.

One ordering trap: `StartMenu` is now reached *from* the loader, so `EditorStartScene` at the bottom
of `SceneBuilder.cs` — which pins play mode to `LoadingScene` when `WorldScene` is active — should
treat `StartMenu` the same way `WorldScene` is treated, or pressing Play with the menu scene open
skips the load that warms its textures.

**Stop at the end of block 4.** Report what is done and hand back for Editor verification.

## Block 5 — Sim save fidelity

**Files:** `sim/World/World.cs`, `sim/Save/FlightSave.cs`, `sim/Save/FlightVesselSnapshot.cs`,
`sim/Save/GameSave.cs`.

Extend the `FLIGHTSTATE` tree so a load reconstructs what is currently dropped:

- Per-vessel resource inventory — `FromFlightSave` currently passes `Inventory: null`
  (`sim/World/World.cs:231`). This is the most player-visible loss: fuel state vanishes.
- Attitude, staging index, and flight mode (rails vs physics).
- The part **attachment tree**, as a `.craft`-shaped `PART` node structure, not the flat name list
  `ExtractPartNames` produces today. Without it a loaded vessel has no geometry.

Write via `ConfigWriter` and read via `ConfigParser`, as the existing code does. Bump the format
version constant in `GameSave`. Keep `FlightSave`'s existing tolerance: a vessel with no parseable
`ORBIT` is skipped, not thrown on.

## Block 6 — Round-trip test

**File:** `tests/Periapsis.Sim.Tests/GameSaveRoundTripTests.cs` (new).

Build a world with at least two vessels — one on rails, one in physics, both with non-trivial fuel
quantities, a non-identity attitude and a multi-part assembly. Serialise, deserialise, and assert the
loaded state matches **what was saved**, not what the loader recomputes: universal time, and per
vessel the orbital elements, resource quantities, attitude and part count.

Epsilon comparison only — `AGENTS.md` forbids `==` on doubles. Use ~1e-6 for orbital elements and
~1e-9 for angles, per its guidance.

This test must **fail** against the format as it stands after block 4 and pass after block 5. If it
passes before block 5, it is not asserting what it claims to.

## Block 7 — In-game save

**File:** `SettingsUI.cs`.

Add a "Save Game" affordance writing the active slot from `WorldState`. Guard it the way
`RefreshFromSettings` already guards the in-flight buttons: `SettingsUI` now also lives in
`StartMenu`, where there is no `DemoFreePlayHost` and no active slot, and must not throw there.

## Acceptance criteria

Blocks 1–4:

- [x] `Periapsis/Build Scenes` produces `StartMenu.unity`, registered between `LoadingScene` and
      `WorldScene`, with `PathPicker` still scene 0
- [x] Reached via the loader, `MenuBackdrop` shows a lit, slowly rotating globe on the right,
      textured from the install cache rather than freshly decoded
- [x] In demo-only mode (loader skipped) the same globe appears flat-coloured and still rotating, and
      the log names every texture candidate tried and the root searched
- [x] Header and subtitle render top-left; five buttons beneath, in the specified order
- [x] With no saves: Resume and Load `interactable = false`; the other three work
- [x] New Game prompts for a name, creates a slot, and reaches the space centre **without** a second
      trip through the loader
- [x] Load lists readable slots newest-first with name, in-game time, real timestamp, vessel count
- [x] Settings opens the existing pane over the menu and closes cleanly
- [x] Exit quits a built player and stops play mode in the Editor
- [x] No install root still routes to `PathPicker` first; save-and-continue then goes loader → menu
- [x] Demo-only reaches the menu directly and shows the colour-fallback globe, not a blank right half
- [x] The loader no longer produces a world-entry intent; the menu is the only producer
- [x] Launching a craft from the vessel editor is unaffected
- [x] `SettingsUI` still works in `WorldScene` and `PartsViewer`
- [x] Pressing Play with `StartMenu` open still runs the loader first (see `EditorStartScene`)
- [x] `dotnet test Periapsis.sln` green
- [x] No celestial body name in any identifier, comment, log line or UI string

Blocks 5–7:

- [x] `GameSaveRoundTripTests` fails against the block-4 format and passes after block 5
- [x] Save in flight, quit, relaunch, Resume returns the saved world at the saved UT with fuel,
      attitude, staging and assembly intact
- [x] A `meta.json` with a version above the current constant is refused with a clear message and no
      parse attempt
- [x] `dotnet test Periapsis.sln` green
- [x] `unity/sync-plugins.ps1` run before handing back for Editor verification

## Additional work (beyond original plan scope)

Discovered and fixed during Editor testing and polish:

- **ESC menu: Exit to Main Menu + Exit Game** — `SettingsUI` gained two always-visible exit buttons
  so the player is never trapped in a scene regardless of world mode.
- **ESC menu: Save prompt on exit** — both exit buttons show a "Save & Exit / Don't Save / Cancel"
  confirmation before acting, preventing accidental progress loss.
- **ESC menu: Save Game from Space Centre** — the save button is available whenever a host exists,
  not just in Flight mode, since the world with active vessels persists in both modes.
- **ESC menu: Install path config removed** — the browse/validate/save/clear/cache controls were
  removed from `SettingsUI`. They belong in a separate settings panel, not in a pause menu.
- **Pause menu compact** — panel shrunk from 600×560 to 320×auto (ContentSizeFitter), title changed
  from "Settings - Reference Install" to "Menu", padding and spacing reduced.
- **Load panel ScrollRect fix** — the ScrollRect was missing a `viewport` reference and the ScrollView
  had no `LayoutElement`, so the content was laid out at 1.3×1.3 pixels and invisible behind the
  RectMask2D. Added a proper Viewport child with RectMask2D, LayoutElement on ScrollView
  (flexibleWidth=1, preferredHeight=220), and `Canvas.ForceUpdateCanvases()` after populating.
- **Load panel: scroll speed** — `scrollSensitivity` increased from 5 to 20.
- **Load panel: scrollbar visibility** — widened from 10px to 12px with proper offsets, brighter
  background colour (0.25 alpha 0.9).
- **Load panel: delete button** — each save entry has a red X button on the right that deletes the
  slot directory and refreshes the list immediately.
- **New Game: overwrite confirmation** — if a save with the same name already exists, a compact
  "Overwrite / Cancel" panel appears instead of silently creating a duplicate.
- **Save path moved** — `GameSaveService.SavesRoot` changed from `Application.persistentDataPath`
  (which resolved to `AppData\LocalLow\DefaultCompany\unity\Saves\`) to
  `%LOCALAPPDATA%\Periapsis\Saves\`, matching the cache root convention from `UnityCachePathProvider`.
- **Resume: spawnOnPad fix** — `DemoFreePlayHost` now passes `spawnOnPad: false` when resuming, so
  the session doesn't spawn a default pad vessel before the resume block loads the saved vessels.
  Without this the craft appeared sitting on the pad after load.
- **Block 5 gap: OnRails** — `WorldVessel` record struct gained `bool OnRails = true`; `AddVessel`
  accepts `bool onRails`; `FromFlightSave` passes `snap.OnRails`; `BuildVesselNode` writes actual mode
  instead of hardcoded "Rails"; dock/undock/tailsplit preserve parent's OnRails.
- **Block 6 gap: mode + staging assertions** — round-trip test now asserts `OnRails` per vessel and
  `CurrentStage` staging index, not just orbit/attitude/inventory/part count.

## Conventions

- **C# 9 only** under `unity/Assets/`. No file-scoped namespaces, no `with` on structs, no
  `global using`, no raw string literals. `sim/` and `data/` use `latest` and are fine.
- **`sim/` has zero `UnityEngine` references** (ADR-002). `GameSaveService` is a Unity script because
  it needs `Application.persistentDataPath`; the format model and version constant go in `sim/`.
- **Never `==` on a float or double.** Epsilon comparison, always.
- **No celestial body names** in project-authored text — prose, identifiers, UI strings, filenames.
  It is *the home body* / *the backdrop* (`docs/06-terminology.md`). The stock texture names are
  must-byte-match data literals and are reached only through `BodyRenderer.BodyTextureNames`, never
  retyped as new string constants.
- **Run `unity/sync-plugins.ps1`** after any `sim/`/`data/` change, before the user is asked to check
  anything in the Editor. Unity reads the prebuilt DLLs, so a new sim type will test clean on the
  .NET side and still throw `CS0246` in the Editor.
- Match surrounding comment density. These files explain *why*, often at length, and several carry
  hard-won warnings — the navball `AddComponent` serialisation note in `SceneBuilder` and the
  focus-body remarks in `BuildWorldScene` are the model. Do not strip them.
- Do not reformat or restructure code you are not changing.

## Stop points

- Stop at the end of block 4. Report; do not continue to block 5 unprompted.
- Stop before committing, at the end of block 7. **Do not commit. Do not merge.** The user reviews
  the diff and gives an explicit instruction.
