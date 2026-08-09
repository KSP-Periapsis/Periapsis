# Presentation Layer — Requirements and Contracts (Phase 3)

**Status:** requirements skeleton for Phase 3 (§4 of `00-project-plan.md`). Contracts for the
sim→render seam, scene-graph construction, the 27-shader material vocabulary, UI functional surface,
and localization — derived from shipped data and prior format specs. **No presentation code is
present.** Implementation belongs in `unity/` (and thin adapters), written against this document.

**Derived from:**

1. **Format specifications already in this repository**
   - `02` §5–§9 — model hierarchy, transforms, meshes, materials, **27** named shaders, property
     vocabulary, animation/skinning payloads
   - `03` — texture formats, stem-resolution rule (100% corpus), UV orientation caveat
   - `01` §4.3–§4.5, §8 — localization dictionary, `#autoLOC_*` refs, Lingoona markup census,
     escape sequences
   - `09` §1.1, §1.7 — projection boundary DTOs and sim outputs the presentation layer consumes
   - `08` — AssetBundles (fonts/effects residual; not load-bearing for first part render)
2. **Shipped data counts** from a reference install (same corpus discipline as `01`–`03`):
   - `GameData/Squad/Localization/dictionary.cfg` — **12,034** `#autoLOC_*` keys under **`en-us` only**
     in this install; Serenity expansion adds **724** keys
   - `Ships/VAB` **26** + `Ships/SPH` **33** stock craft (editor load targets)
   - `PartDatabase.cfg` / part `category` pairs for catalogue grouping
   - `Physics.cfg` camera-related scalar `cameraDepthToUnlock`
3. **Architecture** in `07` (ADR-001 projection, ADR-002 engine as presentation, ADR-003 Unity 6,
   ADR-009 naming) and vocabulary in `06`.

**Deliberately not consulted:** any decompiled or reconstructed program text of the original game;
any original UI layout, skin, or prefab hierarchy. UI requirements are **functional** (plan §4.3,
§9 non-goals: no reproduction of original appearance).

---

## 0. Scope

| Plan section | This document |
|---|---|
| §4.1 Unity integration | §1.1–§1.3, §2.1–§2.3 |
| §4.2 Shaders | §1.4–§1.5, §2.4, §3.2 |
| §4.3 UI | §1.6, §2.5 |
| §4.4 Localization | §1.7, §2.6, §4 |

Presentation is a **consumer** of `sim/` and `data/`. It never owns authoritative world state
(ADR-001, ADR-002).

---

## 1. The I/O boundary (data contracts)

### 1.1 Sim → render adapter

#### Inputs (from `sim/` each tick / frame)

| Channel | Content | Notes |
|---|---|---|
| Vessel / part poses | float64 \(r, q\) in body- or star-inertial | authoritative |
| Camera origin | float64 recentring point | chosen by presentation or sim helper; **must not write back** into sim state |
| Environment samples | atmosphere, thermal scalars, situation | drive gameplay shader properties |
| Orbit / nav predict | elements, burn vectors, target relative state | map + HUD |
| Events | stage, decouple, explode, splash, SOI | FX / UI toasts |

#### Outputs (into Unity scene)

| Channel | Content |
|---|---|
| Camera-local transforms | float32 position = \(\mathrm{f32}(r_{\mathrm{world}} - o_{\mathrm{camera}})\), orientation projected |
| Material property overrides | `_Opacity`, `_TemperatureColor`, `_BurnColor`, `_UnderwaterFogFactor`, … |
| Audio one-shots / loops | by logical effect id (data-driven later) |
| UI view-models | pure data: altitudes, resources, stage list, map nodes |

**Guarantees [C — architectural]:**

1. Zero `UnityEngine` types inside `sim/` (ADR-002); the adapter is the only seam.
2. Projection is a pure function of world state + camera origin (`09` §1.1).
3. Interpolation (if any) is presentation-only: sim steps at its rate; render may lerp poses
   between sim ticks without feeding lerped state back into physics.

#### Camera origin policy **[P design]**

