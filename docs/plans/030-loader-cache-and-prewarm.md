# 030-loader-cache-and-prewarm.md — Pre-warm everything in the loader, cache it to disk, and thread what can be threaded

## Goal

The loading scene becomes the only place the game does slow work. On a fresh install it takes a while
and **says so** — the player is told, on screen, that this happens once and recurs only when the parts
on disk change, such as after installing a mod. On every run after that it is fast, because everything
expensive has been converted once and written to disk in a form that can be read back on a worker
thread. Once loading finishes, play is smooth: no hitch when the tanks category is expanded for the
first time, no hitch when an unfamiliar part first appears in flight. Every phase that can run on
several cores does, sized to the machine, and the progress bar tells the truth throughout.

Loading time is explicitly allowed to increase in exchange for that. This is the same bargain the
original game makes, and on current hardware with the work threaded and cached it should be a better
one.

## Problem

Nothing is pre-warmed, one of the two caches that exists barely earns its name, and the phase that
dominates loading runs at a fraction of the parallelism it appears to.

### 1. Converted body textures are discarded at exit

`BodyTextureLoader` (`unity/Assets/Periapsis/Scripts/BodyTextureLoader.cs`) extracts body textures from
the install's own Unity resource containers — `EnsureCatalog` (L30–52) builds a
`Periapsis.Data.Scene.BodyTextureCatalog` over `KSP_x64_Data`, **3.5 GB** in the reference install —
and `ReadDecoded` yields a `DecodedTexture` (`data/Scene/BodyTextureCatalog.cs:234`) holding raw
block-compressed bytes or software-decoded RGBA32 (BC4/BC7 via `data/Scene/BlockDecoders.cs`). The
result lives only in memory (`_cache`, `_preheatCache`); `Reset()` (L156–166) destroys it. Every run
repeats the container walk and the block decode.

### 2. The decode phase is batch-and-wait, so cores idle

`LoadingSceneManager.RunDecodingBatches` (`unity/Assets/Periapsis/Scripts/LoadingSceneManager.cs:79–104`)
slices the texture list into groups of `BatchSize = 8` (L81), launches one unthrottled `Task.Run` per
name via `BodyTextureLoader.PreheatTextures` (`BodyTextureLoader.cs:104–129`), then
`yield return new WaitUntil(...)` until **every** task in the group finishes before starting the next.

Body textures differ by more than an order of magnitude in size, so each group costs as much as its
slowest member while up to seven threads wait. Peak parallelism is 8; average is far lower. The degree
is also a literal unrelated to the machine's core count.

Same method, second defect: `UpdateProgress(0.1f, …)` (L90) passes the constant `0.1` for every group,
so the bar sits frozen at 10% through the longest phase while only the "(N remaining)" text moves. All
five progress values in the file are hand-picked constants (0, 0.1, 0.85, 0.9, 1.0) with no relation to
the work behind them.

### 3. Part lookup rescans the entire install, per part, and the scan result is never kept

`PartLoader.FindPartConfig` (`unity/Assets/Periapsis/Scripts/PartLoader.cs:579–610`) has no index. Per
part load it recursively enumerates every `*.cfg` under `GameData` and fully parses each through
`ConfigParser.ParseFile` + `PartCatalogue.FromConfigFile` until it matches.

The reference install has **753 `.cfg` files**, **516 `PART` nodes**, and **702 `.mu` models**.
*(An earlier draft of this plan said 121 `PART` nodes. That was wrong: most part `.cfg` files begin
with a UTF-8 BOM immediately before the `PART` token, so a `^\s*PART` grep matches only the
BOM-less minority. The 516 figure is the index's key set, and it agrees with an independent
`ConfigParser` + `PartCatalogue` scan over the same tree. Count parts with a parser, not a grep.)* Loading
all 516 parts therefore costs on the order of **10⁴–10⁵ full config parses** where 753 would do.
`PartRegistry.ScanAvailableParts` (`PartRegistry.cs:210–249`) then performs a *second* independent full
scan for names alone, accumulating with `_availableParts.Contains(partName)` — a linear list scan inside
the loop, quadratic in part count. Neither result survives the process.

### 4. Part loading is lazy, so the cost lands during play

Nothing loads a part until something needs it. The first expansion of a large catalogue category — the
tanks section is the worst case — pays, per part, a full install rescan, a `.mu` parse, a texture decode,
Unity object construction, and an offscreen preview render. `PartCatalogueUI` spreads this at **one part
per frame** (`PartCatalogueUI.cs:487–495`, deliberate — a whole category in one frame would stall the
click), which distributes the stall rather than removing it. In flight the same cost lands whenever a
part first appears, via `PartVesselRenderer.TryLoadPartClone` (`PartVesselRenderer.cs:732–741`).

The preview disk cache does work — `PartPreviewRenderer` (`VesselEditor/PartPreviewRenderer.cs:54–205`)
keeps an in-memory dictionary plus `PreviewCache/<partName>.png`, so a category is slow once and quick
afterwards. That is the behaviour to generalise, not to replace.

