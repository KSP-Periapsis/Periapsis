# 030-loader-cache-and-prewarm-task.md — Implementation task

Read `docs/plans/030-loader-cache-and-prewarm.md` for full architectural context. This is the work
manifest: what to produce, in what order, and how the blocks relate. It assumes the plan for background
and does not repeat its reasoning.

Read `AGENTS.md` first. Four rules from it bite this task specifically:

- **`unity/Assets/**/*.cs` is C# 9.** No file-scoped namespaces, no `with` on structs, no `global using`,
  no raw string literals. `data/` uses `LangVersion latest` and is unrestricted.
- **`sim/` and `data/` reach Unity only as netstandard2.1 plugin DLLs.** Blocks 1, 2 and 5 add `data/`
  types that Unity scripts in blocks 4, 5, 6, 7, 8, 9 and 10 reference. `dotnet build` passing proves
  nothing about Unity here — running `unity/sync-plugins.ps1` is part of this task's own gate.
- **Never compare floats with `==`.** Epsilon comparison.
- **No `UnityEngine` reference in `data/`, ever**, and no `UnityEngine` call on any worker thread —
  including `Debug.Log`.

## Files to read for context

| File | Why |
|---|---|
| `unity/Assets/Periapsis/Scripts/LoadingSceneManager.cs` | The pipeline being restructured. `RunDecodingBatches` L79–104 is the batch-and-wait to replace; `UpdateProgress` L214–224 the progress model to generalise; the `WaitForSeconds` fillers at L114/L125 to remove |
| `unity/Assets/Periapsis/Scripts/BodyTextureLoader.cs` | `EnsureCatalog` L30–52, `PreheatTextures` L104–129, `ApplyPreheatedTextures`, `Reset` L156–166, `CreateUnityTexture` L180–274 |
| `data/Scene/BodyTextureCatalog.cs` | `DecodedTexture` L234, `DecodedFormat` L253 — the shape to serialise |
| `data/Cache/CacheManager.cs` | `GenerateCacheKey` L57; the `Is*Cached`/`Register*` pattern to mirror |
| `data/Cache/CacheManifest.cs` | Manifest bookkeeping |
| `unity/Assets/Periapsis/Scripts/Cache/TextureCache.cs` | The `EncodeToPNG`/`LoadImage` round-trip being retired — read this before block 7 |
| `unity/Assets/Periapsis/Scripts/Cache/MeshCache.cs` | Existing blob-cache conventions to match |
| `unity/Assets/Periapsis/Scripts/TextureLoader.cs` | `LoadTextures` L219–289, the caching decision at L269–281, the `_pool` static at L24, `LoadDDS` L86, `LoadMBM` L154 |
| `unity/Assets/Periapsis/Scripts/PartLoader.cs` | `LoadPart` L45–280, `FindPartConfig` L579–610 (incl. the `.`→`_` alternate at L585), `ExtractModelPath` |
| `unity/Assets/Periapsis/Scripts/PartRegistry.cs` | Template/clone lifecycle L60–150; `ScanAvailableParts` L210–249 and its quadratic `Contains` at L243 |
| `unity/Assets/Periapsis/Scripts/VesselEditor/PartPreviewRenderer.cs` | `RenderPreview` L54–205; the 128 default at L54; size invalidation L70–79; `RenderSettings` mutation L158–169 |
| `unity/Assets/Periapsis/Scripts/VesselEditor/PartCatalogueUI.cs` | `PreloadCategoryIfNeeded` L476–485, `PreloadCategoryPreviewsCoroutine` L487–495, the 130 at L800 |
| `unity/Assets/Periapsis/Scripts/ContentRootService.cs` | `Reload()`, and `CacheManager` built in `Start()` rather than `Awake()` |
| `unity/Assets/Periapsis/Scripts/VesselEditor/VesselEditorController.cs` | L100–117, the silent null-registry no-op |
| `data/Model/MuMeshExtractor.cs` | The `.mu` parse that threads cleanly (block 8) |
| `docs/plans/006-async-loading-scene.md` | Why the loading scene exists and what it promised |

