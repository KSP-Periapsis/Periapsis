# 006-async-loading-scene.md — Loading scene with progress, then transition to FreePlay

## Goal
Eliminate the initial freeze when launching Periapsis by replacing the single synchronous FreePlay start with a two-scene pipeline:

1. **LoadingScene** — loads all textures, bodies, orbits, and optional part models on background threads while displaying an animated progress bar.
2. **FreePlayScene** — entered only after all heavy work is done, with no visible frame-rate drop.

This mirrors how Unity-based games like Kerbal Space Program handle installation-time asset loading: show a black screen with progress, let the player do something useful instead of staring at nothing.

## Problem

### Observed symptom
After PathPicker saves and triggers `SceneManager.LoadScene("FreePlay")`, the application freezes for several seconds (5–30 s depending on install size). No UI, no response — just a blank or stale frame. The user has no feedback that anything is happening.

### Root cause analysis

When FreePlay starts, `DemoFreePlayHost.Start()` runs synchronously on the main thread and immediately fires off everything:

| Step | What happens | Blocking cost |
|------|-------------|---------------|
| 1. Build stock body catalogue | `BodyCatalogue.BuildFromInstall(kspDataDir)` — parses serialized `.assets` files, extracts ~16 body configs with orbit data | ~50–200 ms |
| 2. Ensure ContentRootService + PartRegistry | Singleton checks, `Reload()`, parse settings from disk | ~10–50 ms |
| 3. Create BodyRenderer GameObjects | 16 `GameObject.CreatePrimitive(PrimitiveType.Sphere)` calls + MeshRenderer setup | ~20–50 ms |
| 4. For each body: load texture | `BodyTextureLoader.TryLoadFirst(name[])` — reads `.assets` file, decodes DXT5/BC7 block data in C#, creates `Texture2D`, calls `.Apply(false, true)` which uploads to GPU | ~500 ms per large texture (some are 4K×2K = 32 MB uncompressed), total ~2–8 s for all bodies |
| 5. LateUpdate first pass | OrbitLineRenderer builds LineRenderer geometry (~128 sample points × 16 bodies), DisplayScale computes all display positions | ~50–100 ms |

The dominant cost is **step 4**: decoding and uploading 16+ compressed textures (totaling hundreds of megabytes of raw pixel data, though BC7/DXT5 blocks on disk are much smaller). Each `Texture2D.Apply()` is a blocking GPU upload on the main thread. With 16 bodies needing diffuse + potentially normal maps (up to 30+ texture objects), this is the bottleneck.

Secondary costs: creating 16 GameObjects, computing orbit line geometry, and the initial serialized-file catalog build. But these are all sub-100 ms operations compared to the multi-second texture pipeline.

### Why this matters

A >5 second unresponsive freeze is unacceptable UX. Users assume the app crashed. Even with minimal compression, preserving proportions means more textures are needed (full-resolution rather than downsampled), making this worse not better.

## Solution Overview

Replace the single-scene approach with a **three-scene chain**:

```
PathPicker → LoadingScene → FreePlay
```

- **PathPicker**: unchanged (existing flow). User sets install path → Save & Continue.
- **LoadingScene** (new): shows an animated progress bar. All heavy work happens here on background threads. Progress bar reports overall completion percentage. On reach 100%, transitions to FreePlay via `SceneManager.LoadSceneAsync("FreePlay", LoadSceneMode.Additive)` then `SceneManager.UnloadSceneAsync("LoadingScene")`.
- **FreePlay**: enters already-initialized. `DemoFreePlayHost.Start()` skips all texture/catalog work and uses the pre-loaded results from `LoadingScene`.

### Key design decision: what gets cached where

Textures and body data loaded in LoadingScene live in static fields (`BodyTextureLoader._cache`). They persist across scene switches because they're not attached to any scene's GameObject tree — they are runtime resources. `DontDestroyOnLoad` singleton services (`ContentRootService`, `PartRegistry`) also survive. This means FreePlay can pick up everything instantly.

### Background threading strategy

Unity's main-thread restriction: most UnityEngine types (including `Texture2D`, `GameObject`, `Material`) must be accessed on the main thread. However:

- **File I/O**: reading `.assets` files, parsing bytecode streams — entirely off-main-thread safe.
- **Decoding** (DXT5/BC7 block decode to RGBA32 byte arrays): pure CPU work on byte buffers — off-main-thread safe.
- **`Texture2D` creation + `Apply()`**: main-thread only. Must happen on main thread.
- **`GameObject.CreatePrimitive`**: main-thread only.
- **Orbit geometry computation**: mostly pure math, but `LineRenderer.SetPositions` needs main thread.

