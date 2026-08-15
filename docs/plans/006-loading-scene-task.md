# 006-loading-scene-task.md — Task: async loading scene with progress bar

## Overview
Create a LoadingScene that pre-loads all textures and assets before transitioning to FreePlay. The user sees an animated progress bar instead of a frozen blank screen. All heavy lifting happens on background threads; Unity main-thread operations stay minimal.

After completion, the first frame of FreePlay has no visible lag (< 500 ms), regardless of install size or texture count.

---

## Pre-requisites
Read these files for context before starting:

- `docs/plans/006-async-loading-scene.md` — full architectural plan with reasoning
- `unity/Assets/Periapsis/Scripts/BodyTextureLoader.cs` — current texture loading pipeline
- `unity/Assets/Periapsis/Editor/SceneBuilder.cs` — scene generation infrastructure
- `unity/Assets/Periapsis/Scripts/PathPickerUI.cs` — current scene transition flow
- `unity/Assets/Periapsis/Scripts/DemoFreePlayHost.cs` — FreePlay bootstrap logic

Reference the existing plan for design decisions and trade-offs if anything is unclear.

---

## Implementation Blocks

### Block 1: Extend BodyTextureLoader with background-safe API

**File**: `unity/Assets/Periapsis/Scripts/BodyTextureLoader.cs`

Add two new public static methods:

1. **`PreheatTextures(IEnumerable<string> textureNames)`**
   - Returns `IEnumerable<Task>`
   - Runs file I/O and block decoding (DXT5/BC7 → RGBA32 byte arrays) on background threads via `Task.Run`
   - Each texture name is processed independently — safe for parallel execution
   - Stores decoded results in a thread-safe concurrent dictionary (`ConcurrentDictionary<string, DecodedTexture>`)
   - Individual failures log warnings but do not throw
   - Returns immediately with task objects so caller controls synchronization

2. **`ApplyPreheatedTextures()`**
   - Must be called AFTER all preheat tasks complete, on the main thread only
   - Iterates the concurrent dictionary created by `PreheatTextures`
   - For each entry, calls the existing `CreateUnityTexture(decoded)` which creates the `Texture2D` and populates `_cache`
   - Sets `tex.name = kvp.Key` on each created texture
   - After applying all entries, clears the concurrent dictionary to free memory

**Important**: These are the ONLY changes to `BodyTextureLoader`. Do not modify existing methods like `TryLoad`, `EnsureCatalog`, or `CreateUnityTexture`. The existing cache mechanism must remain unchanged — everything flows through it.

### Block 2: Create LoadingSceneManager

**File**: `unity/Assets/Periapsis/Scripts/LoadingSceneManager.cs` (new)

A MonoBehaviour that orchestrates the three-phase loading pipeline. Uses a Coroutine (`IEnumerator`) for its main lifecycle.

#### Phase A — Catalog build (background)
1. Get the install root path from `ContentRootService.Instance.Roots.InstallRoot`
2. Call `BodyTextureLoader.EnsureCatalog(installRoot)` wrapped in a `Task.Run`
3. Wait for the task to complete using `yield return null` polling (no `await` in coroutines — use `while (!task.IsCompleted) yield return null`)
4. Update status text to reflect completion

#### Phase B — Texture decode (parallel background tasks)
1. Collect all texture names that need loading: diffuses + normal maps for every body in `StockBodyConfigGenerator.BodyIdByName`
2. Extract texture name pairs from `BodyRenderer.BodyTextureNames` dictionary — iterate both `.diffuse` and `.normal` arrays for each body ID
3. Call `BodyTextureLoader.PreheatTextures(textureNames)` to get tasks
4. Wait for all tasks sequentially (or in groups), updating a percentage counter per completed task
5. Update status text to show progress like `"Decoding textures… (8/24)"`

#### Phase C — Apply on main thread (fast)
1. Yield once to ensure we are back on the main thread (a single `yield return null` after the last wait loop serves this)
2. Call `BodyTextureLoader.ApplyPreheatedTextures()` — this creates all `Texture2D` objects
3. Update status text to reflect completion

#### Transition — Load FreePlay additively
1. Use `SceneManager.LoadSceneAsync("FreePlay", LoadSceneMode.Additive)`
2. Set `allowSceneActivation = false` so FreePlay loads but does not activate yet
3. Poll `asyncReq.progress` and update the progress bar to reflect the scene load (progress goes up to 0.9 at most; map it to 90–99% of the UI bar)
4. When `asyncReq.isDone`, set `allowSceneActivation = true` so FreePlay becomes active
5. Register a callback for `SceneManager.sceneLoaded` and when FreePlay finishes loading, call `SceneManager.UnloadSceneAsync("LoadingScene")`