But it has a latent defect that would defeat pre-rendering: the disk entry is rejected on size mismatch
(L70–79), and the catalogue asks for **130** px (`PartCatalogueUI.cs:800`) while `RenderPreview`'s
default is **128** (L54). Any call site taking the default writes an entry the catalogue discards.

### 5. The part-texture cache caches PNGs as PNGs

This is the finding that reshapes the plan. `TextureLoader.LoadTextures` (`TextureLoader.cs:219–289`)
consults `CacheManager`, and on a miss caches via `TextureCache.SaveTexture`
(`unity/Assets/Periapsis/Scripts/Cache/TextureCache.cs:14`) — which calls `texture.EncodeToPNG()`.
`TextureCache.LoadTexture` (L46) reads it back with `texture.LoadImage(pngData)`.

So for the 632 PNG textures in the install, the cache stores a PNG and reads it back by decoding a PNG.
It saves the `TextureResolver` extension search and nothing else — the decode, the dominant cost, is
paid on every hit. Worse, both `EncodeToPNG` and `LoadImage` are `UnityEngine` main-thread APIs, so this
cache **cannot be read on a worker thread**, which blocks any attempt to thread part texture loading.

DDS (1,061 files) and MBM are excluded from caching outright (L269–281, "already compressed"). For DDS
that reasoning is sound as far as it goes. MBM is moot — the install has exactly **2** `.mbm` files, so
nothing there is worth engineering.

### 6. Nothing detects that the parts on disk changed

There is no fingerprint of the `GameData` tree. `CacheManager.GenerateCacheKey`
(`data/Cache/CacheManager.cs:57`) keys per source file on path + mtime, which correctly invalidates a
*changed* file, but nothing anywhere notices a *new* or *removed* part. So there is no basis for telling
the player whether this run will be slow, and no basis for a persisted index to know it is still valid.

`ContentRootService.Reload()` compounds this: it clears the disk `CacheManager` when the install path
changes but never calls `BodyTextureLoader.Reset()` or `TextureLoader.ClearPool()`, so in-memory
textures from the previous install survive the switch.

### 7. The cache manifest is single-threaded, O(n) per lookup, and rewritten in full per entry

Found while reviewing block 2's implementation, and it blocks the parallel phases this plan is built
around. `CacheManifest` (`data/Cache/CacheManifest.cs`) stores entries in a `List<CacheEntry>`:

- `GetEntry(key)` is `Entries.FirstOrDefault(e => e.Key == key)` — a **linear scan**, called by every
  `IsMeshCached`/`IsTextureCached`/`Is*BlobCached`. `AddOrUpdate` scans, removes and appends, also
  linear. Across thousands of entries and thousands of lookups that is quadratic.
- Every `Register*` method calls `SaveManifest()`, which serialises and writes **the entire manifest**
  to disk. Warming 516 parts and their textures means hundreds of full-file rewrites.
- There is no synchronisation anywhere. `List<T>` mutated concurrently loses entries or throws, and two
  threads writing the manifest file at once truncate or corrupt it.

None of this matters today because every caller is single-threaded and the caches are small. Sections B
and E put registration on worker threads by design, at which point a corrupt manifest presents as a
permanent cache miss — the cache silently stops working and every run stays slow, which is the exact
failure this plan exists to prevent, arriving in a form that looks like the feature simply not working.

A related defect in the same area: blob and manifest writes are not atomic. `FileMode.Create` truncates
in place, so a write interrupted by a crash — or two warmers racing on a texture file shared by many
parts, which is the normal case for the install's 1,061 `.dds` files — leaves a partial file on disk.
A partial blob reads back as a miss, so nothing is misread, but the entry is then re-decoded on **every
future run** rather than once.

### 8. Cached files are scattered across two unrelated trees, one of them unidentifiable

There is no single cache location. There are two, and neither is discoverable:

- **Meshes, part textures and the manifest** go to `UnityCachePathProvider.GetCacheRootPath()`
  (`unity/Assets/Periapsis/Scripts/ContentRootService.cs:100`) —
  `Application.persistentDataPath/PeriapsisCache`, with `meshes/` and `textures/` subdirectories and
  `cache.manifest.json` at its root (`data/Cache/CacheManager.cs:13–15`).

  `Application.persistentDataPath` is the problem. Unity composes it as
  `AppData/LocalLow/<companyName>/<productName>` on Windows, with equivalents elsewhere — **the company
  segment is unconditional and cannot be omitted.** This project has no company, and the setting is
  still Unity's placeholder (`companyName: DefaultCompany`, `productName: unity`,
  `unity/ProjectSettings/ProjectSettings.asset:15–16`), so the cache currently lives under
  `AppData/LocalLow/DefaultCompany/unity/PeriapsisCache` — buried two levels deep behind two names that
  identify nothing. A player asked to clear their cache could not reasonably find it, and a developer
  looking at that folder could not tell which project wrote it.