**Corpus figures, already measured — report against them, do not re-derive**: 753 `.cfg` files,
516 `PART` nodes, 702 `.mu` models, 1,061 `.dds`, 632 `.png`, 2 `.mbm`, 0 `.tga`; `KSP_x64_Data` is
3.5 GB.

---

## Block 1 — One product-named cache root with labelled subfolders

**Produce**: `data/Cache/CacheLayout.cs`, `tests/Periapsis.Data.Tests/CacheLayoutTests.cs`.
**Modify**: `data/Cache/CacheManager.cs`,
`unity/Assets/Periapsis/Scripts/ContentRootService.cs` (`UnityCachePathProvider`).

Read the plan's problem 8 and section A first. Today there are two unrelated cache trees:
`CacheManager` writes under `UnityCachePathProvider.GetCacheRootPath()` (`ContentRootService.cs:100`) —
`Application.persistentDataPath/PeriapsisCache` with `meshes/` and `textures/` — while
`PartPreviewRenderer` writes to `Application.dataPath/../PreviewCache/` (`PartPreviewRenderer.cs:62–63`),
inside the repo tree. This block establishes the single layout **before** the later blocks add four more
artefact kinds to it.

**The root gets one product segment and no company segment.** Stop using
`Application.persistentDataPath` — Unity composes it as `AppData/LocalLow/<companyName>/<productName>`
and the company segment cannot be omitted. There is no company for this project, so the path must not
have a slot for one. Change `UnityCachePathProvider.GetCacheRootPath()` to compose the root from the
platform's cache/app-data base plus the product name only:

| Platform | Root |
|---|---|
| Windows | `%LOCALAPPDATA%\Periapsis\Cache` |
| macOS | `~/Library/Caches/Periapsis` |
| Linux | `$XDG_CACHE_HOME/Periapsis`, else `~/.cache/Periapsis` |

One product-name constant, used once. Only Windows is exercised today; the other two bases are
conventional but unverified — that is fine, the provider is the single place to correct one. **Do not
touch `ProjectSettings.asset`**: once the root bypasses `persistentDataPath`, the `DefaultCompany`
placeholder no longer affects the cache, and correcting it is a separate follow-up.

This moves the cache root, so any existing cache is orphaned and the next run is cold. Expected, not a
regression — say so on handover. Do not write cache-migration code.

Target layout under the existing `ICachePathProvider` root:

```
<cache root>/
  README.txt                  what this folder is, which project wrote it, safe to delete
  cache.manifest.json         existing manifest (unchanged location)
  fingerprint.json            block 3
  meshes/                     existing, unchanged
  textures/bodies/            block 4
  textures/parts/             block 7
  index/                      block 6
  previews/                   block 9, moved out of unity/PreviewCache
```

- `CacheLayout` is **the one place subfolder names live.** No other file may compose a cache path from
  string literals. The existing `MeshesSubdir`/`TexturesSubdir` constants
  (`data/Cache/CacheManager.cs:13–14`) move here; `meshes/` and `textures/` keep their current names so
  existing entries stay valid, and `textures/` gains the two children.
- Creating the root writes `README.txt` if absent: which project wrote the folder, what each subfolder
  holds, and that deleting any of it is safe and costs only one slow start. Write it through the same
  layout type, not from a Unity script.
- `ClearCache()` (`data/Cache/CacheManager.cs:169`) must cover **every** subfolder, previews included.
  It currently reaches only its own root, so previews survive a clear today — that is one of the bugs
  this block fixes, not just a tidy-up.
- No `UnityEngine` reference. Path composition only; this type does no I/O beyond creating directories
  and writing the README.

