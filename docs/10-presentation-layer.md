# Presentation Layer — Requirements and Contracts (Phase 3)

**Status:** requirements skeleton for Phase 3 (§4 of `00-project-plan.md`). Contracts for the
sim→render seam, scene-graph construction, the 27-shader material vocabulary, UI functional surface,
and localization — derived from shipped data and prior format specs. ~~No presentation code is
present.~~ *(Correction, 2026-10-02: true when this skeleton was written in the workshop, which holds no code; no longer true in this repo — see below.)* Implementation lives in `unity/` (and thin adapters), written against this document.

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
(ADR-001, ADR-002). **Nozzle deflection is sim state** — the renderer reads the deflection the
sim actually applied (carried on the render snapshot) and applies no smoothing of its own. The
previous implementation derived the deflection angle from raw control input locally, which promised
authority the physics did not have. The renderer also holds no independent gimbal angle and keeps
no synchronisation logic: if the sim changes the deflection, the renderer sees it immediately on
the next frame. The renderer clamps the vessel-wide aggregate deflection to each part's own declared
cone half-angle, so a part with a 15° cone will not animate past 15° regardless of demand. Per `docs/18`
§5.2, the gimbal transform is a different object from the thrust transform on 28 of the 35 engines
declaring both, so rotating the gimbal transform must not be assumed to carry the thrust origin —
the physics does not depend on the visual hierarchy either way.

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
| Camera-local transforms | float32 position = \(\mathrm{f32}(r_{\mathrm{world}} - o_{\mathrm{camera}})\), orientation projected — see `09` §1.1.1 for what "orientation projected" actually requires: a named sim-`Quat` → Unity-`Quaternion` conversion that no renderer has needed until a vessel has more than one independently-oriented part, and (separately) the assembly→body change of basis a multi-part vessel's own local part poses need before they reach this seam at all |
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
| Body radius \(R\) | surface geometry (now `[C]`, `15-celestial-body-data.md` §3 — decoded and corpus-validated) |
| Elevation/displacement source | surface geometry — **not resolved by data analysis; see below** |
| Body-fixed frame from `09` | place the mesh under the vessel |
| LOD policy | quadsphere or equivalent; camera-local float32 verts |

> **⚠ Second correction, and it reverses the first one below. Read this before the rest of §1.3.**
> The correction recorded below concluded, on the strength of `14` §7.7/§7.10, that no stored heightmap exists
> anywhere in the corpus, and rewrote ADR-013 from an open data question into a foreclosed one. **`14` draft 11
> withdraws that finding.** Stored per-body elevation maps do exist — as game-authored `ScriptableObject`
> `MonoBehaviour`s holding raw length-prefixed byte arrays, so no Unity texture class is involved and a
> `Texture2D`-shaped search cannot see them. The format is specified and validated at zero anomalies across all
> 25 instances (`14` §7.13); `_Height` binds each body to its map on 11 of 11 instances (`14` §7.14.5); the
> home body's is `kerbin_height_new`, 4096×2048 at one byte per texel. **The three numbered points below remain
> individually true as written** — each is a correct negative result about `Texture2D`, Unity's built-in
> `Terrain`/`TerrainData`, and sibling/child components respectively — but the conclusion drawn from them was a
> statement about the places that had been thought of, not about the corpus. **ADR-013 is therefore an open
> decision again, not a foreclosed one**, and the "P4 and ADR-013 are no longer a data question" reasoning at
> the end of this document (§ on §1.3) is affected the same way. What *is* still missing from the data is the
> rule converting a texel value to metres (`14` §8 item 12), which is a behavioural-observation task rather
> than an extraction one.

**Correction, recorded in place per `04` §5.** This section previously read: *"Exact stock heightmap
storage is tied to the same Unity body-asset problem as the body catalogue... presentation may ship a
simplified sphere + procedural noise until body displacement data is extracted."* That framed the
question as an extraction problem — find the right bytes and the heightmap appears. Since then,
`14-planetary-scene-data.md` §7.7 has closed off both places a stored heightmap could plausibly have been:

1. **Not embedded in PQS's own serialised fields.** A blind byte-pattern scan of every PQS instance
   (`14` §7.7) found exactly five recurring `Material` references (diffuse/normal texture pairs,
   already resolved into the `Texture2D` pipeline, `14` §7.3–§7.4) and nothing else recurring at any
   offset. That is a real result, not a shrug: the same technique that reliably found `CelestialBody`'s
   own `m_Radius` and surface gravity (`15` §3–§4) found nothing heightmap-shaped here.
2. **Unity's own built-in terrain system is not used anywhere in the reference install `[C]`.**
   `TerrainData`/`Terrain` (Unity's public `classId 156`/`218`) occur **zero times** across all
   163,311 objects in the 39-file corpus (`14` §7.7, corpus-wide tally) — the same enumeration
   technique that reliably finds every other class this document discusses. If the stock game used
   Unity's heightmap terrain feature at all, it would show up the same way `Texture2D` and
   `MonoBehaviour` do.
3. **Nor is one hiding in a sibling/child component `[C]`.** `14` §7.9–§7.10 decoded Unity's scene
   parent/child hierarchy and walked every one of the 18 PQS-owning `GameObject`s' descendants,
   corpus-wide. Every height-generating descendant is named `_Height` or `_HeightNoise` (never anything
   texture-suggestive), draws from a closed set of 12 recurring component types shared across many
   different bodies, and **none of the 12 reference a `Texture2D`** in any instance actually attached
   under a body's height hierarchy. This was the one gap the original investigation (§7.7) left open —
   it is now closed the same way the other two were.

**What this means for ADR-013 (still open):** "faithful to the original's system" is not just
unresolved by data analysis — it is **foreclosed by provenance regardless of preference.** PQS is
publicly known, by name and general concept, to be a real-time procedural quadsphere (this is public
information about *what kind of system it is*, the same category `06`/`07` already treat as fair game
for naming purposes — not its algorithm). But its actual noise functions, LOD-split thresholds, and
mod-stacking behaviour are compiled game code with no public specification, and reading them would
require the decompiled source `CONTRIBUTING.md` §1 and `07` ADR-010 prohibit. There is no clean-room
path to *reproducing* PQS's exact behaviour, independent of how much reverse-engineering effort goes
into finding where its data might live — because the missing piece isn't data, it's an algorithm, and
algorithms aren't recoverable by the corpus-statistics method this project relies on. **The only
options actually available are:** an independent quadsphere LOD design (procedural noise or a
new-authored heightmap), or a design that happens to converge with PQS's *observable behaviour*
through `11-behavioural-observation.md`'s channel (watching the original run, recording what terrain
looks like) rather than its internals. Accepting ADR-013 as "independent design" is not a fallback
forced by an unfinished investigation — the investigation is finished, and this is what it found.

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

**Flight HUD snapshot (023a).** The flight instruments do not query the session per widget:
`sim/Presentation/FlightHudSnapshot.cs` is an immutable per-frame DTO that `DemoFreePlaySession`
builds, and Unity widgets bind to it. Warp is deliberately absent from it — the host owns
`timeScale`. Frames and marker directions come from `sim/Presentation/NavReference.cs`.

Plan non-goal: no pixel-exact or skin-level clone of the original UI. Required **functions**:

#### Flight HUD

| Function | Primary data source |
|---|---|
| Navball / attitude | vessel \(q\), surface/orbit velocity frames from sim; asset location §1.6 IVA/interiors below |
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

#### Force and torque vector overlay (025)

Debug visualization in flight: per-source forces and torques on the active vessel, log-scaled
arrow lengths with magnitude labels. Toggle via `F10`. Palette is fixed interface:
thrust orange, drag cyan, lift green, gravity white, reaction-wheel torque blue, gimbal torque
yellow, RCS torque magenta. Force vectors are anchored at their application points; torques draw
as axis arrows through the centre of mass. Arrow length uses a log scale (floor 0.1 N, ceiling
100 kN) so both drag and thrust are visible; a numeric label carries the true magnitude (N or N·m)
because a log-scaled arrow length is never a measurement. One on-screen note states the log
scaling explicitly to prevent misreading.