| Mode | Origin choice |
|---|---|
| Flight, near vessel | active vessel reference part world position |
| Map / scaled solar system | body or barycentre under view |
| IVA | internal space anchor |
| Editor | craft root or design origin (editor is not on rails) |

`Physics.cfg` ships `cameraDepthToUnlock = 0` (metres below sea level before camera rotation
unlocks) **[C as data]** — a presentation constraint when submerged, not a sim invariant.

---

### 1.2 Scene-graph construction from `.mu`

#### Input

- Parsed model tree from `02`: objects with local transform (position, rotation, scale), child
  links (tag-0 framing / naked continuations per `02` §8.9), mesh chunks, material tables,
  renderer chunks (tag 8), optional animation (tag 2), optional skinned mesh (tag 9).
- Resolved textures per `03` §3.1 stem rule.
- Part config cross-links: `MODEL { model = … }`, `mesh = …`, scale, texture replacements,
  `VARIANT` / `TEXTURE` overrides (`01`).

#### Output

A runtime node per model object:

```
RenderNode:
  local_TRS
  mesh?          // GPU mesh from positions + optional normals/tangents/UVs/indices
  materials[]    // bound shader + property block
  skinned?       // bone weights + bind poses when tag 9 present
  anim_clips[]   // when tag 2 present
  children[]
```

**Invariants:**

1. Hierarchy order and local TRS must match the container so animation target paths (`02` §8.10)
   resolve; 99.6% path consistency is already measured against the parser tree.
2. Missing optional vertex arrays: synthesise only what the chosen shader requires (e.g. missing
   tangents → compute or fall back to a non-normal-mapped shader path) — policy **[H]** until first
   render pass.
3. Texture bind uses **stem resolution**, not literal filenames (`03` — 1.4% literal hit rate).

#### Acceptance for M1 (plan milestone)

One stock part: load `.mu` + textures + materials, display with correct albedo/normal under a
lit shader. **Done when** a human recognises the part and textures are not mirrored/swizzled by
accident (UV check in §1.5).

---

### 1.3 Planetary terrain (contract only)

Terrain is **out of band** of the part model corpus. Requirements for an independent
implementation:

| Input | Role |
|---|---|
| Body radius \(R\), optional heightmap / PQS-like displacement | surface geometry |
| Body-fixed frame from `09` | place the mesh under the vessel |
| LOD policy | quadsphere or equivalent; camera-local float32 verts |

**[H]** Exact stock heightmap storage is tied to the same Unity body-asset problem as the body
catalogue (`09` Q1 — `sharedassets0` / `sharedassets9`). Presentation may ship a simplified
sphere + procedural noise until body displacement data is extracted or redesigned (plan ADR-013
open).

**Non-goal (plan §9):** pixel-exact Ultra-terrain recovery where assets are unrecoverable.

---

### 1.4 Shader and material vocabulary **[C from `02` §9]**

#### Complete set of 27 shader name literals

Stock model materials (versions 4–5) request **exactly these** names. Counts are material
references in the `.mu` corpus:

| Tier | Refs | Shader name (data literal) |
|---|---|---|
| **Top six (74.5% of 608 refs)** | 161 | `KSP/Bumped Specular` |
| | 86 | `KSP/Specular` |
| | 67 | `KSP/Diffuse` |
| | 52 | `KSP/Emissive/Bumped Specular` |
| | 44 | `KSP/Bumped` |
| | 43 | `KSP/Emissive/Specular` |
| Mapped variants | 19 | `KSP/Bumped Specular (Mapped)` |
| | 17 | `KSP/Emissive/Bumped Specular (Mapped)` |
| Alpha / cutoff | 16 | `KSP/Alpha/Cutoff` |
| | 13 | `KSP/Alpha/Translucent Additive` |
| | 12 | `KSP/Alpha/Translucent` |
| | 12 | `KSP/Alpha/Unlit Transparent` |
| | 7 | `KSP/Alpha/CutoffBackground` |
| | 3 | `KSP/Specular (Transparent)` |
| | 1 | `KSP/Alpha/Translucent Specular` |
| | 1 | `KSP/Bumped Specular (Transparent)` |
| Unlit / special | 14 | `KSP/UnlitColor` |
| | 10 | `KSP/Lightwrapped/Specular` |
| | 5 | `KSP/InternalSpace` |
| | 4 | `KSP/Emissive/Diffuse` |
| | 1 | `KSP/Unlit` |
| Particles | 10 | `KSP/Particles/Additive` |
| | 4 | `KSP/Particles/Alpha Blended` |
| **Unity built-ins (4)** | 3 | `Legacy Shaders/Transparent/Diffuse` |
| | 1 | `Legacy Shaders/Transparent/VertexLit` |
| | 1 | `Legacy Shaders/Diffuse` |
| | 1 | `Unlit/Transparent` |