Tests: the resolved root carries exactly one segment below the platform base, and no company segment;
every artefact kind resolves under the root and under its expected subfolder; **no resolved path escapes
the root** (assert on resolved paths, not on the constants that built them); `ClearCache` on a root
populated with one entry of every kind — a preview included — leaves no artefact file behind.

---

## Block 2 — Decoded-texture blob cache (`data/`)

**Produce**: `data/Cache/DecodedTextureCache.cs`; keying support in `data/Cache/CacheManager.cs`;
`tests/Periapsis.Data.Tests/DecodedTextureCacheTests.cs`; additions to `CacheManagerTests.cs`.

Persist a `DecodedTexture` as one self-describing blob and read it back byte-identically, with no
`UnityEngine` reference. This cache serves **both** body textures (block 4) and part textures (block 7),
so it must not assume either source.

- Blob carries: magic bytes, a **format-revision integer**, width, height, `DecodedFormat`, source
  format id, payload length, payload. Define the revision as a named constant with a comment saying it
  exists so a change to `data/Scene/BlockDecoders.cs` can invalidate every entry rather than serve
  wrongly-decoded pixels.
- Truncated, corrupt, or wrong-revision entries are **misses**. Never throw, never partially populate,
  never repair.
- Write failures are logged and swallowed — the cache must never prevent loading.
- In `CacheManager`: add key derivation for a **named entry inside a container file** — the container's
  path and `LastWriteTimeUtc` as `GenerateCacheKey` already does, *plus* the entry name. Add blob cache
  paths and registration mirroring the existing mesh/texture pairs, resolving every path through block
  1's `CacheLayout` rather than composing one here.

Tests: round-trip both `DecodedFormat` values asserting payload bytes, dimensions and both format
values against the pre-write object; revision *n* entry reads as a miss at *n+1*; truncated and garbage
blobs are misses without throwing; two names in one container yield different keys and a container
mtime change invalidates both.

---

## Block 2b — Make the manifest concurrency-safe and cheap (depends on 2)

**Modify**: `data/Cache/CacheManifest.cs`, `data/Cache/CacheManager.cs`,
`data/Cache/DecodedTextureCache.cs`.
**Produce**: tests in `tests/Periapsis.Data.Tests/CacheManifestTests.cs` (or extend the existing
manifest tests if there are any).

Read the plan's **problem 7** first. This block exists because blocks 4, 7 and 8 register cache entries
**from worker threads**, and the manifest as written cannot survive that. Do this before any of them.

Four things to fix:

1. **O(1) lookup.** `CacheManifest.GetEntry` is `Entries.FirstOrDefault(...)`, a linear scan called by
   every `Is*Cached`; `AddOrUpdate` scans, removes and appends. Back it with a dictionary keyed on
   `Key`. **Keep the on-disk JSON shape unchanged** (an `Entries` list) so existing manifests still
   load — the dictionary is an in-memory index, not a format change.
2. **Thread safety.** Nothing is synchronised today. Lookups and registrations must be safe to call
   concurrently from many worker threads. Pick one mechanism and apply it consistently; say which and
   why in your report.
3. **Stop rewriting the whole manifest per entry.** Every `Register*` calls `SaveManifest()`, which
   serialises and writes the entire file. Replace that with a dirty flag plus an explicit flush, so a
   phase registering hundreds of entries writes the file a small number of times instead of hundreds.
   Add a public flush/save method for callers to invoke at a phase boundary, and make sure a flush
   still happens before the process could reasonably exit — do **not** leave correctness depending on
   a caller remembering to flush. State in your report where you chose to flush and what happens if a
   caller forgets.
4. **Atomic writes**, for the manifest and for `DecodedTextureCache.SaveTexture`. Both use
   `FileMode.Create`, which truncates in place — a crash or two racing writers leaves a partial file.
   Write to a temp file in the **same directory** (so the move stays on one volume), then atomically
   move/replace it over the target. A partial blob currently reads back as a miss, so nothing is
   misread, but the entry is then re-decoded on every future run instead of once. Racing writers on one
   texture file is the normal case, not a corner case: the install has 1,061 `.dds` files shared across
   parts.