- **Rendered previews** go somewhere else entirely:
  `Application.dataPath/../PreviewCache/<partName>.png`
  (`VesselEditor/PartPreviewRenderer.cs:62–63`) — which is `unity/PreviewCache/` in the Editor, and a
  sibling of the executable in a build. It is inside the repository tree, gitignored specifically
  because it holds rendered game content that must never be redistributed (`.gitignore:58–59`).

This plan adds three more cached artefacts (body-texture blobs, part-texture blobs, the persisted part
index) plus the fingerprint. Adding them to an undiscoverable split layout would compound the problem
rather than inherit it.

Two secondary consequences of the split worth naming: `CacheManager.ClearCache()`
(`data/Cache/CacheManager.cs:169`) can only reach its own root, so it cannot clear previews at all; and
`CacheManager.GetStatistics()` (L184) already computes counts and total size that nothing surfaces to
the player.

### Why this matters

| | Now | After |
|---|---|---|
| Second and later starts | Re-walk 3.5 GB of containers, re-decode every body texture | Raw blobs read from disk on worker threads |
| Decode parallelism | 8 at peak, idling at each group boundary, unrelated to core count | Core-count-sized, continuously saturated |
| Progress bar during decode | Frozen at 10% | Advances per completed item |
| Config parses to load all parts | ~10⁴–10⁵, twice over, discarded at exit | 753 once, persisted and reused |
| First expansion of the tanks category | Rescan + parse + decode + construct + render per part, one per frame | Already warm; nothing to do |
| Part-texture cache hit (PNG) | Full PNG decode, main thread only | Raw blob upload, readable on a worker |
| First appearance of a part in flight | Full cold load on that frame | Resident in `PartRegistry` |
| Player's understanding of a slow run | None | Told it happens once, and why it would recur |
| Where cached files live | Two unrelated trees, one at `AppData/LocalLow/DefaultCompany/unity/` | One product-named root, one labelled subfolder per artefact kind, path shown in settings |

## Solution

Six changes. The organising principle: **convert once, store it in a form a worker thread can read
back, and do all of it before the player has control.**

### A. One cache root, one labelled subfolder per artefact kind

Everything this project caches goes under a single root, in a subfolder named for what it holds, so that
opening the folder tells you what is in it. `ICachePathProvider`
(`data/Cache/ICachePathProvider.cs:13`) is already the single seam for this — it just has one consumer
today and a second cache that bypasses it entirely.

Layout:

```
<cache root>/
  README.txt                  what this folder is, which project wrote it, safe to delete
  cache.manifest.json         existing manifest — index of every entry below
  fingerprint.json            install fingerprint (section C)
  meshes/                     converted .mu meshes (existing location, unchanged)
  textures/bodies/            decoded celestial-body texture blobs (section B)
  textures/parts/             decoded part texture blobs (section B)
  index/                      persisted part config index (section D)
  previews/                   rendered catalogue thumbnails (moved out of unity/PreviewCache)
```

`textures/` gains the `bodies/`/`parts/` split rather than pooling them, because they are keyed
differently — body entries by container-plus-name, part entries by source file — and because a
diagnostic question is almost always about one or the other. The existing `meshes/` and `textures/`
subdirectory constants stay as they are; `textures/` simply gains children.

Three changes make the root itself discoverable.

**The root becomes product-named, with no company segment.** Stop deriving it from
`Application.persistentDataPath`, which forces a `<company>/<product>` pair. There is no company to
name, so the path should not have a slot for one. The Unity `ICachePathProvider` implementation instead
composes the root from the platform's cache-or-app-data base plus **one** segment — the product name:

| Platform | Root |
|---|---|
| Windows | `%LOCALAPPDATA%\Periapsis\Cache` |
| macOS | `~/Library/Caches/Periapsis` |
| Linux | `$XDG_CACHE_HOME/Periapsis`, falling back to `~/.cache/Periapsis` |

One product-name constant, used once. `ICachePathProvider`
(`data/Cache/ICachePathProvider.cs:13`) is already the seam for exactly this, so the change is confined
to its Unity implementation and nothing above it needs to know.

Note this moves the cache root, orphaning any existing cache — harmless, since every entry is
reconstructible by definition, but it means the first run after this change is a cold one. That is
precisely what section C's message exists to explain.

The placeholder `companyName`/`productName` in `ProjectSettings.asset` no longer affect the cache once
the root stops going through `persistentDataPath`, so fixing them is **not** part of this work. They do
still govern Unity-managed paths this plan does not touch (the PlayerPrefs registry key, player log
location), so `DefaultCompany` is worth correcting eventually — listed as a follow-up, not a step here.

**A `README.txt` in the root**, written on creation, saying which project wrote the folder, what each
subfolder holds, and that deleting any of it is safe and costs only a slow next start. This is the
cheapest possible answer to "no idea what these are", and it answers it at the point of confusion
rather than in documentation nobody has open.

**The path shown in the settings UI**, together with the total size and entry counts that
`CacheManager.GetStatistics()` already computes and nothing displays, and a button to clear it. That
turns "where is my cache" into a question the game answers about itself.

