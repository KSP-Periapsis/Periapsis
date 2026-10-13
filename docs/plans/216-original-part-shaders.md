# 216-original-part-shaders.md — Parts render with the install's own compiled shaders

**Status:** DONE (2026-10-13). Parts render with the install's compiled shaders (243 loaded / 240 supported); editor `_Opacity` and heat tint wired. Deferred: old-format materials, `_BurnColor`/`_UnderwaterFogFactor`, live editor/reentry look, player picture, the `07` record.
**Branch:** `216-original-part-shaders`
**Spec:** `docs/27-compiled-shaders.md` (§4, §5, §7 normative). Owner position (27 §7): the original look is fine for now.

## Goal

Stock parts look the way they did in the original: the part materials render with the compiled shaders that ship in
the player's own install, instead of the generic `Standard` mapping. Editor translucency and reentry heating tint keep
working. Nothing from the install enters the repo or a build.

Scope is **parts only** (every material `MaterialBuilder` builds for a part or an editor part). Terrain, scaled space,
facilities and effect shaders are later plans.

## Problem

`unity/Assets/Periapsis/Scripts/MaterialBuilder.cs` maps every `.mu` material onto `Standard` (or two legacy built-ins)
by family. Only `_MainTex`, `_BumpMap`, `_Emissive`/`_EmissiveColor`, `_Color`, `_TintColor` and `_Cutoff` are honoured.
Specular colour, shininess, rim, spec maps and the four gameplay-state properties are dropped, so parts look flatter
than authored (27 §6.3).

The gameplay-state properties are **not set on `Standard` anywhere today** (searched: no `_Opacity`,
`_TemperatureColor`, `_BurnColor` or `_UnderwaterFogFactor` writes under `unity/`):
- editor translucency/tint is done by `VesselEditorController.SetRendererColour` writing `mat.color` and flipping
  `Standard` into Fade mode (`_Mode`);
- there is **no reentry tint** at all; heat shows only in `HeatIndicator` (HUD).

So item 5 of the brief becomes: route the editor's translucency to `_Opacity` on original-shader materials, and add a
small heat-tint presenter that writes `_TemperatureColor` from `DemoFreePlaySession.ThermalReadouts`.

## Solution

### A. Bundle builder — `data/Shaders/` (netstandard2.1, no UnityEngine)

A port of `docs/analysis-tools/shaderprobe` (project-authored, public container formats), restructured as a library:

- `UnityFsReader` — UnityFS header, blocks-info (none/LZ4/LZ4HC), data blocks (none/LZ4/**LZMA**), node slicing;
  and a minimal writer (format 6, one uncompressed block, one node), 27 §5 step 7.
- `Lz4Block` — the existing raw-block decoder from shaderprobe.
- `LzmaDecoder` — **decision: a project-authored LZMA decoder** written from the public LZMA format (range coder,
  literal/match/rep states). Reasons: no new DLL to ship into `unity/Assets/Periapsis/Plugins/` (the sync script and
  Unity both only know two DLLs), no third-party source to carry headers for, and it is ~300 lines. The untested
  engine-recompress route (27 §5) is rejected because it puts Unity API into the builder and stays [H].
  Falsification: the test project (net8.0 only) references the public-domain `LZMA-SDK` package and decodes the same
  install blocks with both decoders; bytes must be identical. The package never reaches `data/` or Unity.
- `SerializedFileReader` — header, type table with optional trees, object table, externals, ref types (27 §3.2); keeps
  each type entry's raw bytes. Can read **metadata only** from a stream (for the cheap cache-key path).
- `TypeTreeWalker` — reader that records PPtr positions and the inverse writer (27 §3.4).
- `CommonStringTable` — finds the shared string table by its signature in the install's engine binary (27 §3.3).
  Searched in `UnityPlayer.dll` (Windows), `UnityPlayer.so` (Linux), and the macOS app's `UnityPlayer.dylib`.
- `ShaderBundleBuilder` — 27 §5 steps 1–7 exactly: Shader type hash from a player file; template chosen by **hash
  match + AssetBundle tree**, smallest bundle first; every player-file Shader walked, **any object not consumed exactly
  throws**; packs **player-file shaders only** (never `squadcore.ksp` copies); new path IDs from 2, PPtrs re-pointed or
  nulled; AssetBundle object rewritten through its tree with project-chosen names (`periapsis_part_shaders`, keys
  `shaders/<id>`); SerializedFile v21; self-check read-back; UnityFS wrap with a CAB name from an MD5 of the
  project-chosen bundle name. Returns `byte[]` plus a report (counts, nulled/re-pointed PPtrs, template path).
  The compiled blob fields are copied as opaque bytes and never interpreted (27 §7).
- `ShaderBundleCache` — key = SHA-256 of: builder format version, the install's `buildID64.txt`/`buildID.txt` bytes
  (whichever exists; build id, 27 §5), the player Shader type hash, and size + mtime of each player file that carries
  shaders. File `<cacheRoot>/shaders/part-shaders-<key16>.bundle`; stale `part-shaders-*.bundle` files deleted when
  rebuilding. Cache root = the existing `UnityCachePathProvider` root (`%LOCALAPPDATA%\Periapsis\Cache` etc.), never
  inside the repo or a build. Writes via temp file + move.
- Player data folder found by looking for `*_Data/globalgamemanagers` under the install root (Windows/Linux layout)
  or `*.app/Contents/Resources/Data` (macOS layout), not by a fixed name.

### B. Unity — `PartShaderLibrary` (new, `unity/Assets/Periapsis/Scripts/PartShaderLibrary.cs`)

- `Prepare(installRoot, cacheRoot)` starts the cache build/lookup on a background task (no Unity API), so the loading
  scene can overlap it with the index/decode phases.
- `EnsureLoaded()` (main thread) waits for that task, `AssetBundle.LoadFromFile`, `LoadAllAssets<Shader>()`, builds
  `name → Shader` (first wins for the one duplicate name), logs `loaded / supported`, cold-vs-warm timing. Never calls
  `Shader.Find` for these (27 §4.4); they are not in `m_AlwaysIncludedShaders` and need not be.
- `TryGet(name, out Shader)` returns only `isSupported` shaders. Lazy: if `Prepare` was never called (a scene started
  directly in the Editor), the first lookup prepares synchronously from `ContentRootService`.
- Any failure (layout unknown, build error) logs once and leaves the dictionary empty: every material then takes the
  existing `Standard` path. That is the per-asset fallback, not a no-install mode.
- `LoadingSceneManager.RunPipeline` calls `Prepare`; the part-construction phase calls `EnsureLoaded` before the first
  `PartLoader.LoadPart`.

### C. `MaterialBuilder`

For each material with a `ShaderName` (format v4–5) found in the library and supported: `new Material(shader)`, then
**every** property from the record — textures (every slot, with scale/offset; `_BumpMap` gets the existing A/G repack
so the 2019-era unpack reads x = A), colours, scalars. A slot whose texture is missing logs and stays at the shader
default. Otherwise (no name — old-format v0–3 materials, `DepthMask`, unknown name, unsupported) the existing
`Standard` path runs unchanged, and the miss is logged once per shader name. `NavballAssets` opts out (its ball is
deliberately unlit; memory/`Navball.cs` §602), via an optional parameter.

Old-format (v0–3) materials have only a shader *index*, whose name mapping is [P] (`02` §7.2). They stay on
`Standard` in this plan; mapping them is a backlog stub.

### D. Gameplay-state properties

- **Editor** (`VesselEditorController.SetRendererColour`): for a material with `_Opacity` (original shaders), write
  `_Opacity = colour.a` and the tint into `_Color` RGB; skip the `Standard` Fade switch. `Standard` materials behave
  as today.
- **Reentry**: new `PartHeatTint` component, attached per part clone by `PartVesselRenderer` for the active vessel.
  Each frame it receives the part's temperature ratio (`ThermalReadouts`, matched by `PartInstanceId`) and writes
  `_TemperatureColor` through a `MaterialPropertyBlock`. Ramp (project-chosen, [H] against the original's look): zero
  below 50 % of the limit, then rising to a dull-red-to-orange glow with alpha up to 0.8 at the limit. Written only when
  the value changes. `_BurnColor` (ablation char) and `_UnderwaterFogFactor` (no water rendering yet) are set from the
  `.mu` record and left there; both are recorded as not yet driven.

### Platforms (ADR-015)

The shipped programs exist for **Direct3D 11 and OpenGL Core only** (27 §1.1). On **Metal (macOS)** and **Vulkan**
every original shader reports `isSupported = false`, so `TryGet` refuses it and every part material takes the
per-material `Standard` path. That is the explicit counterpart on those platforms, not a silent gap; the library logs
`0 supported (graphics API <name>)` so it is visible. The builder itself is platform-neutral (pure .NET) and locates
the engine binary per OS.

## File Changes Summary

| File | Change | Rationale |
|------|--------|-----------|
| `data/Shaders/LzmaDecoder.cs` | New | project-authored LZMA decode |
| `data/Shaders/UnityFs.cs` | New | UnityFS read + minimal write, and the LZ4 block decoder (port) |
| `data/Shaders/SerializedFile.cs` | New | SerializedFile reader, metadata-only mode (port) |
| `data/Shaders/TypeTree.cs` | New | type-tree walker/writer (port), skip mode, and the shared string table |
| `data/Shaders/InstallLayout.cs` | New | player data dir, engine binary, build id per OS |
| `data/Shaders/ShaderBundleBuilder.cs` | New | 27 §5 synthesiser |
| `data/Shaders/ShaderBundleCache.cs` | New | per-user cache keyed by build id + type hash |
| `tests/Periapsis.Data.Tests/ShaderBundleTests.cs` | New | synthetic + corpus-gated tests |
| `tests/Periapsis.Data.Tests/Periapsis.Data.Tests.csproj` | Modify | test-only `LZMA-SDK` reference (cross-check) |
| `unity/Assets/Periapsis/Scripts/PartShaderLibrary.cs` | New | load bundle, name dictionary |
| `unity/Assets/Periapsis/Scripts/PartHeatTint.cs` | New | `_TemperatureColor` from thermal state |
| `unity/Assets/Periapsis/Scripts/MaterialBuilder.cs` | Modify | original-shader path + generic property binding |
| `unity/Assets/Periapsis/Scripts/NavballAssets.cs` | Modify | opt out |
| `unity/Assets/Periapsis/Scripts/LoadingSceneManager.cs` | Modify | Prepare / LoadAsync |
| `unity/Assets/Periapsis/Scripts/ContentRootService.cs` | Modify | reset the library when the install path changes |
| `unity/Packages/manifest.json` | Modify | enable the built-in AssetBundle module (the API did not compile without it) |
| `unity/Assets/Periapsis/Scripts/PartVesselRenderer.cs` | Modify | attach and drive `PartHeatTint` |
| `unity/Assets/Periapsis/Scripts/VesselEditor/VesselEditorController.cs` | Modify | `_Opacity` route |
| `unity/Assets/Periapsis/Scripts/PeriapsisHarness.cs` | Modify | `ShaderLibraryReport`, timing, part-material census |
| `docs/27-compiled-shaders.md`, `docs/00-project-plan.md` §4.2, `docs/plans/backlog/` | Modify/New | results, §8.2, old-format stub |

## Implementation Order

1. `data/Shaders/` decoders and readers; tests: LZ4/LZMA round on synthetic data, LZMA cross-check against the SDK on
   the install's LZMA blocks, type-tree round-trip on every bundle object (corpus-gated).
2. `ShaderBundleBuilder` + `ShaderBundleCache`; corpus tests: 243 packed, 88 re-pointed, 219 nulled, template hash
   match, read-back exact, cache hit on second call, rebuild on key change. No bytes written into the repo (temp dir).
3. `unity/sync-plugins.ps1`; `PartShaderLibrary`; loading-scene hook.
4. `MaterialBuilder` original path; navball opt-out.
5. Editor `_Opacity`; `PartHeatTint` + renderer wiring.
6. Harness report; live check in the Editor; Windows player build check.
7. Docs: 27 §6/§8.2, 00-project-plan §4.2, backlog stub.

## Verification

- **Unit / corpus (`dotnet test Periapsis.sln`, two `Passed!` lines):** as in steps 1–2. Corpus tests keep the
  `KspCorpus.InstallRoot == null` early return. No fixture contains extracted bytes.
- **In-engine:** harness report prints **243 loaded / 240 supported**; part-material census shows how many part
  materials took the original path vs `Standard`, by reason.
- **Visual:** `probeCoreCube`, `smallCargoContainer`, `mk1pod_v2`, `MpoProbe` as in 27 §6.3 (spec map bound, no white
  wash-out; emissive window; cutout).
- **Gameplay-state:** editor parked-part tint shows translucency on original-shader parts; `SetPartTemperature` near the
  limit shows the heat tint.
- **Player build:** a Windows player build loads the bundle and reports the same counts (settles 27 §8.2).
- **Startup cost:** cold (cache build) and warm (cache hit) wall times, logged and recorded here and in 00 §4.2.

## Outcome

**Implemented as planned, with three changes found while doing it:**
1. **Shaders load on demand, not all at once.** Realising all 243 with `LoadAllAssets` took 9.6–11.5 s on the Editor's
   main thread. The cache now writes a name → container-key index beside the bundle
   (`part-shaders-<key>.bundle.index.tsv`), the bundle is opened asynchronously in the loading scene (7–16 ms), and
   `PartShaderLibrary.TryGet` realises a shader the first time a material asks for it. `PartShaderLibrary.LoadAll()` (harness:
   `ShaderLibraryReport(loadAll: true)`) still realises everything for the acceptance count.
2. **`_Opacity` needs the transparent render queue** (measured off-screen; docs/27 §6.5). The editor path sets queue 3000
   below opacity 1 and restores the shader's own at 1.
3. **Normal maps for the original shaders are repacked to (1, G, B, A)**, not the Standard path's (A, G, B, 1), so either
   engine unpack convention reads x = A, y = G without anyone inspecting which one the programs use.

**Numbers.**

| Check | Result |
|---|---|
| `dotnet test Periapsis.sln` | two `Passed!` lines: Data 805 (13 new), Sim 2286 |
| Builder | 243 shaders from 7 files, 88 PPtrs re-pointed, 219 nulled, template `KSPedia/kspedia_evaconstructionmode.ksp` (hash match), bundle 55,151,149 bytes |
| LZMA decoder vs reference SDK | 233 of 233 LZMA bundles, 2,229,769,525 bytes identical (full sweep once; the suite runs a 200 MB slice). Release speed ~80 MB/s, about twice the SDK |
| Type-tree round trip | 234 of 234 SerializedFiles, 59,355 of 59,355 objects (full sweep once; corrects 27 §3.4's label) |
| In-engine (Editor, D3D12) | **243 loaded / 240 supported** |
| Part materials (one load) | 126 of 207 on original shaders; 81 old-format → Standard (backlog stub) |
| Four parts (27 §6.3) | every named texture slot bound, `_SpecMap` included; off-screen render shows albedo, relief, emissive window, cutout flag, no white wash-out |
| Heat tint | `PartHeatTint.Apply(0.95)` renders the pod orange (off-screen) |
| Editor translucency | `_Opacity` 0.4 + queue 3000 shows the background through (off-screen) |
| Cache cold / warm | 2.9–6.8 s on a background thread (16 s in Debug tests before the skip-mode walker) / 40–140 ms |
| Windows player | D3D12 and `-force-d3d11`: bundle opens in 15–16 ms, part construction completes, no part shader unsupported. Rendering not captured from the player (screen capture got the desktop) |

**Not done / for the owner to check:**
- Editor translucency and the heat tint were checked off-screen with the real materials and components, not by clicking
  through the assembly building or a reentry. A live look is still needed.
- The Windows player's picture: open the build and look at a craft on the pad.
- `_BurnColor` and `_UnderwaterFogFactor` are not driven (no ablation char state, no water rendering).
- The `07` architecture record (27 §7: which claim the project makes) is not written; that is the owner's call.