Tests. These are concurrency and I/O-behaviour tests, so make them deterministic rather than
timing-dependent:
- Many threads registering distinct entries concurrently: afterwards **every** entry is present and
  retrievable. Assert the count against the number of registrations made — an independent figure, not
  something recomputed from the manifest.
- Many threads registering the **same** key concurrently: exactly one entry exists, no exception
  escapes.
- Concurrent lookups during registration do not throw.
- A manifest written by the pre-existing single-threaded format still loads (round-trip through the
  on-disk JSON shape).
- Save is atomic: no partial file is observable at the target path — e.g. assert the target either does
  not exist or parses cleanly, never a truncated file.
- A blob whose write was interrupted (simulate by writing a truncated file directly) reads as a miss,
  and a subsequent successful save replaces it.

Do not change public method names that `CacheManager` callers already use unless you must; blocks 4-10
are written against them.

Constraints: `data/` must not reference `UnityEngine`; never compare floats with `==`; do not touch
`unity/ProjectSettings/ProjectSettings.asset`; do not start blocks 3-10; match surrounding conventions.

---

## Block 3 — Install fingerprint (`data/`)

**Produce**: `data/Cache/InstallFingerprint.cs`,
`tests/Periapsis.Data.Tests/InstallFingerprintTests.cs`.

Stored as `fingerprint.json` in block 1's cache root. A metadata-only walk of `GameData` collecting each `.cfg` and `.mu` file's relative path, size and
modification time, reduced to a hash, plus the file count. **Open no files** — this must stay fast on a
slow disk, since it gates the loader's first on-screen message.

Expose a comparison that classifies a run as **cold** (no stored fingerprint), **changed** (stored
fingerprint differs), or **warm** (matches), and for the changed case reports whether the file count
differs and by how much, so block 5 can name a number to the player.

Tests, as four separate cases — not one combined case:
- a file added changes the fingerprint and the count;
- a file removed likewise;
- a file's content modified changes the fingerprint (size and/or mtime move) at the same count;
- a file merely re-touched with identical size and mtime does **not** change it.

---

## Block 4 — Blob cache into `BodyTextureLoader` (depends on 1, 2)

**Modify**: `unity/Assets/Periapsis/Scripts/BodyTextureLoader.cs`,
`unity/Assets/Periapsis/Scripts/ContentRootService.cs`.

- Add a **per-name** preheat entry point returning one `Task` for one texture name. Block 5's scheduler
  needs per-name granularity. The collection-taking `PreheatTextures` may stay as a wrapper, but
  throttling stays out of this file — the loader owns scheduling policy.
- On the worker path: consult the blob cache first; on a hit populate `_preheatCache` from it and skip
  `ReadDecoded` entirely. On a miss, decode as now, then write the blob. All byte work, all
  worker-thread-safe. `ApplyPreheatedTextures` and `CreateUnityTexture` are unchanged and stay on the
  main thread.
- Expose whether a name was served from cache, so block 5 can report the hit count.
- `ContentRootService.Reload()` must additionally call `BodyTextureLoader.Reset()` and
  `TextureLoader.ClearPool()`. It currently clears only the disk `CacheManager`, leaving the previous
  install's in-memory `Texture2D`s alive.

`ContentRootService` builds its `CacheManager` in `Start()`, not `Awake()`. Do not add a dependency that
reads it earlier without handling null.

---

## Block 5 — Rolling scheduler, honest progress, and the player message (depends on 3, 4)

**Modify**: `unity/Assets/Periapsis/Scripts/LoadingSceneManager.cs`.

**Scheduler.** Replace `RunDecodingBatches` with a pump maintaining a fixed number of tasks **in
flight**: each frame retire completed tasks and launch replacements until in-flight reaches the degree.
No group boundaries — a freed slot refills immediately. Faulted tasks are logged and counted and must
not stall the pump. Write it so blocks 6 and 8 can reuse it for the index build and the part warm; it is
the one scheduler for every parallel phase.