Move previews under this root as part of the work. Beyond consolidation there is a second reason:
`unity/PreviewCache/` sits inside the repository tree holding rendered game content, gitignored
precisely so it is never redistributed (`.gitignore:58–59`). Keeping game-derived pixels out of the repo
tree entirely is a stronger guarantee than an ignore rule, given this project's hard rule against
redistributing content. The `.gitignore` entry stays regardless, since old checkouts will still have the
folder.

`ClearCache()` must then cover every subfolder including previews — today it can only reach its own root,
so previews survive a clear — and `PartPreviewRenderer` must consult the provider instead of computing
its own path from `Application.dataPath`.

### B. One raw-blob texture cache, worker-readable, for body *and* part textures

`DecodedTexture` is already engine-neutral and lives in `data/`: pixel bytes, dimensions, a
`DecodedFormat` discriminator (`RawBlockData` or `RGBA32`), and the source format id. That is exactly
enough to serialise, and it is the right target format for both texture sources — a hit is then a file
read plus a `LoadRawTextureData` upload, with no decode and no Unity call until the main-thread apply
step.

Add a decoded-texture blob cache in `data/Cache/`. An entry is self-describing: magic bytes, a
**format-revision integer**, width, height, both format enums, payload length, payload. The revision
integer is load-bearing — it is what lets a later change to the block decoders invalidate every existing
entry instead of silently serving wrongly-decoded pixels.

Use it in two places:

- **Body textures**, which have no per-texture source file. Their key derives from the container file's
  path and modification time **plus** the texture's name within it, so patching a container invalidates
  everything that came out of it and nothing else.
- **Part textures**, replacing the PNG round-trip of problem 5. Keyed on the source file as today via
  `GenerateCacheKey`. This is what makes threading part texture loading possible at all, so it is a
  prerequisite for section E rather than an optimisation beside it.

Decoding a PNG into that blob still needs a decoder. Unity's `ImageConversion.LoadImage` is main-thread
only, so the **first** conversion of a PNG stays on the main thread; every subsequent run reads the blob
on a worker. That asymmetry is acceptable and worth stating plainly: run 1 is main-thread-bound for PNG
part textures, runs 2+ are not. A managed PNG decoder in `data/` would remove even that, and is listed
as a follow-up rather than smuggled into this plan.

DDS stays uncached — it is already block-compressed and its load is a header parse plus a raw upload.
MBM stays uncached, on the evidence: 2 files.

Two limits to accept rather than engineer around: a corrupt or truncated entry is a **miss** and is
re-converted, never repaired and never trusted; and a cache write failure is logged and ignored, because
a cache must never be able to prevent loading.

### C. Install fingerprint, and telling the player what is happening

Add a fingerprint of the `GameData` tree — a cheap directory walk collecting each `.cfg` and `.mu` file's
relative path, size and modification time, reduced to a hash, alongside the file count. This walk is
metadata only: no file is opened, so it is fast even on a slow disk, and it is the one thing that must
happen before the loader can say anything about how long the run will take.

It answers three questions nothing can answer today:

1. **Is the persisted index still valid?** (section D)
2. **Will this run be slow?** — compare the fingerprint against the one stored with the cache.
3. **What changed?** — a differing fingerprint with a differing file count means parts were added or
   removed; the same count with a different hash means parts were modified.

That drives the on-screen message, which is a stated requirement of this work and not decoration. Three
cases, each phrased so the player knows whether to expect it again:

- **First run / no cache**: say that parts are being converted and prepared, that this happens once, and
  that it will be much faster next time.
- **New or changed parts detected**: say that new parts were found — the mod-install case — and name the
  count, so the wait is attributable to something the player did.
- **Warm**: no such message; the run is fast and needs no explanation.

The message belongs in the same status line the phases already write to, and must be legible for long
enough to read — which the current fixed `WaitForSeconds` fillers accidentally provide and the new,
genuinely long phases will provide honestly.

### D. Persist the part index

Build the name → (config, file path) index once, on worker threads, and **write it to disk** keyed on
the fingerprint from section C. Parsing 753 config files is embarrassingly parallel and pure data work.