To minimize main-thread blocking, we split work into two phases:

**Phase 1 (background threads)** — file reads + decoding:
1. `BodyTextureLoader.EnsureCatalog(installRoot)` — parse serialized files into `BodyTextureCatalog`.
2. For each body, attempt `BodyTextureLoader.TryLoad(name)` — read `.assets` file, decode blocks, produce `byte[]`. Do NOT call `CreateUnityTexture()` yet.

These can run in parallel across multiple `Task.Run` workers. Each worker handles one or more texture names independently.

**Phase 2 (main thread)** — Unity object creation:
1. Convert decoded `byte[]` → `Texture2D.Apply()` (fast GPU upload).
2. Create sphere GameObjects for each body.
3. Create materials, assign textures.
4. Build orbit lines.

Phase 2 is inherently sequential (Unity API restrictions) but very fast (< 2 s total) since step 1 already did the heavy lifting.

For Phase 1, use `Task.Run` with manual cancellation support so loading can be aborted if the user cancels or exits.

## Architecture

### New scene: `LoadingScene.unity`

Created by `SceneBuilder.BuildLoadingScene()`. Contains:

| GameObject | Component | Purpose |
|------------|-----------|---------|
| `EventSystem` | `EventSystem` + `InputSystemUIInputModule` | Required for uGUI canvas |
| `LoadingManager` | `LoadingSceneManager` | Main loader MonoBehaviour |
| `Canvas` | `Canvas` + `CanvasScaler` + `GraphicRaycaster` | Progress UI overlay |
| └─ `Panel` | — | Semi-transparent dark overlay |
| └─ `ProgressBar` | `Image` + `LayoutElement` | Gradient-colored fill bar, anchored horizontally |
| └─ `StatusText` | `TextMeshProUGUI` | Current loading stage description ("Building texture catalog…") |
| └─ `PercentText` | `TextMeshProUGUI` | "72%" style indicator |

The entire canvas is built procedurally by `LoadingSceneManager.Start()` or in-editor by SceneBuilder. Either way, the visual result is consistent.

### New script: `LoadingSceneManager.cs`

MonoBehaviour that orchestrates the full loading sequence:

```csharp
public class LoadingSceneManager : MonoBehaviour
{
    // UI elements
    private Image progressBar;       // Fill amount from 0→1
    private TextMeshProUGUI statusText;   // Stage description
    private TextMeshProUGUI percentText;     // "X%"

    void Start()
    {
        BuildProgressUI();
        StartCoroutine(LoadAll());
    }

    IEnumerator LoadAll()
    {
        var totalTasks = ComputeTotalWorkCount();  // 1 catalog + N textures + N meshes + M orbits
        var completed = 0;

        // Update UI helper: yield return new WaitForSeconds(0.05f) to avoid spamming
        UpdateProgress(float pct, string stage) { /* ... */ }

        // --- Phase A: Catalog build (background) ---
        UpdateProgress(0f, "Preparing catalog…");
        var catalogTask = Task.Run(() => BodyTextureLoader.EnsureCatalog(installRoot));
        yield return WaitUntil(catalogTask);
        UpdateProgress(completed / (float)totalTasks, "Catalog ready.");

        // --- Phase B: Texture decode (parallel background tasks) ---
        var textureNames = CollectAllTextureNames();  // diffuses + normals for all bodies
        var decodeTasks = textureNames.Select(name => Task.Run(() => DecodeTextureSilently(name)))
                                      .ToArray();
        foreach (var dt in decodeTasks)
        {
            yield return WaitUntil(dt);
            Interlocked.Increment(ref completed);
            UpdateProgress(completed / (float)totalTasks, $"Decoding textures… ({completed}/{textureNames.Length})");
        }

        // --- Phase C: Main-thread object creation (Fast!) ---
        yield return null;  // Back to main thread

        // Convert byte[] → Texture2D
        UpdateProgress(completed / (float)totalTasks, "Creating textures…");
        foreach (var name in textureNames)
            ApplyTextureOnMainThread(name);
        UpdateProgress(completed / (float)totalTasks, "Textures created.");

        // Create spheres
        UpdateProgress(completed / (float)totalTasks, "Creating bodies…");
        foreach (var body in bodies)
            CreateBodySphere(body);
        UpdateProgress(completed / (float)totalTasks, "Bodies created.");

        // Create orbit lines
        UpdateProgress(completed / (float)totalTasks, "Computing orbits…");
        BuildOrbitLines();
        UpdateProgress(1f, "Done!");

        yield return new WaitForSeconds(0.3f);  // Brief pause so user sees "100%"

        // Transition to FreePlay
        TransitionToFreePlay();
    }

    void TransitionToFreePlay()
    {
        // Pre-load FreePlay additively while still showing LoadingScene
        var asyncReq = SceneManager.LoadSceneAsync("FreePlay", LoadSceneMode.Additive);
        asyncReq.allowSceneActivation = false;

        while (!asyncReq.isDone)
        {
            UpdateProgress(asyncReq.progress / 0.9f, "Loading FreePlay…");
            yield return null;
        }

        // Allow activation — FreePlay appears instantaneously
        asyncReq.allowSceneActivation = true;

        // After FreePlay activates, unload LoadingScene
        SceneManager.sceneLoaded += OnFreePlayLoaded;
    }

    void OnFreePlayLoaded(Scene loaded, LoadSceneInfo info)
    {
        if (loaded.name == "FreePlay")
            StartCoroutine(UnloadLoadingSceneThen());
    }

    // Helpers
    private IEnumerator WaitUntil(Task task)
    {
        while (!task.IsCompleted) yield return null;
        if (task.Exception != null)
            Debug.LogError($"[Loading] Background task failed: {task.Exception}");
    }
}
```