The knob is a **max-in-flight degree**, defaulted from `Environment.ProcessorCount` and clamped to a
sane range, settable for measurement. **No literal 4 or 8.**

**Progress.** Generalise `UpdateProgress` into a weighted-phase model — each phase declares a share of
the bar and reports 0–1 within it. The five hardcoded constants (0, 0.1, 0.85, 0.9, 1.0 at
L53/90/112/117/124) go away. Decode reports completed/total so the bar advances continuously instead of
sitting frozen at 10%. That frozen bar is the visible symptom being fixed — it is on the user's check
list.

**Message.** Using block 3's classification, show in the existing status line:
- **cold**: parts are being converted and prepared; this happens once; the next start will be much
  faster;
- **changed**: new or changed parts were found — name the count — which is why this start is slow again;
- **warm**: no such message.

Phrase all three so the player can tell whether to expect it again. This is a stated requirement, not
decoration. Remove the `WaitForSeconds` fillers (L114, L125) — real phases now supply legible on-screen
time.

**Stop and measure here** before blocks 6–9. Report cold vs warm wall clock, cache hits over total, and
the machine's core count and chosen degree. The plan expects this alone to be visibly better, and it is
the point at which everything after becomes attributable.

---

## Block 6 — Persistent part config index (depends on 1, 3, 5)

**Produce**: `data/Parts/PartConfigIndex.cs`,
`tests/Periapsis.Data.Tests/PartConfigIndexTests.cs`.
**Modify**: `unity/Assets/Periapsis/Scripts/PartLoader.cs`,
`unity/Assets/Periapsis/Scripts/PartRegistry.cs`.

Walk `GameData` once and produce a name → (parsed config, config file path) map; serialise it to disk
keyed on block 3's fingerprint; deserialise it when the fingerprint matches.

- Must reproduce `FindPartConfig`'s resolution semantics, including the `.` → `_` alternate-name form
  (`PartLoader.cs:585`) and nested `PART` nodes.
- Malformed `.cfg` files are skipped silently, as both current scanners do.
- Per-file parsing is independent — expose a shape block 5's scheduler can drive in parallel, while the
  type itself stays free of scheduling policy and of `UnityEngine`.
- A fingerprint mismatch triggers a **full rebuild, never an incremental patch**. Config patching means
  one file can affect another's parts, so incremental invalidation is a correctness risk out of all
  proportion to the seconds it saves.
- Expose the key set for `ScanAvailableParts` to return directly.

Adoption: `FindPartConfig` becomes an index lookup keeping its return shape and alternate-name
behaviour; `ScanAvailableParts` returns the key set, retiring the quadratic `Contains` at L243. **Both
must work when no index exists** — a scene entered directly in the Editor never passes through the
loading scene — by building one on demand and caching it. Losing that fallback breaks the Editor
workflow, so it is not optional.

Instrument the config-parse count so block 5's measurement can report 753 cold and **0** warm against
the ~10⁴–10⁵ before.

**The test that matters**: assert the index's key set **equals what a full `EnumerateFiles` +
`ConfigParser.ParseFile` + `PartCatalogue.FromConfigFile` scan finds over the same tree**, running that
scan inside the test as the oracle. Do not write a test asserting the index contains what the index put
there — that measures nothing, and this project has shipped exactly that mistake before
(`how-to-implement-a-plan.md`, "Review the seams"). Also test the disk round-trip, and that a
fingerprint mismatch rebuilds rather than serving a stale index.

---

## Block 7 — Blob cache for part textures (depends on 1, 2)

**Modify**: `unity/Assets/Periapsis/Scripts/TextureLoader.cs`,
`unity/Assets/Periapsis/Scripts/Cache/TextureCache.cs`.