#### UI setup
The coroutine must also set up the progress UI procedurally at startup (build in-editor or runtime — pick one consistently):
- Create a Canvas with `CanvasScaler` (scale mode: ScaleWithScreenSize, resolution: 1280×720) and `GraphicRaycaster`
- Add a dark semi-transparent panel behind everything
- Add a horizontal fill bar (`Image` component with gradient colour, anchored center-left/center-right, ~50% screen width)
- Add a status label (`TextMeshProUGUI`) below the bar showing the current stage description
- Add a percentage label (`TextMeshProUGUI`) on the right side of the bar ("72%")
- Wire up helper methods to set fill amount (0→1), status text, and percent text
- On each progress update, only change values if they differ from last update (throttle visual spam)

Minimum display time: even if all work completes instantly, show the progress bar for at least 500 ms so the animation looks intentional. Use `yield return new WaitForSeconds(0.5f)` before transitioning if total elapsed time was shorter.

#### Error handling
- If any phase throws or a task ends with exceptions, log to console with `[Loading]` prefix
- Show red error text on the canvas if critical failure occurs (catalog could not be built)
- Don't crash — allow the user to exit or retry if possible

### Block 3: Register scene in BuildSettings

**File**: `unity/Assets/Periapsis/Editor/SceneBuilder.cs`

Make three changes:

1. Add a new method `BuildLoadingScene()` following the same pattern as `BuildPathPickerScene()`:
   - Create a new empty scene via `EditorSceneManager.NewScene`
   - Ensure EventSystem exists (reuse the existing `EnsureEventSystem()` helper)
   - Create a GameObject named `LoadingSceneManager` with the `LoadingSceneManager` component attached
   - Save to `Assets/Periapsis/Scenes/LoadingScene.unity`
   - Log success message

2. In `BuildScenes()`, call `BuildLoadingScene()` between `BuildPathPickerScene()` and `BuildPartsViewerScene()`

3. Update `UpdateBuildSettings()` to insert LoadingScene into the build order chain: PathPicker → LoadingScene → FreePlay → PartsViewer (in that exact order, all enabled)

Then run `Periapsis → Build Scenes` menu item from Unity to generate the `.unity` scene file.

### Block 4: Wire up the scene chain

**File**: `unity/Assets/Periapsis/Scripts/PathPickerUI.cs`

Change the `nextSceneName` field default from `"FreePlay"` to `"LoadingScene"`. No other changes needed.

This ensures the flow is always: PathPicker saves → LoadingScene loads → LoadingScene transitions to FreePlay.

---

## Dependencies between blocks

```
Block 1 (BodyTextureLoader)
        │
        ▼
Block 2 (LoadingSceneManager)
        │
        ▼
Block 3 (SceneBuilder registration)
        │
        ▼
Block 4 (PathPickerUI wiring)
```

Blocks 1 and 4 are independent and could theoretically be done in parallel, but doing them sequentially keeps context switches low.

---

## Acceptance criteria

When you are done, the following must all be true:

1. **New files exist**: `LoadingSceneManager.cs` is present and compiles without errors in Unity
2. **Existing files unchanged except specified**: `BodyTextureLoader.cs` compiles with the two new methods; `SceneBuilder.cs` generates LoadingScene; `PathPickerUI.cs` points to LoadingScene
3. **Build succeeds**: `Periapsis → Build Scenes` produces `LoadingScene.unity` in the Scenes folder, and it appears in Unity's build settings
4. **No compile errors**: the entire unity project builds cleanly (check via Console/Errors list)
5. **Runtime behaviour**: launching with a configured install path shows the progress bar animating, then transitions to a working FreePlay scene with no freeze
6. **Regression test**: FreePlay works identically to before (bodies render, orbit lines work, focus cycling works, zooming works)

---

## Notes for implementation

- Follow existing C# conventions in the project: namespace `PeriAPSis.UnityIntegration`, region usage, XML doc comments
- Look at how `PathPickerUI` builds its UI procedurally for patterns on canvas/panel/button/text creation
- `BodyRenderer.BodyTextureNames` is the source-of-truth for which texture names to preload — both diffuse and normal arrays
- The ConcurrentDictionary from System.Collections.Concurrent namespace is appropriate for `_preheatCache`
- Coroutines are preferred over `async/await` here since Unity's `WaitForSeconds` works naturally with `IEnumerator`
- Keep the progress bar colour simple: green or cyan gradient filling left-to-right. Match the dark theme of the existing UI panels