**Implementation order (plan §4.2):** top six → alpha family → particles → long tail including the
four built-ins (map to modern Unity equivalents; names above remain the **data contract** keys
from files).

Older material scheme (versions 0–3) uses a **shader index** instead of a name; **13 of 14**
indices still unmapped to names (`02` §7.2, §10). Index 15 ↔ `KSP/Particles/Additive` **[P]**.
A renderer must either map the remaining indices or reject old-format materials loudly until
mapped.

#### Core material properties (gameplay + look)

| Refs (approx.) | Property | Role |
|---|---|---|
| 598 | `_MainTex` | albedo |
| 558 | `_RimFalloff` | rim lighting |
| 556 | `_RimColor` | rim lighting |
| 547 | `_UnderwaterFogFactor` | **gameplay** — submerged |
| 536 | `_BurnColor` | **gameplay** — reentry |
| 536 | `_TemperatureColor` | **gameplay** — thermal glow |
| 533 | `_Opacity` | **gameplay** — editor translucency |
| 532 | `_Color` | tint |
| 402 | `_Shininess` | specular power |
| 363 | `_SpecColor` | specular colour |
| 303 | `_BumpMap` | normal map |
| 116 | `_Emissive` / `_EmissiveColor` | emissive |

**63** property names total in corpus; long tail includes Unity Standard cluster on four
materials and a few single-character accidents (`02` §9).

**Gameplay-state wiring is mandatory** for four properties — without them, editor ghosting,
reentry, and underwater presentation go dark (plan §4.2). Sources:

| Property | Typical driver |
|---|---|
| `_Opacity` | editor attach / layer UI state |
| `_TemperatureColor`, `_BurnColor` | sim thermal / shock outputs (`09` §2.7) |
| `_UnderwaterFogFactor` | altitude vs ocean, splashed situation |

---

### 1.5 Textures

| Format | Role | Spec |
|---|---|---|
| DDS (majority on disk) | primary runtime textures | public Microsoft format; `03` |
| PNG | residual / some stems | standard |
| `.mbm` | **2** files only; low priority | `03` §2 |
| `.tga` | referenced, **0** on disk | fossil extensions only |

**Resolution API** (`03` §3.1) — must be shared by model loader and any editor preview:

```
resolve(directory, reference) → path   // stem search; 100% stock success
```

**UV vertical orientation [P open — high priority before shader work]:** DDS rows are top-down;
mesh UVs may assume either convention (`03` §4). **Falsification test:** render one known part;
if textures are vertically mirrored, flip V in the sampler or on upload. Do this **before**
authoring the top-six shaders or every part will look wrong the same way.

Channel swizzle: `.mbm` confirmed RGBA (`03`); DDS variants follow their header fourCC — loader
must respect DXT1/5 etc., not assume uncompressed.

---

### 1.6 UI functional surface (not visual reproduction)

Plan non-goal: no pixel-exact or skin-level clone of the original UI. Required **functions**:

#### Flight HUD

| Function | Primary data source |
|---|---|
| Navball / attitude | vessel \(q\), surface/orbit velocity frames from sim |
| Altimeter / radar altitude | \(\|r\| - R\), terrain height when available |
| Vertical speed, surface/orbit speed | sim state |
| Staging list + activate | vessel stage graph; input action `stage` family |
| Resources (per type / total) | resource DTOs (`09` §1.6) |
| G-force / thermo gauges | sim; thresholds exist in `Physics.cfg` for crew G and temp gauges |
| SAS / RCS / gear / light toggles | action group state |
| Time-warp control | sim mode + warp factor |