This is the prerequisite for threading block 8, not an optimisation beside it. Read the plan's problem 5
before starting.

`TextureCache.SaveTexture` calls `texture.EncodeToPNG()` and `LoadTexture` calls
`texture.LoadImage(pngData)` — so for the install's 632 PNGs the cache stores a PNG and reads it back by
decoding a PNG. It saves only the `TextureResolver` extension search; the decode, which dominates, is
paid on every hit. Both APIs are `UnityEngine` main-thread-only, so the hit path cannot run on a worker.

- Replace the round-trip with block 2's blob cache: a hit is a file read plus a raw upload, readable on
  a worker thread with the `Texture2D` construction left on the main thread.
- Unity's `ImageConversion.LoadImage` is main-thread only, so **first** conversion of a PNG stays on the
  main thread. Runs 2+ read the blob on a worker. Do not attempt to work around this — a managed PNG
  decoder is Future Enhancement 1, deliberately out of scope. Say so in the code comment where the
  asymmetry lives.
- **Keep the DDS and MBM exclusions** (L269–281). DDS is already block-compressed and its load is a
  header parse plus a raw upload; MBM is moot at 2 files in the install. Do not engineer for MBM.
- Existing PNG cache entries become misses via the format discriminator and are re-converted. They must
  never be misread as blobs.

---

## Block 8 — Part template pre-warm (depends on 5, 6, 7)

**Modify**: `unity/Assets/Periapsis/Scripts/LoadingSceneManager.cs`,
`unity/Assets/Periapsis/Scripts/PartLoader.cs`,
`unity/Assets/Periapsis/Scripts/PartRegistry.cs`,
`unity/Assets/Periapsis/Scripts/VesselEditor/VesselEditorController.cs`.

- The **loader** creates `PartRegistry`, marks it `DontDestroyOnLoad`, and sets its GameData path. No
  scene owns this today: `DemoFreePlayHost.EnsureServices` creates one if missing while
  `VesselEditorController.Start` (L100–117) reads `PartRegistry.Instance` and **silently no-ops when it
  is null**. Fix that no-op to at minimum log, so a missing registry stops being invisible.
- **Worker phase**, on block 5's scheduler: per part, resolve the model path from the index, then ensure
  the mesh and texture blobs exist on disk. **Measured correction to this plan's earlier reasoning:**
  the runtime part-texture mix in the reference install is ~**82 DDS to 2 PNG**, and DDS is excluded
  from the blob cache by design (already block-compressed; load is a header parse plus a raw
  upload). So part *texture* work is not the bottleneck and block 7 is not the performance
  prerequisite this doc originally claimed. Put the worker effort into the `.mu` parse and the
  mesh cache, which is where the cost actually is — opening one craft in the editor took the mesh
  cache from 1 to 74 entries, so that path demonstrably works. `.mu` parsing via `MuMeshExtractor` is pure `data/` code and
  threads cleanly. **Nothing on these threads may touch a `UnityEngine` type, including `Debug.Log`.**
- **Main-thread phase**: call `PartLoader.LoadPart` per part under a **per-frame millisecond budget**.
  Caches are warm, so this is construction only. Budget in **milliseconds, not item count** —
  construction cost varies by an order of magnitude across the 516 parts, so a count either crawls or
  freezes the bar.
- **Do not restructure `LoadPart`.** Splitting it into decode/construct stages is Future Enhancement 2,
  deliberately out of scope. It stays synchronous and main-thread, and remains the lazy fallback for
  anything the warm phase missed.
- Report templates resident at hand-off over 516, naming any part that failed.
- **Verification item, not delegable:** open a saved craft in the editor and confirm it is fully
  textured on its first paint. Before this block, a saved craft rendered cyan for a moment and
  then resolved as textures bound. Warm templates should mean no cyan frame at all. If cyan still
  appears, the cause is not lazy loading but a material built with no texture and updated only by
  a later trigger — say so rather than assuming preloading fixed it.