**Arrows draw through solid geometry** (`ZWrite Off`, `ZTest Always`), because most of the vectors
worth seeing originate *inside* the vessel — thrust at an engine mount buried in a shroud, every
torque axis through the centre of mass — so an occluded overlay hides exactly its own subject. It
reuses the `Periapsis/DebugMarker` shader that the CoM/CoT markers already use rather than adding a
second always-on-top shader: one occlusion rule, one place.

Four rendering details that are not obvious and each of which has produced a wrong or invisible
result at least once:

- **`LineRenderer.useWorldSpace` defaults to `true`.** The arrows feed it vessel-root-local
  positions, so it must be set `false` explicitly; left at the default, every arrow draws from the
  scene origin and parenting the object under the vessel root changes nothing.
- **`Periapsis/DebugMarker`'s fragment returns `_Color` and ignores vertex colour**, so
  `LineRenderer.startColor`/`endColor` do not tint it. The colour goes on the material, and each
  arrow therefore owns a material instance. Miss this and the fixed palette above — which is
  interface, not decoration — collapses into a single colour.
- **TMP world-space labels have their own depth test.** They need `_ZTestMode` set on
  `fontMaterial` (an instance), not `fontSharedMaterial`, or the arrows punch through the hull while
  their magnitude numbers stay buried inside it — and using the shared material puts every other
  piece of text in the game in front of the world.
- **Line width must be set in two places.** `startWidth`/`endWidth` at creation *and*
  `widthMultiplier` in the per-frame update, because the multiplier overrides the other two every
  frame. Setting only the first pair looks like the change did not apply.

**Frame convention, and how it was verified.** Body-frame application points and torque axes are
used directly as vessel-root-local values (the `PartVesselRenderer` convention, no swap);
world-frame force vectors are converted to Unity's frame (Y-Z swap) and then through
`InverseTransformDirection` into vessel-local space. A frame error here is *uniform* — every arrow
would be wrong together while each looked entirely plausible — so the convention is checked against
**gravity, whose direction is known independently of the code**: on the pad the white arrow must
point at the planet's surface. Confirmed 2026-09-03. That check validates the world-frame force path
and so thrust, drag and lift with it; it does **not** cover the torque axes (a different route) nor
the application-point mapping (gravity acts *at* the centre of mass, so its application point is the
origin), both of which rest on unit tests instead.

#### IVA / interiors (secondary)

`INTERNAL` / `PROP` nodes (**27** / **56** depth-0 in census) and shader `KSP/InternalSpace`
(5 refs) — after external flight rendering.

**Navball asset location `[C]`** (a corpus lookup, not a format decode — every file below is
already in a format this project fully specifies): `GameData/Squad/Props/NavBall/` holds the ball
as a standard `PROP` (`prop.cfg`: `PROP { name = NavBall, MODULE { name = InternalNavBall,
navBallName = NavSphere } }`, `01`'s general grammar) — `model.mu` (sphere mesh, `02`),
`model000.dds`…`model003.dds` (ball face/marking textures, `03`), `GaugeGee.dds` /
`GaugeThrottle.dds` (the G-meter and throttle gauges on the same prop). A second texture set —
apparent glow/no-base variant — sits at `GameData/Squad/Props/IVANavBall/` and
`IVANavBallNoBase/` (`.dds`/`.png`, includes `IVANavBall_Glow.dds`); which prop instance
references which set is not traced here. The only navball-related asset embedded in the Unity
`SerializedFile` bundles rather than loose `GameData` is a `Texture2D` named
`NavBallSpeedGaugeFrame` in `sharedassets7.assets` (found via `assetprobe`'s `names` mode, classId
28) — the flight-HUD speed-gauge frame graphic, not the ball itself.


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

### 2.8 Atmosphere shell (plan 240)

An atmosphere body gets one sky shell: a child sphere of its spin transform, scaled to the top of the atmosphere
(`localScale = (R + atmTop) / R`). It is drawn with the project's own single-scattering shader
(`Periapsis/Atmosphere`, `Shaders/AtmosphereScatter.cginc`), not any install shader. The shell has no collider and
no shadows, and it hides with its body. The shader's camera and sun are in body-local space, where the surface is
radius 0.5. Each frame `BodyRenderer` refreshes the shell after it places the body and the sun light. Two
consequences follow:

- The **star** is dimmed by the focused body's zenith sky brightness (`AtmosphereShell.ZenithBrightness`, a CPU
  port of the same integral), through the skybox's `_Exposure`.