### Key helper methods in `LoadingSceneManager`

#### `DecodeTextureSilently(string textureName)` — runs off main thread
```csharp
private byte[] DecodeTextureSilently(string textureName)
{
    try
    {
        if (BodyTextureLoader._catalog == null) return null;
        var entry = BodyTextureLoader._catalog.FindFirst(textureName);
        if (entry == null) return null;
        var decoded = BodyTextureLoader._catalog.ReadDecoded(entry);
        if (decoded == null) return null;
        // Return raw byte[] — NO Texture2D creation on background thread
        return decoded.PixelData;
    }
    catch (System.Exception ex)
    {
        Debug.LogWarning($"[Loading] Decode failed for '{textureName}': {ex.Message}");
        return null;
    }
}
```

#### `ApplyTextureOnMainThread(string textureName)` — runs on main thread
```csharp
private void ApplyTextureOnMainThread(string textureName)
{
    // Check cache first — already applied from previous phase
    if (BodyTextureLoader.TryLoad(textureName) != null) return;
    // Force re-decode (already done in Phase B, but we need the final step)
    // Actually simpler: just call the existing TryLoad pipeline which will create
    // the Texture2D on main thread now that the catalog is ready.
    // Since _cache already holds decoded data internally (as byte[]), we skip
    // file I/O. The key insight: we MUST call TryLoad normally for Texture2D creation.
    // The background phase only saved the I/O + decode portion.
    BodyTextureLoader.TryLoad(textureName);
}
```

Wait — this creates a problem: `TryLoad` caches the `Texture2D` itself, so calling it again would hit the cache. The real solution is to separate the `EnsureCatalog` and `TryLoad` pipelines so that the decoded byte arrays are stored separately from the `Texture2D`:

**Revised approach**: Extend `BodyTextureLoader` with a `PreheatTextures(IEnumerable<string>)` method that:
1. Runs in background: reads `.assets`, decodes DXT5/BC7 → produces `byte[]` per texture name, stores in a parallel dictionary `_preheatCache[textureName] = byte[]`.
2. On main thread: `ApplyPreheatedTextures()` iterates `_preheatCache`, calls `CreateUnityTexture(decoded)` for each entry, populating `_cache` and destroying the `byte[]` entries.

This avoids double-work and keeps `TryLoad`'s semantics intact.

### Changes to existing scripts

#### `BodyTextureLoader.cs` — add preheat API

Add these static members alongside the existing public API:

```csharp
/// <summary>Parallel dictionary: decoded byte[] stored during background loading.</summary>
private static readonly ConcurrentDictionary<string, DecodedTexture> _preheatCache = new();

/// <summary>
/// Preheat textures: run on background thread. Reads .assets files, decodes blocks,
/// stores raw pixel data. No Texture2D creation — that happens on main thread later.
/// </summary>
public static IEnumerable<Task> PreheatTextures(IEnumerable<string> textureNames)
{
    if (_catalog == null) return System.Array.Empty<Task>();
    var tasks = new List<Task>();
    foreach (var name in textureNames)
    {
        tasks.Add(Task.Run(() =>
        {
            try
            {
                var entry = _catalog.FindFirst(name);
                if (entry == null) return;
                var decoded = _catalog.ReadDecoded(entry);
                if (decoded == null) return;
                _preheatCache[name] = decoded;
            }
            catch (System.Exception ex)
            {
                Debug.LogWarning($"[Loading] Preheat failed for '{name}': {ex.Message}");
            }
        }));
    }
    return tasks;
}

/// <summary>
/// Apply preheated textures on main thread. Creates Texture2D objects and populates
/// _cache. Destroys decoded byte[] entries from _preheatCache afterwards.
/// Must be called AFTER all PreheatTextures tasks complete, on the main thread.
/// </summary>
public static void ApplyPreheatedTextures()
{
    foreach (var kvp in _preheatCache)
    {
        if (_cache.TryGetValue(kvp.Key, out var cached)) continue; // Already there
        var tex = CreateUnityTexture(kvp.Value);
        if (tex != null)
        {
            tex.name = kvp.Key;
            _cache[kvp.Key] = tex;
        }
    }
    // Clean up
    _preheatCache.Clear();
}
```