---

## Block 9 — Preview pre-render and relocation (depends on 8)

**Modify**: `unity/Assets/Periapsis/Scripts/VesselEditor/PartPreviewRenderer.cs`,
`unity/Assets/Periapsis/Scripts/VesselEditor/PartCatalogueUI.cs`,
`unity/Assets/Periapsis/Scripts/LoadingSceneManager.cs`.

**Do the shared constant first.** `PartCatalogueUI.cs:800` asks for **130**; `RenderPreview`'s default
(`PartPreviewRenderer.cs:54`) is **128**; the disk cache invalidates on size mismatch (L70–79). Pre-render
at the wrong size and the catalogue discards every entry and re-renders — the block achieves nothing.
One constant, both call sites.

- Add a loader-driven entry point rendering every part's preview at the shared size, populating both the
  in-memory `_cache` and the on-disk preview PNGs.
- **Strictly one render in flight, main thread.** It is camera work and it mutates global
  `RenderSettings.ambientMode`/`ambientLight` non-reentrantly (L158–169). Same per-frame millisecond
  budget as block 8.
- The lazy path in `PartCatalogueUI` (`PreloadCategoryIfNeeded`,
  `PreloadCategoryPreviewsCoroutine`) **stays** as a fallback for any part with no cached preview. It
  stops being the normal case; it is not deleted.
- Layer-31 isolation must hold in the loading scene as it does in the editor scene, so that scene's
  canvas cannot appear in a thumbnail. Do not assume it — it is on the user's visual check list.
- This is the phase most likely to dominate a cold run (516 offscreen renders). Report its duration
  separately.

**Per-part failures must not abort the phase.** Block 1's `CacheLayout` **throws**
`ArgumentException` for a key containing a directory separator, a `..` segment, a rooted path, or a
character invalid in a filename. Part names come from arbitrary config files in the user's install,
mods included — no stock part name is affected (checked: none of the install's part names carry an
unsafe character), but a mod's could be. So the pre-render loop must catch per part, log the part name,
and continue to the next one. One odd name must never take down the whole preview phase, and the same
applies to the block 8 warm loop.

**Relocation**, the other half of this block: `PartPreviewRenderer` must resolve its directory through
block 1's `CacheLayout` (`previews/` under the cache root) instead of composing
`Application.dataPath/../PreviewCache` itself (L62–63). Reasons, both of which matter: consolidation,
and keeping rendered game content out of the repository tree, which this project's hard rule against
redistributing content makes more than a preference. **Leave the `.gitignore:58–59` entry in place** —
old checkouts still have the folder — and do **not** delete a user's existing `unity/PreviewCache/`
from code.

---

## Block 10 — Cache panel in settings — **MOVED to plan 032, not part of 030**

This block is **not implemented here and should not be implemented here.** The cache panel belongs with
the rest of the settings UI rather than bolted onto a loader plan, so it moved to
`docs/plans/032-settings-pane.md`, which owns the whole settings surface.

Nothing in blocks 1-9 depends on it: the cache root is discoverable by its `README.txt` and its path is
logged on every run. It is a convenience, not a prerequisite.

Its substance and the measured figures it needs are recorded in 032 — do not re-derive them.

---

## Acceptance criteria

Automated and self-verifiable:

- [ ] `dotnet test Periapsis.sln` passes with no pre-existing test disabled or weakened.
- [ ] Every cached artefact resolves under one root, in its own named subfolder; no path escapes the
      root; no file outside `CacheLayout` composes a cache path from string literals.
- [ ] `README.txt` written into the cache root on creation.
- [ ] `ClearCache()` empties every subfolder, previews included.
- [ ] Previews resolve under the cache root, not `Application.dataPath`; the `.gitignore` entry left in
      place; no code deletes a user's old `unity/PreviewCache/`.
- [ ] The cache root has one product segment and no company segment; it does not go through
      `Application.persistentDataPath`. `ProjectSettings.asset` is **not** modified.