- The **body material's haze** (`_AtmoEnabled`, default 0) adds aerial perspective to the globe and the quadtree
  chunks, because they share the material. It is off unless a shell is active.

A capture that renders with its own camera must call `BodyRenderer.RefreshAtmospheresFor(camera)` first. Both the
shell and the haze read their camera from script, so otherwise the sky is drawn from the flight camera.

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
| Camera-local update | O(parts in render range); respect sim `VesselRanges` streaming (`09` §1.4.7) |
| Texture upload | async preferred; DDS GPU-compressed paths avoid full decode where platform allows |
| UI | rebuild view-models from snapshots; avoid per-widget sim queries |
| Heavy recomputation | **throttle to ~20 Hz, prefer async.** Orbit sampling, manoeuvre preview, chained-state propagation, basis evaluation, and physics sub-steps do not need framerate coupling — 20 updates/second is visually indistinguishable from 60 for previews and readouts. Only the final display projection (SimToDisplay, LineRenderer upload, transform assignment) runs per-frame. Cache results between throttle ticks; never recompute a 2048-sample orbit path synchronously on the main thread inside a drag or hover handler. |

### 3.3 Threading

Unity main thread owns GameObject mutation. Parsing and image decode may run off-thread; completion
marshals to main. Sim may run on a worker if the adapter snapshots are immutable — design choice
**[H]**, not mandated by data.

Heavy sim-derived computations (orbit sampling, manoeuvre chain evaluation, basis computation) should
run on background threads where possible. Capture immutable input snapshots on the main thread,
compute off-thread, and marshal the result back. Accept slightly stale results rather than blocking
the main thread — a one-frame-old preview is imperceptible; a frame drop from 250 to 8 FPS is not.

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

| # | Question | Blocks | Settlement | Status |
|---|---|---|---|---|
| P1 | UV V-axis convention for stock meshes vs DDS | all textured rendering | one-part render test (`03` §4) | **Settled** (00-project-plan.md §10 item 14) |
| P2 | Remaining 13 old-format shader indices → names | old `.mu` materials | correlation method in `02` §7.2 | Open |
| P3 | Minimal Lingoona grammar subset worth implementing | non-English quality | product; English ok with positional only | Open |
| P4 | Terrain elevation: independent design specifics (noise params, LOD thresholds) — data analysis is exhausted, per §1.3 | planetary surface fidelity | design decision + `11` behavioural observation, not further data analysis | Open |
| P5 | UI framework (uGUI vs UI Toolkit vs hybrid) | editor/HUD effort | engineering choice | **Decided** (uGUI used in practice) |
| P6 | Whether to runtime-load DDS from GameData vs import cache | first-run UX / perf | prototype | Open |
| P7 | Particle / FX system scope for M3 vs M5 | polish | milestone planning | Open |
| P8 | IVA camera and prop interaction depth | crew immersion | after external flight | Open |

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
11. **Terrain** — no longer blocked on finding body surface data (§1.3 closes that question); blocked on an
    ADR-013 design decision instead. Body radius (`15` §3) is already available.

---

## 7. Corrections

First published revision of the presentation requirements surface. Amend in place when evidence
overturns a claim (`04` §5).

**§1.3, terrain elevation source.** The original text framed stock heightmap storage as an unresolved
*extraction* problem — implying the right bytes had simply not been found yet. `14-planetary-scene-data.md`
§7.7 has since closed that off from two independent directions (no embedded blob in PQS's own fields; zero
occurrences of Unity's own `Terrain`/`TerrainData` classes anywhere in the 163,311-object corpus). The
correction is not just a data update: it changes what P4 and ADR-013 actually are. They were an open data
question; they are now a design decision with the data question already answered "no" on both counts data
analysis could check.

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