#### Map view

| Function | Data |
|---|---|
| Body and vessel orbits | `ORBIT` elements / live state (`09` §1.3) |
| Manoeuvre node create/edit | impulsive Δv API (`09` §2.10) |
| SOI boundaries / patched path | sim predict |
| Target select | body or vessel id |

#### Editor (VAB / SPH equivalents)

| Function | Data |
|---|---|
| Part catalogue | `PART` nodes; group by `category` data literals observed: `Aero`, `FuelTank`, `Engine`, `Utility`, `Structural`, `Pods`, `Coupling`, `Electrical`, `Propulsion`, `Science`, `Ground`, `Cargo`, `Thermal`, `Payload`, `Communication`, `Control`, `none`, … |
| Attachment | `node_stack_*`, `node_attach`, `attachRules` (`01` §7; behavioural open questions remain) |
| Symmetry modes | editor-only transform instances |
| Staging editor | stage indices on parts |
| Save / load craft | `.craft` same container as `01` — **26** VAB + **33** SPH stock ships as fixtures |
| Resource / mass / Δv summary | derived from craft graph + resource defs |
| Variant / theme colours | `VARIANT`, `VARIANTTHEME`, `primaryColor` / `secondaryColor` hex |

#### IVA / interiors (secondary)

`INTERNAL` / `PROP` nodes (**27** / **56** depth-0 in census) and shader `KSP/InternalSpace`
(5 refs) — after external flight rendering.

#### Input bindings

Control-binding files use the **action name as node name** (`01` §5) — open-ended set
(`CAMERA_RESET`, `FOCUS_NEXT_VESSEL`, `TIME_WARP_STOP`, `Editor_partSearch`, …). Presentation
maps logical actions → handlers; it does not hardcode one keyboard layout.

---

### 1.7 Localization contract

#### Dictionary load

| Item | Contract |
|---|---|
| Path pattern | `GameData/**/Localization/dictionary.cfg` (Squad + expansions) |
| Container | same as `01` |
| Outer node | `Localization` |
| Language node | e.g. `en-us` (hyphen allowed in node names — `01` §4.4) |
| Keys | may begin with `#` (`#autoLOC_<digits>`) |
| This install | **only `en-us`** present in stock + Serenity dictionaries **[C]**; other languages are additive when files appear |
| Key counts | Squad **12,034** tags; Serenity **724** tags **[C]** |

#### Reference resolution in content

Config values of the form `#autoLOC_…` are dictionary keys, not display text (`01` §4.3). Author
comments after `//` are not data.

#### Value post-processing

| Feature | Evidence | Consumer duty |
|---|---|---|
| Escapes `\n`, `\"`, `\t`, `\u` | counted in `01` §4.4 | expand before display |
| Positional `<<1>>`…`<<7>>` | **2,751** in Squad dict | substitute arguments |
| Lingoona-style grammar | `<<g:…>>`, `<<n:…>>`, `<<P:…>>`, `<<m:…>>`, `<<C:…>>` (~96 non-positional markup hits in a Squad scan; plan cites ~120) | **do not take a Lingoona dependency** (commercial; excluded by licence intent §1.2 / plan §4.4) |

#### Localization API (abstract)

```
load_dictionaries(game_data_roots) → DictionarySet
lookup(lang, key) → string | missing
format(template, args[]) → string   // positional; grammar subset or passthrough
```

**English path:** positional substitution alone is sufficient for almost all gameplay strings;
grammar tags can degrade to picking a default branch (`01` / plan §4.4).

**Rich text:** many strings embed `<color=…>`, `<b>` — presentation should support a small HTML-like
subset or strip tags; full UI toolkit choice is free **[H]**.

---

## 2. Atomic business principles

### 2.1 Layering

```
sim/  --DTO-->  adapter  --float32 scene-->  unity/ presentation
data/ --assets-->  unity/ (meshes, textures, audio)
```

- Simulation never calls into Unity.
- Presentation never mutates sim state except via **explicit command messages** (stage, set
  throttle, add manoeuvre) that sim validates.