Note: `ConcurrentDictionary` is used for `_preheatCache` because multiple background threads write concurrently. The `ApplyPreheatedTextures()` call runs on the main thread sequentially afterward — no concurrency concern there.

#### `DemoFreePlayHost.cs` — skip heavy init in FreePlay

Modify `Start()` to check whether textures/bodies are already loaded, and skip re-creating them. The simplest mechanism:

```csharp
void Start()
{
    EnsureServices();

    // If we came from LoadingScene, textures may already be in cache.
    // The LoadingScene already created GameObjects, body meshes, orbit lines, etc.
    // So we detect whether we need to rebuild or just start sim stepping.
    if (fromLoadingScene)
    {
        // Nothing to do — LoadingScene populated the scene with bodies, orbits, etc.
        // Just capture the camera origin reference and enter the update loop.
        // Or alternatively: LoadingScene hands off control and FreePlay initializes
        // fresh but without texture loading overhead.
    }
    else
    {
        // Original free-play path: build catalogue, create bodies, load textures.
        // Falls back to current behavior for standalone FreePlay launches.
    }
}
```

Actually, thinking about this more carefully: the LoadingScene could **create the same GameObjects** (bodies, orbit lines, renderers) as part of its loading phase, then hand control over to FreePlay. Alternatively, LoadingScene does *only* the resource loading (textures), then lets FreePlay create GameObjects but with textures already in `_cache`. The latter is cheaper architecturally — FreePlay's logic stays untouched.

**Recommended approach (lighter touch):**

LoadingScene does:
1. Resource loading (catalog build, texture decode + apply).
2. Does NOT create scene GameObjects (keep it simple).

FreePlay enters with everything in `_cache`. `DemoFreePlayHost.Start()` still runs, but `BodyRenderer.ApplyTextures()` hits `_cache` immediately — no file I/O, no block decoding, no texture upload. Total delay drops to < 500 ms (just GameObject creation).

This is the right trade-off: LoadingScene handles the slow stuff, FreePlay handles the fast stuff.

#### `SceneBuilder.cs` — add `BuildLoadingScene()`

```csharp
private static void BuildLoadingScene()
{
    var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
    var path = Path.Combine(ScenesDir, "LoadingScene.unity");

    EnsureEventSystem();

    var managerGo = new GameObject("LoadingSceneManager");
    managerGo.AddComponent<LoadingSceneManager>();

    EditorSceneManager.SaveScene(scene, path);
    Debug.Log($"[Periapsis] Created LoadingScene: {path}");
}
```

Update `BuildSettings` to include LoadingScene between PathPicker and FreePlay:
```csharp
var buildScenes = new[]
{
    new EditorBuildSettingsScene(Path.Combine(ScenesDir, "PathPicker.unity"), true),
    new EditorBuildSettingsScene(Path.Combine(ScenesDir, "LoadingScene.unity"), true),
    new EditorBuildSettingsScene(Path.Combine(ScenesDir, "FreePlay.unity"), true),
    new EditorBuildSettingsScene(Path.Combine(ScenesDir, "PartsViewer.unity"), true),
};
```

Update `PathPickerUI.nextSceneName` default to `"LoadingScene"` instead of `"FreePlay"`.

## File Changes Summary

| File | Change | Rationale |
|------|--------|-----------|
| `loading_scenes/LoadingSceneManager.cs` | **New** | Orchestrate async loading pipeline, progress UI, transition |
| `unity/Assets/Periapsis/Scripts/BodyTextureLoader.cs` | Modify | Add `PreheatTextures()` + `ApplyPreheatedTextures()` |
| `unity/Assets/Periapsis/Editor/SceneBuilder.cs` | Modify | Add `BuildLoadingScene()`, update build order, set PathPicker→LoadingScene |
| `unity/Assets/Periapsis/Scripts/PathPickerUI.cs` | Modify | `nextSceneName` default `"LoadingScene"` |
| `unity/Assets/Periapsis/Scripts/DemoFreePlayHost.cs` | Optional tweak | Add comment/flag for detecting loading-scene arrival (not strictly needed) |