On a run whose fingerprint matches, the index is deserialised instead of rebuilt, so run 2 skips the
753-file parse entirely. On a mismatch it is rebuilt from scratch — deliberately not incrementally.
Incremental invalidation of a config index is a correctness risk (config patching means one file can
affect another's parts) far out of proportion to the seconds it saves, and a rebuild is exactly the case
the section C message exists to explain.

The index must reproduce `FindPartConfig`'s semantics, including the `.` → `_` alternate-name form
(`PartLoader.cs:585`) and nested `PART` nodes. Both existing scanners then consume it:
`FindPartConfig` becomes a dictionary lookup, and `ScanAvailableParts` returns its key set, which also
disposes of the quadratic `Contains`. Both must keep working when no index exists — a scene entered
directly in the Unity Editor never passes through the loading scene — by building one on demand. That
fallback is what keeps this from making the Editor workflow worse.

### E. Pre-warm every part, threading the part that can be threaded

The loader creates `PartRegistry`, marks it `DontDestroyOnLoad`, sets its GameData path, and loads all
516 templates before handing off. Today no scene owns this: `DemoFreePlayHost.EnsureServices` creates
one if missing, while `VesselEditorController.Start` (L100–117) reads `PartRegistry.Instance` and
**silently does nothing when it is null**. Loader ownership removes the asymmetry, and that silent
no-op gets fixed regardless.

`PartLoader.LoadPart` is one synchronous main-thread call mixing file I/O, `.mu` parsing, texture
decoding and Unity object construction. Rather than restructure it — it is the most load-bearing
function in the part pipeline — add a **parallel warm path beside it** that shares its resolution logic:

- **Worker threads**: for each part, resolve the model path from the index, then ensure the mesh and
  texture blobs exist on disk. `.mu` parsing (`Periapsis.Data.Model.MuMeshExtractor`) is pure `data/`
  code and threads cleanly. Texture conversion threads on runs 2+ via section B; PNG first-conversion
  stays main-thread as noted there. Nothing on these threads may touch a `UnityEngine` type — not even
  `Debug.Log`.
- **Main thread**: call `PartLoader.LoadPart` per part under a **per-frame millisecond budget**. Every
  call now hits warm caches, so this is construction only. The budget is in milliseconds, not items:
  part construction cost varies by an order of magnitude across the 516 parts, so a per-frame count
  either crawls or freezes the bar.

`LoadPart` itself is unchanged, and remains the lazy fallback for anything the warm phase missed.

On the question of whether to preload at all rather than caching lazily as the original does: preload,
for the reason given — a cold lazy cache puts disk latency and decode cost inside the interaction, and
on a slow disk that is exactly where it hurts most. The loader is where a player expects to wait. The
disk caches make it cheap after the first run either way; preloading additionally makes the *first*
run's cost land somewhere the player has been told about.

### F. Pre-render every preview

With templates warm, the loader renders all previews at one shared size, populating both the in-memory
dictionary and the `PreviewCache` PNGs. The existing two-level cache then serves every future run, and
the editor's lazy path stays as a fallback for anything missing — it just stops being the normal case.

Three constraints:

- **One preview size.** A single shared constant replaces the 130 at `PartCatalogueUI.cs:800` and the
  128 default at `PartPreviewRenderer.cs:54`. Without this the loader writes entries the catalogue
  rejects on size and the whole phase accomplishes nothing.
- **Strictly serial, main thread.** It is camera work, and it mutates global
  `RenderSettings.ambientMode`/`ambientLight` non-reentrantly (L158–169). Exactly one render in flight,
  under the same per-frame millisecond budget as D.
- **Isolation must hold in the loading scene.** The temporary camera renders only layer 31 and the clone
  is moved onto it, so the loading scene's own canvas should not appear in a thumbnail — but "should"
  is not evidence, and it is on the visual-check list.

Previews are the phase most likely to dominate a cold run (516 offscreen renders). If the measurement
says it does, the honest lever is priority ordering, not silent deferral — see follow-ups.

### G. Rolling scheduler and honest progress

Replace batch-and-wait with a pump that keeps a fixed number of tasks **in flight**: each frame, retire
completed tasks and launch replacements until the in-flight count reaches the degree. A freed slot
refills immediately; there are no group boundaries. Faulted tasks are logged and counted and must not
stall the pump.

The knob is a **max-in-flight degree**, defaulted from `Environment.ProcessorCount` and clamped to a
sane range, settable for measurement. The decode is CPU-bound block decoding with file reads, so core
count is the honest basis — as agreed, and it is what makes the degree correct on a machine that is not
this one.

One scheduler serves every parallel phase: body-texture decode, config-index build, and part warm.

Progress becomes real. The scheduler knows completed-vs-total, so each phase reports a genuine
fraction, and `UpdateProgress` generalises into a weighted-phase model where each phase declares a share
of the bar and reports 0–1 within it. Without that, adding four new phases means re-picking magic
constants by hand — and the new phases are the long ones. The two `WaitForSeconds` fillers (0.3 s at
L114, 0.5 s at L125) pace nothing real and go away; the section C message needs legible on-screen time,
which real work now supplies.

### Loading sequence after this work

Fingerprint `GameData` → decide warm/cold/changed and show the section C message → load or build the
part index (parallel) → decode body textures (parallel, cache-aware) → apply body textures (main
thread) → warm part blobs (parallel) → construct part templates (main thread, budgeted) → render
previews (main thread, budgeted) → navball → hand off.

The fingerprint is first because everything else depends on knowing whether the caches are valid. Body
textures precede parts because `WorldScene` cannot render without them.

## File Changes Summary

| File | Change | Rationale |
|------|--------|-----------|
| `data/Cache/CacheLayout.cs` | New | The one place subfolder names live; creates the root and writes `README.txt` |
| `unity/Assets/Periapsis/Scripts/ContentRootService.cs` (`UnityCachePathProvider`) | Modify | Root from a platform base + product name only — no company segment, no `persistentDataPath` |
| `data/Cache/DecodedTextureCache.cs` | New | Raw-blob serialise/deserialise of `DecodedTexture`; revision-stamped; corrupt entry = miss |
| `data/Cache/CacheManager.cs` | Modify | Key derivation for a named entry within a container; blob-cache paths via `CacheLayout`; `ClearCache` covers every subfolder incl. previews |
| `data/Cache/InstallFingerprint.cs` | New | Metadata-only `GameData` walk → hash + file count; compare, and classify cold/changed/warm |
| `data/Parts/PartConfigIndex.cs` | New | One-pass name → (config, path) index incl. `.`→`_` alternates; serialise/deserialise keyed on fingerprint |
| `unity/Assets/Periapsis/Scripts/BodyTextureLoader.cs` | Modify | Per-name preheat entry point; consult/populate the blob cache on workers |
| `unity/Assets/Periapsis/Scripts/TextureLoader.cs` | Modify | Blob cache instead of the PNG round-trip; worker-readable hit path; keep DDS/MBM exclusions |
| `unity/Assets/Periapsis/Scripts/Cache/TextureCache.cs` | Modify | Retire the `EncodeToPNG`/`LoadImage` path, or reduce it to first-conversion only |
| `unity/Assets/Periapsis/Scripts/LoadingSceneManager.cs` | Modify | Rolling scheduler, weighted progress, fingerprint message, four new phases, drop the fillers |
| `unity/Assets/Periapsis/Scripts/PartLoader.cs` | Modify | `FindPartConfig` consumes the index with an on-demand fallback; expose a worker-side warm entry point |
| `unity/Assets/Periapsis/Scripts/PartRegistry.cs` | Modify | `ScanAvailableParts` from the index; pre-warm entry point; loader-created ownership |
| `unity/Assets/Periapsis/Scripts/ContentRootService.cs` | Modify | `Reload()` also resets in-memory body textures and the texture pool |
| `unity/Assets/Periapsis/Scripts/SettingsUI.cs` | Modify | Show the cache root path, `GetStatistics()` counts and size, and a clear button |
| `tests/Periapsis.Data.Tests/CacheLayoutTests.cs` | New | Root has exactly one product segment; every kind resolves in its own subfolder; no path escapes the root |
| `unity/Assets/Periapsis/Scripts/VesselEditor/PartPreviewRenderer.cs` | Modify | Shared preview-size constant; loader-driven entry point; previews written under the cache root, not `Application.dataPath` |
| `unity/Assets/Periapsis/Scripts/VesselEditor/PartCatalogueUI.cs` | Modify | Shared size constant; lazy path becomes fallback-only |
| `unity/Assets/Periapsis/Scripts/VesselEditor/VesselEditorController.cs` | Modify | Stop silently no-opping on a null `PartRegistry` |
| `tests/Periapsis.Data.Tests/DecodedTextureCacheTests.cs` | New | Round-trip both formats; revision bump invalidates; corrupt/truncated = miss |
| `tests/Periapsis.Data.Tests/InstallFingerprintTests.cs` | New | Added/removed/modified/touched-only files classify correctly |
| `tests/Periapsis.Data.Tests/PartConfigIndexTests.cs` | New | Index equals an independent scan; alternates; round-trip; fingerprint mismatch rebuilds |
| `tests/Periapsis.Data.Tests/CacheManagerTests.cs` | Modify | Container+name keying: names differ, container mtime invalidates; `ClearCache` empties every subfolder |

No `sim/` changes — none of this is simulation (ADR-002).

## Implementation Order

1. **`CacheLayout` + the product-only root + the `README.txt` + `ClearCache` covering every
   subfolder**, with tests. Layout and paths are pure `data/`; the root's platform base is the one part
   that lives in the Unity provider. First, because every artefact added below has to be written
   somewhere, and retro-fitting a layout after five call sites exist is how the current split
   happened.
2. **`DecodedTextureCache` + container-and-name keying in `CacheManager`**, with tests. Pure `data/`,
   no Unity, independently verifiable.
3. **`InstallFingerprint`**, with tests. Also pure `data/`, and everything downstream depends on it.
4. **Wire the blob cache into `BodyTextureLoader`** — worker-side hit check before decode, write after.
   Add the per-name preheat entry point. Fix `Reload` staleness in `ContentRootService`.
5. **Rolling scheduler + weighted progress + the fingerprint message**, applied first to the existing
   decode phase only. **Measure and stop here.** Loading should already be visibly better, and the cost
   of everything after this becomes attributable.
6. **`PartConfigIndex`** with tests, persisted and fingerprint-keyed; then convert `FindPartConfig` and
   `ScanAvailableParts` to consume it, each keeping an on-demand fallback.
7. **Blob cache for part textures** in `TextureLoader`, retiring the PNG round-trip. This is the
   prerequisite for threading step 8, not an aside.
8. **Part warm phases**: loader-owned `PartRegistry`, worker-side blob warming, main-thread budgeted
   construction.
9. **Preview pre-render and relocation under the cache root**, shared size constant first — that
   ordering is what makes the phase useful at all.
10. **Settings-UI cache panel** — root path, counts, size, clear button. Last because it is the one
    piece that only reports on everything else.
11. **`dotnet test Periapsis.sln`, then `unity/sync-plugins.ps1`.** Steps 1, 2, 3 and 6 add `data/`
    types that Unity scripts reference, and Unity compiles against the plugin DLLs rather than the
    source. Skipping the resync presents as `CS0246` with no obvious cause.
12. **Hand to the user for in-Editor verification.** Nothing past the automated tests can be
    self-certified.

## Verification

**Unit tests** (`dotnet test Periapsis.sln`), each asserting against something the code under test does
not itself compute:

| Test intent | Independent basis |
|---|---|
| The root carries one product segment and no company segment | The resolved root's path segments below the platform base — asserted on the resolved path, not on the constant that built it |
| Every artefact kind lands in its own subfolder under one root | Each resolved path is under the root and under the expected subfolder; no path escapes the root — assert on the resolved paths, not on the constants that built them |
| `ClearCache` empties everything | After clearing a root populated with an entry of every kind, including a preview, no artefact file remains — previews are the case that currently survives a clear |
| Blob round-trip, `RawBlockData` and `RGBA32` | Byte equality of payload, dimensions and both format enums with the pre-write `DecodedTexture` |
| Revision bump invalidates | An entry written at revision *n* reads as a miss at *n+1* — not as stale pixels |
| Corrupt/truncated blob is a miss | No exception, no partial texture |
| Container+name keying | Two names in one container yield different keys; the container's mtime change invalidates both |
| Fingerprint classification | A tree with a file added, removed, modified, and one merely re-touched each classify correctly — four separate cases, not one |
| Index equals a scan | The index's key set equals what a full `EnumerateFiles` + `ConfigParser` + `PartCatalogue` scan finds over the same tree, with that scan run inside the test as the oracle |
| Alternate-name resolution | A `.`-form craft token resolves to its `_`-form part, matching current `FindPartConfig` |
| Index round-trip and invalidation | Deserialised index equals the built one; a fingerprint mismatch forces a rebuild rather than serving a stale index |

The index test is the one that matters most, and its independence is the point: it compares against what
the existing scan finds, not against a recomputation of the index's own logic. A test asserting that the
index contains what the index put there would measure nothing — this project has shipped exactly that
mistake before (`how-to-implement-a-plan.md`, "Review the seams").

**Measurements, reported with denominators.** A bare number is noise.

| Metric | Expectation |
|---|---|
| Cold vs warm loading wall clock | Both numbers, plus the scheduler degree and core count of the test machine |
| Body textures served from cache | All but run 1's, over the total |
| Part textures served from blob cache | Over 632 PNG + 1,061 DDS, with the DDS exclusion accounted for separately |
| Config parses to load all parts | 753 on a cold run, **0** on a warm one (index deserialised), against ~10⁴–10⁵ before |
| Part templates resident at hand-off | Over 516, naming any shortfall per part |
| Previews on disk after one run | Over 516, all at the shared size |
| Per-phase durations | Cold and warm, so the phase that actually dominates is known rather than assumed |
| Memory held by 516 resident templates | An absolute figure |
| Cache root contents after a full cold run | Per-subfolder file count and size, plus the resolved root path, so the layout can be eyeballed against the plan |

**In-Editor checks — the user's, and not delegable.** Every Unity-side defect in this project so far
was found by a human looking at the screen.

| Check | What failure looks like | Independent basis |
|---|---|---|
| Expand the tanks category, cold cache, after a full load | Any per-frame hitch, or a placeholder icon | A pre-warmed catalogue does no work; a hitch means the warm phase missed those parts |
| Expand every other category | Same | — |
| Thumbnail content | Loading-scene UI, another part, or wrong lighting in a thumbnail | Layer-31 isolation must hold in the loading scene as it does in the editor scene |
| First expand after a loader run | Icons re-rendering rather than appearing instantly | If the shared size constant took, the disk entries are accepted; a re-render means the sizes still disagree |
| Progress bar, cold run | Bar frozen while text changes | It must advance monotonically and continuously; the frozen bar is the visible symptom being fixed |
| Cold-run message | No message, or a message on a warm run | It must appear on run 1 and be readable long enough to read |
| Add a part folder to `GameData`, relaunch | Message absent, or the new part missing from the catalogue | The fingerprint's file count changed, so the changed-parts message must fire and name the count |
| Relaunch unchanged | Slow again, or the changed-parts message reappearing | The fingerprint matched, so it must be warm and silent |
| Delete the whole cache, relaunch | Any error | A cold cache is the normal first-run case, not an error case |
| Change install path in settings, reload | Textures from the previous install still showing | The `Reload` staleness fix |
| Fly a craft, place unfamiliar parts | Hitch on a part's first appearance | Warm templates mean first appearance costs nothing |
| The cache path shown in settings | A company segment, `DefaultCompany`, or `LocalLow` in it | It should read as one product-named folder, since there is no company to name |
| Open the cache folder from the path the settings UI shows | Files outside the named subfolders, an unexplained folder, or a missing `README.txt` | The folder should be self-explanatory to someone who has never read this plan — that is the whole point of the change |
| Clear the cache from settings, relaunch | Any error, or a preview surviving the clear | A cleared cache is the cold case, which must already work |
| Confirm no cache files remain under `unity/` | A repopulated `unity/PreviewCache/` | Rendered game content must not sit in the repo tree |

**Regression checks**: enter `WorldScene` and the vessel editor directly in the Editor, bypassing the
loading scene — both must still work through the on-demand fallbacks, which is the entire reason those
fallbacks exist. Body and terrain rendering, craft save/load, and launch-to-flight unaffected.

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---|---|---|
| A stale or wrongly-decoded cache entry — worse than any slowness, because it is silent | **High** | Revision-stamped blobs, keys carrying container mtime, fingerprint-keyed index, corrupt entries treated as misses. Never repair, never trust |
| Cold-run loading time becomes unacceptably long — 516 preview renders plus 516 template constructions is real work | **High** | Accepted in exchange for smooth play, and explained on screen. Per-phase timings are a required measurement precisely so the dominant phase is known; step 4 is a measure-and-stop point so each half's cost is attributable. If previews dominate, the lever is priority ordering, not silent deferral |
| Fingerprint misses a change and serves a stale index — a part that exists but cannot be found | **High** | Path, size and mtime per `.cfg`/`.mu`, plus file count; four separate classification tests. A mismatch always forces a full rebuild, never an incremental patch |
| 516 resident templates hold meshes and textures for the whole session | Medium | Measure and report the figure. Templates were already effectively resident once visited; this changes *when*, not *whether*. If it proves too much, the phase needs a budget — decide on the measurement, not now |
| PNG first-conversion stays main-thread, so a cold run is partly serial regardless of core count | Medium | Stated openly rather than papered over; the blob cache means it happens once. A managed PNG decoder in `data/` is the follow-up that removes it |
| Retiring the PNG texture cache orphans existing cache entries | Low | The revision/format discriminator makes old entries misses; they are re-converted, not misread |
| Preview rendering in the loading scene picks up that scene's content | Medium | Layer-31 isolation should prevent it; explicitly on the visual-check list because "should" is not evidence |
| The 130/128 mismatch is missed, so pre-rendering silently achieves nothing | Medium | Shared constant lands *before* the pre-render phase, and "no re-render on first expand" is a named visual check |
| Main-thread budget mis-tuned: too small and loading crawls, too large and the bar stops painting | Medium | Budget in milliseconds, not item count — construction cost varies by an order of magnitude across parts |
| Index and `FindPartConfig` disagree on an edge case (nested `PART` nodes, duplicate names across mods) | Medium | The index test uses the existing scan as its oracle over the real corpus, which is where such a disagreement would surface |
| Scheduler degree behaves differently across machines | Low | Settable and clamped; every timing measurement reports the machine's degree and core count |
| Moving the root off `persistentDataPath` orphans existing caches and leaves a stray old folder behind | Low | Every entry is reconstructible by definition, so the cost is one cold run. Flag it on handover so it does not read as a regression; do not write migration code for a cache |
| The platform base is wrong or unwritable on a platform other than Windows | Low | Only Windows is exercised today; the macOS and Linux bases are conventional but unverified, and the provider is the single place to correct one |
| Previews move out of the repo tree while old checkouts still have `unity/PreviewCache/` | Low | The `.gitignore` entry stays. Do not delete a user's old folder from code |
| Stale plugin DLLs — new `data/` types invisible to Unity | Low, but has cost a round-trip before | `sync-plugins.ps1` is step 11, before any Editor verification |

## Future Enhancements

1. **A managed PNG decoder in `data/`**, removing the last main-thread-bound step of a cold run and
   letting part-texture first-conversion thread like everything else.
2. **Split `PartLoader.LoadPart`** into background-decode and main-thread-construct stages properly,
   instead of the parallel warm path beside it that this plan adds.
3. **Priority-ordered warming** — the catalogue's first category, then the rest in the background after
   hand-off, so the loader can return control earlier without giving up the pre-warm.
4. **Cache eviction.** This plan surfaces total size in the settings UI but nothing bounds cache
   growth, and it adds four new artefact kinds to the root.
5. **Cache the navball model.** `NavballAssets.EnsureLoaded` still parses a `.mu` synchronously on the
   main thread in the apply phase (`LoadingSceneManager.cs:117–119` documents the workaround it needs).
6. **Mip chains for body textures** instead of truncating to the base level — `BodyTextureLoader` passes
   `updateMipmaps: false` in every branch and discards trailing mip data.
7. **Weighted progress driven by the previous run's measured phase durations**, rather than declared
   shares.
8. **Replace the `DefaultCompany`/`unity` placeholders in `ProjectSettings.asset`.** No longer affects
   the cache once the root is product-named, but they still govern the PlayerPrefs registry key and the
   player log location.
