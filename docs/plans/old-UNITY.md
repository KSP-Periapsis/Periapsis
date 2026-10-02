# Unity integration & content root — plan

**Status:** complete (U0–U5 all done, confirmed 2026-08-16). This plan's own scope is closed. Presentation
work continued **after** this plan in `docs/plans/004`–`009` (solar lighting, scaled-space normal maps,
async loading scene, real per-body elevation/quadsphere terrain, bicubic terrain filtering, terrain
colour + water shader) and `docs/plans/007` (walking surface character) — none of that is tracked in this
file's own status table below; check those plans and `docs/00-project-plan.md` instead.  
**Related:** ADR-001–003, ADR-015 (`docs/07-architecture-decisions.md`), `docs/plans/old-SANDBOX.md` (free-play complete).

## Product model

| Piece | Who owns it |
|---|---|
| Periapsis engine + synthetic `content/` | We ship |
| Reference install (`GameData/`, …) | Player; **read-only** |
| Derived cache (meshes, tex imports, indexes) | User data dir; deletable |

**Default:** load stock/mod files **in place** from a user-selected install path (OpenMW-style *data path*).  
**Not default:** wholesale copy/extract of the install into Periapsis.

Optional **derived cache** only — never a second full content tree as source of truth.

Demo / free-play content works **without** an install (already true).

---

## Goals vs progress

### Free-play sandbox (closed)

| # | Goal | Status |
|---|---|---|
| F1 | Surface / pad spawn | **done** |
| F2 | Rails time warp | **done** |
| F3 | Decouple → free vessel | **done** |
| F4 | Multi-body free flight (moon SOI) | **done** |
| F5 | Session status telemetry | **done** |

See `docs/plans/old-SANDBOX.md`. Tests at close-out: 98 data + 261 sim ≈ **359**.

### Unity & stock-in-place (this plan)

| # | Goal | Why | Status |
|---|---|---|---|
| **U0** | Policy + plan docs (this file, ADR-015) | Lock content-root rules | **done** (docs) |
| **U1** | Content root service (engine-agnostic) | Path resolve, validate, settings, demo-only mode | **done** |
| **U2** | Thin Unity 6 host + sim adapter | Presentation only; demo free-play in editor/player | **done** |
| **U3** | First-run path UI + install validation | Browse/save path; GameData check; "demo only" | **done** |
| **U4** | Stock-in-place load (one part / craft) | Read install `GameData` for mesh/texture/part; no copy | **done** |
| **U5** | Derived cache (optional) | GPU/import cache under user dir; clearable | **done** |
| — | Stock body µ, full flowMode, joints, shaders parity | Fidelity / feel | **after** U-series |
| — | Career / science / missions | Not sandbox; not this track | **out** |

---

## Content rules (normative)

1. **Never modify** the reference install.  
2. **Never redistribute** game bytes (including in cache commits or CI artifacts).  
3. **No hardcoded** machine-specific install path in source; path is argument, setting, or env.  
4. **Layering (later mods):** ordered roots — e.g. demo defaults, then install `GameData`, then user mods — documented search order. U1 may implement install + demo only.  
5. **UI language:** “reference install” / “game data folder” per `docs/06-terminology.md` (no trademarks in chrome).  
6. **Unity** references `sim` + `data` only for gameplay state; no sim→Unity type leak (ADR-002).

---

## Phases (detail)

### U0 — Policy (docs)

- [x] `docs/plans/old-UNITY.md` plan  
- [x] ADR-015 content root  

### U1 — Content root service **[done]**

Engine-agnostic (lives in `data/Content/` — **not** Unity-required):

- [x] Resolve content roots: demo `content/`, optional install path from settings file / env / CLI.  
- [x] Validate install: directory exists; looks like a reference install (`GameData` present).  
- [x] Persist path under user config dir (not repo): `%AppData%/Periapsis/content-root.json`.  
- [x] API usable by Headless and future Unity (`ContentRootSettings`, `ContentRootResolver`, `InstallValidator`).  
- [x] Headless: `--install <path>` (saves by default), `--demo-only`, `--print-content-roots`, `--clear-install-settings`.

### U2 — Thin Unity host **[done]**

- [x] Unity 6 project (`unity/`; version 6000.3.21f1 recorded in `ProjectSettings/ProjectVersion.txt`).
- [x] Assembly references to Periapsis.Sim / Periapsis.Data via `sync-plugins.ps1`/`.sh` (netstandard2.1 DLLs).
      Unity *scripts* stay **C# 9**; netstandard2.1 is the plugin API, not the Editor language. See `unity/README.md`.
- [x] Sim presentation adapter (`sim/Presentation/`): `RenderFrameSnapshot`, `SimPresentationAdapter`, `DemoFreePlaySession`.
- [x] Tick loop + placeholders (`unity/Assets/Periapsis/Scripts/`): `DemoFreePlayHost`, `PlaceholderRenderer`, `CameraFollow`, `DebugOverlay`.
- [x] Free-play with **demo** bodies/craft only (no install path UI).
- [x] Scale policy documented in `unity/README.md`.

### U3 — Path UI **[done]**

- [x] First-run `PathPicker` scene with browse/validate/save/skip-to-demo-only.
- [x] `ContentRootService` MonoBehaviour bridge to engine-agnostic content root service.
- [x] `SettingsUI` in-game pause menu (ESC) with same path controls.
- [x] `FolderPicker` wrapper (Windows `System.Windows.Forms.FolderBrowserDialog`).
- [x] Settings persist to `%AppData%/Periapsis/content-root.json`.
- [x] Platform gap documented (Windows-only in U3; future: native plugin).

### U4 — Stock in place **[done]**

- [x] `PartLoader` utility: finds part config, loads .mu model, creates GameObject.
- [x] `PartInstance` wrapper: holds ConfigFile, ModelExtract, GameObject.
- [x] `MeshConverter`: converts ModelExtract → Unity Mesh (positions, normals, UVs, submeshes).
- [x] `PartRegistry` MonoBehaviour: caches loaded parts, handles load/unload.
- [x] `PartDemoBootstrap`: demo script for testing part load.
- [x] Uses existing `data/` loaders (MuMeshExtractor, PartCatalogue, ConfigParser).
- [x] **Textures now load too** (closed the U4 gap): `TextureLoader` (PNG/TGA via
      `ImageConversion.LoadImage`, DDS skipped with a warning) + `MaterialBuilder` (binds `_MainTex`,
      magenta fallback for unsupported/missing textures) — parts render with their real textures, not gray.

### U5 — Derived cache **[done]**

- [x] Cache imported meshes/textures under `Application.persistentDataPath` (or OS user cache) —
      `CacheManager`/`MeshCache`/`TextureCache`, SHA256-keyed on (source path + mtime).
- [x] Invalidate on path change / clear button — `ContentRootService` clears on install-path change;
      `SettingsUI` has a manual "Clear Cache" button plus cache statistics.
- [x] Never commit cache — lives under `Application.persistentDataPath`, not the repo.

---

## Explicit non-goals (this track)

- Full extract/copy wizard for the whole install  
- Career, science, contracts, missions  
- Shipping any stock art  
- Joint multibody, full flowMode, stock µ extract (separate briefs later)

---

## How we work

- One `NEXT.md` at a time; **no stretch sections**.  
- Update the status table in this file when a U-row completes.  
- Free-play sandbox stays green; do not regress Headless.