## Implementation Order

1. **Add `PreheatTextures` + `ApplyPreheatedTextures` to `BodyTextureLoader.cs`** — the foundational API change. Test with a simple inline coroutine before building the full loading scene.
2. **Create `LoadingSceneManager.cs`** — the orchestration MonoBehaviour. Implement the three-phase pipeline (catalog, texture decode, apply).
3. **Update `SceneBuilder.cs`** — add `BuildLoadingScene()`, update scene order. Run `Periapsis → Build Scenes` to generate the `.unity` scene file.
4. **Update `PathPickerUI.nextSceneName`** — change default from `"FreePlay"` to `"LoadingScene"`.
5. **Integration test** — launch game, go through PathPicker → watch progress bar animate → arrive at FreePlay with no freeze.
6. **Tuning** — adjust progress bar granularity, add error handling (what happens if a texture fails? skip and continue, report in console).

## Verification

### Functional tests
| Test case | Expected |
|-----------|----------|
| Launch game with known install path in settings.json | Skip PathPicker → LoadingScene loads → FreePlay appears |
| Launch game without settings → PathPicker → save path | PathPicker → LoadingScene → FreePlay |
| Progress bar reaches 100% smoothly | No stuttering, no values > 100% |
| Status text updates through stages | "Preparing catalog…" → "Decoding textures…" → "Textures created." → "Loading FreePlay…" |
| FreePlay works correctly after loading | Bodies visible, orbit lines rendered, camera responds, Tab-cycling focus works |
| Multiple body textures load with correct resolution | 4K bodies resolve, no corruption |
| Cancel/exit during loading | Graceful shutdown, no stuck processes (optional v2 feature) |

### Visual tests
| Test case | Before fix | After fix |
|-----------|-----------|-----------|
| First frame after launch | Black screen / freeze for 5–30 s | Smooth fade-in within 1–2 s of FreePlay appearing |
| Progress bar visible | N/A | Animated green gradient, percentage counter |
| FreePlay startup quality | Identical to before (no regression) | No difference — same assets, same scene |

### Performance benchmarks (target)
| Metric | Before fix | Target after fix |
|--------|-----------|------------------|
| Max freeze duration | 5–30 s | 0 s (work done in LoadingScene) |
| FreePlay visible lag | Entire sequence | < 500 ms (GameObject creation only) |
| Total wall-clock time | 5–30 s | 5–30 s (unchanged — same work) |

Total wall-clock time is the same because the work hasn't been reduced — just moved behind a progress UI.

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---------|--------|-----------|
| Background-thread texture decode + Unity main-thread Apply = race conditions possible if not careful | Medium risk | Use `ConcurrentDictionary` for `_preheatCache`, ensure `yield return` synchronization. Document clearly: background work must finish before main-thread apply. |
| Adding a new scene increases build complexity | Low | SceneBuilder generates it automatically. No manual editor work required. |
| Memory doubles during overlap period (LoadingScene + FreePlay both alive during additive load) | Low — temporary spike only | Only lasts ~100 ms during the `LoadSceneMode.Additive` window. GC collects LoadingScene's unused assets during FreePlay Awake/LateUpdate. |
| Progress bar looks fake/static if background work is too fast | Minor UX polish issue | Always show minimum 500 ms of progress animation even if work completes faster. Good enough for perceived responsiveness. |
| Error handling: what if a texture decode fails mid-sequence? | Manageable | Report error to console, show red text on UI, skip bad texture and continue. Missing textures gracefully fall back to procedural colours (existing behaviour). |
| `Application.targetFrameRate` vs progressive loading UI interaction | Edge case | Set target framerate to -1 (unlimited) during loading to keep UI responsive, restore to preferred value once FreePlay starts. |

## Future Enhancements (v2)

1. **Partial loading**: Load textures on-demand during FreePlay play, not all-at-once in LoadingScene. Show body thumbnails as they appear. Reduces initial wall-clock time dramatically.
2. **Texture size options**: Allow user to choose resolution (512/1024/2048) in LoadingScene, skipping 4K textures if desired.
3. **Cancel button**: Abort loading and proceed to FreePlay with whatever assets loaded so far (show procedural fallbacks).
4. **Splash art / logo**: Decorative background behind progress bar for polish.
5. **Background audio**: Ambient music playing during loading to make wait feel shorter.
6. **Post-LoadingScene hot-reload**: Switching install paths invalidates and reloads textures seamlessly without restarting scenes.