- [ ] *(Settings cache panel moved to plan 032 — not an acceptance item for 030.)*
- [ ] Blob cache round-trips both `DecodedFormat` values byte-identically.
- [ ] Manifest lookup is O(1), on-disk JSON shape unchanged, old manifests still load.
- [ ] Manifest registration and lookup are safe from many concurrent worker threads; concurrent
      registration of distinct keys loses none of them.
- [ ] The manifest is not rewritten in full per registered entry.
- [ ] Manifest and blob writes are atomic (temp file in the same directory, then move/replace).
- [ ] Revision bump invalidates; truncated and garbage blobs are misses without throwing.
- [ ] Two entry names in one container hash differently; a container mtime change invalidates both.
- [ ] Fingerprint classifies added / removed / modified / merely-re-touched as four distinct cases.
- [ ] `PartConfigIndex`'s key set equals a full independent scan's over the reference corpus.
- [ ] Alternate-name (`.`→`_`) resolution matches current `FindPartConfig` behaviour.
- [ ] Index round-trips to disk; a fingerprint mismatch forces a rebuild, not a stale read.
- [ ] Decode uses a max-in-flight degree with no group boundary; a freed slot refills immediately.
- [ ] The degree derives from `Environment.ProcessorCount`, clamped and settable — no literal 4 or 8.
- [ ] One scheduler serves body-texture decode, index build, and part warm.
- [ ] All five hardcoded progress constants gone; decode progress is completed/total.
- [ ] Both `WaitForSeconds` fillers removed.
- [ ] Cold / changed / warm messages all present and distinguishable, with the changed case naming a
      count.
- [ ] Part-texture cache no longer round-trips through `EncodeToPNG`/`LoadImage`; the hit path is
      worker-readable.
- [ ] DDS and MBM exclusions preserved.
- [ ] One shared preview-size constant; both the 130 and the 128 gone.
- [ ] `PartLoader.LoadPart` not restructured.
- [ ] `FindPartConfig` and `ScanAvailableParts` still work with no pre-built index.
- [ ] No `UnityEngine` reference in any `data/` file; no `UnityEngine` call on any worker thread,
      `Debug.Log` included.
- [ ] `unity/Assets/**` compiles as C# 9.
- [ ] `unity/sync-plugins.ps1` run after the final `data/` change.

Measurements, **with denominators** — a bare number is not a result:

- [ ] Cold vs warm loading wall clock, both numbers, plus the machine's core count and chosen degree.
- [ ] Per-phase durations, cold and warm, so the dominant phase is known rather than assumed.
- [ ] Body textures served from cache, over total.
- [ ] Part textures served from the blob cache, over 632 PNG, with the 1,061 DDS exclusions counted
      separately.
- [ ] Config parses: 753 cold, 0 warm, against ~10⁴–10⁵ before.
- [ ] Part templates resident at hand-off, over 516, naming any failures.
- [ ] `PreviewCache` file count after one run, over 516, all at the shared size.
- [ ] Memory held by the 516 resident templates, as an absolute figure.
- [ ] Cache root contents after a full cold run: the resolved root path, plus per-subfolder file count
      and size.

## What you must NOT claim

**Do not report any in-Editor or visual behaviour as verified.** The Unity Editor cannot be driven from
this environment — `AGENTS.md` says so and says not to burn time retrying. The bar advancing, the
messages appearing, thumbnails looking right, categories expanding without a hitch, a mod install being
detected, the second launch being faster in practice, the cache folder being self-explanatory: all
of these are the user's to check. This
project's standing rule is that a claimed verification is a claim, not a result.

State plainly which criteria you verified by running something, which by reading code, and which are
outstanding for the user.

## Stop before committing

Leave the working tree dirty on branch `loader-cache-and-prewarm`. Do not commit, merge, or push. Report
what you did, the measurements above, and anything you could not complete.