### 2.2 Frame and precision principles

Restate `09` §2.1 for the presentation author:

1. Camera origin subtraction happens once per object per frame at the adapter.
2. Large-world jitter is solved by recentring, not by storing float32 world positions.
3. Scaled-space (map / distant bodies) may use a separate scale factor; it is a **presentation
   transform**, not a second physics world.

### 2.3 Scene-graph and animation principles

1. **Static mesh path:** upload once; transform nodes every frame from sim or editor pose.
2. **Skinned path (tag 9):** bone hierarchy + weights; crew and soft parts depend on this (`02`).
3. **Clips (tag 2):** time-driven curves on named properties / transforms — gear, panels, bays.
   Until animation is wired, parts may appear in default pose only (acceptable for M1, not for M5).
4. **Effects:** `EFFECTS` nodes and particle shaders are layered FX; not required for M1 solid parts.

### 2.4 Shading principles

1. **Data-driven shader selection:** material string → project shader implementation table.
   Unknown string → magenta/error material, never silent `Standard`.
2. **Property blocks are dynamic:** gameplay colours update every frame when sim thermal/editor
   state changes; textures are usually static binds.
3. **Lighting model:** approximate the look of the named stock shaders; bit-exact GPU parity with
   the original is a non-goal (plan §9).
4. **Transparent queue:** alpha family and particles need sort/order policy; opaque top-six first.

### 2.5 UI principles

1. **Function over skin** — any layout that exposes the functions in §1.6 is compliant.
2. **View-models are pure** — UI widgets bind to immutable snapshots per frame.
3. **Commands are explicit** — clicking Stage sends `Command.Stage`, does not reach into vessel
   internals.
4. **Editor is a different app mode** — no SOI, no rails; craft graph is the document.
5. **Map is a different camera + gizmo set** — same sim, different projection and input map.

### 2.6 Localization principles

1. **No display string literals in code** for player-facing stock text when a `#autoLOC_*` exists.
2. **Missing key** → show the key itself or a marked fallback; never crash.
3. **No commercial grammar engine** — reimplement a minimal subset or degrade (plan §4.4, licence).
4. **Language codes** are data (`en-us`); UI language selector lists loaded dictionary nodes.

### 2.7 State transitions (presentation modes)

```
          cold start
              │
              ▼
        ┌───────────┐
        │  STARTUP  │  asset gate, locate install (plan §1.4)
        └─────┬─────┘
              ▼
        ┌───────────┐
   ┌───►│   MENU    │◄── save/load
   │    └─────┬─────┘
   │          │
   │    ┌─────┴──────┐
   │    ▼            ▼
   │ ┌──────┐   ┌─────────┐
   │ │EDITOR│   │  FLIGHT │◄── launch / quickload
   │ └──┬───┘   └────┬────┘
   │    │            │ map toggle
   │    │            ▼
   │    │       ┌─────────┐
   │    │       │   MAP   │
   │    │       └─────────┘
   │    │            │
   └────┴────────────┘
```

IVA is a sub-mode of FLIGHT. Transitions that need sim: EDITOR→FLIGHT (spawn vessel),
FLIGHT→MENU (revert). Presentation owns mode; sim owns whether a vessel exists.

---

## 3. Resiliency and exception paradigms

### 3.1 Failure conditions (defined behaviour)

| Condition | Presentation behaviour |
|---|---|
| Install path missing / invalid | refuse to enter play modes; show setup (plan §1.4) |
| `.mu` parse residual / unknown tag | skip part or show placeholder mesh; log path + tag |
| Texture resolve miss | magenta or flat `_Color`; log stem |
| Unknown shader name / unmapped old index | error material; log name/index |
| Localization key missing | visible fallback string |
| Sim DTO non-finite | hold last good pose; surface error banner |
| AssetBundle optional content missing | degrade fonts/FX; do not block flight if core GameData ok |

### 3.2 Performance constraints (presentation)

| Boundary | Guidance |
|---|---|
| float32 mesh memory | reuse GPU meshes across part instances of same model url |
| Draw calls | material batching by shader+textures where possible |
| Camera-local update | O(parts in render range); respect sim `VesselRanges` streaming (`09` §1.4.5) |
| Texture upload | async preferred; DDS GPU-compressed paths avoid full decode where platform allows |
| UI | rebuild view-models from snapshots; avoid per-widget sim queries |

### 3.3 Threading

Unity main thread owns GameObject mutation. Parsing and image decode may run off-thread; completion
marshals to main. Sim may run on a worker if the adapter snapshots are immutable — design choice
**[H]**, not mandated by data.

---

## 4. Ecosystem and framework dependencies

| Dependency | Purpose |
|---|---|
| **Unity 6** (ADR-003) | rendering, UI toolkit or uGUI, audio, asset import of standard textures |
| **HLSL / ShaderLab** (or URP equivalents) | implement the 27 behaviours; **names in data stay stock literals** |
| **DDS / PNG decoders** | standard; Unity importers acceptable at runtime or import time |
| **Config + model loaders** (`data/` against `01`–`03`) | feed presentation |
| **Sim DTOs** (`09`) | drive HUD, map, gameplay properties |
| **Explicitly excluded** | Lingoona commercial grammar engine; original UI prefabs; binary mod UI assemblies |

Public protocols only: no private original rendering hooks, no requirement to load original
`.shader` assets from the install (those may exist on disk for the original; Periapsis ships its
**own** implementations keyed by the same material name strings).

---

## 5. Open questions

| # | Question | Blocks | Settlement |
|---|---|---|---|
| P1 | UV V-axis convention for stock meshes vs DDS | all textured rendering | one-part render test (`03` §4) |
| P2 | Remaining 13 old-format shader indices → names | old `.mu` materials | correlation method in `02` §7.2 |
| P3 | Minimal Lingoona grammar subset worth implementing | non-English quality | product; English ok with positional only |
| P4 | Terrain heightmap source / independent design | planetary surface fidelity | ADR-013 + `09` Q1 assets |
| P5 | UI framework (uGUI vs UI Toolkit vs hybrid) | editor/HUD effort | engineering choice |
| P6 | Whether to runtime-load DDS from GameData vs import cache | first-run UX / perf | prototype |
| P7 | Particle / FX system scope for M3 vs M5 | polish | milestone planning |
| P8 | IVA camera and prop interaction depth | crew immersion | after external flight |

---

## 6. Implementation order

Aligns with milestones M1 → M3:

1. **Asset gate + GameData root** (plan §1.4) — no content, no run.
2. **Texture resolve + UV orientation test** on one part (P1).
3. **Top-six shaders** + core properties including the four gameplay colours (static first).
4. **`.mu` → scene graph** for that part; light; camera-local adapter with a dummy float64 pose.
5. **Wire adapter to real sim poses** when §3.1 exists; until then editor/static pose is fine.
6. **Flight HUD minimum** — attitude, altitude, stage, resources (function only).
7. **Catalogue + attach editor** for M2; craft save/load via `01`.
8. **Map + manoeuvre gizmos** for M3.
9. **Alpha / particles / internals** as needed by content.
10. **Localization load + positional format** anytime after dictionary path is stable; grammar later.
11. **Terrain** when body surface data or independent mesh exists.

---

## 7. Corrections

First published revision of the presentation requirements surface. Amend in place when evidence
overturns a claim (`04` §5).

---

## 8. Summary

| Domain | Result |
|---|---|
| **I/O** | Sim DTOs → camera-local float32; `.mu`/texture/shader data contracts; UI functions; localization dictionary schema |
| **Principles** | Engine-as-presentation; function-not-skin UI; 27 shaders data-driven; no Lingoona; mode state machine |
| **Resiliency** | Placeholders for missing assets; error materials; vessel range streaming; main-thread GPU rules |
| **Ecosystem** | Unity 6, standard image formats, own shaders keyed by stock name literals |

**Provenance:** shader lists and property counts from `.mu` corpus analysis in `02`; texture rules
from `03`; localization structure and markup census from `01` and re-counted dictionary files;
UI scope from project plan non-goals plus config/craft inventories — not from original UI code.
