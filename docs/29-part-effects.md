# Part Effects — `EFFECTS` nodes, legacy `fx_`/`sound_` keys, and where the referenced assets live

**Status:** draft 1 (2026-10-13). The declaration grammar is specified and corpus-validated: every `EFFECTS` node in the
reference install parses under §2 with **zero unknown constructs** (69 nodes, 211 groups, 291 effect nodes, 6 node kinds,
every key listed in §2.3). The legacy per-part declarations (`fx_*` / `sound_*` keys on `PART`) are specified in §4.
**Every asset reference is resolved** (§3): 30 of 30 model references to `.mu` files, 223 of 223 clip references
(126 to `GameData` `.wav` files, 97 to `AudioClip` objects in the player files), and 38 of 38 + 162 of 162 prefab
references to root `GameObject`s in `KSP_x64_Data/resources.assets`. Textures and shaders of those targets are resolved
in §5, with two named gaps: the **four built-in particle shaders** that most prefab materials use live in
`unity_builtin_extra`, outside the 243 of `27` §1.1 (§5.3), and three prefabs are bare `Transform` roots whose particle
systems sit on children this pass did not follow (§5.2). **What the effects *do* at runtime** — which game quantity
drives each curve, how group names bind to modules that do not name them — is not settled by data and is listed in §8.
**Derived from:** the **753** `.cfg` files under `GameData` (**565** `PART` nodes; 0 parse errors), the **18** `.mu` files
under `GameData/Squad/FX`, the `.wav`/`.dds` files under `GameData`, and the seven player `SerializedFile`s under
`KSP_x64_Data` that hold `AudioClip`, `GameObject`, `Material` and `Shader` objects. Build id `03190`
(`buildID64.txt`, 2022-12-12).
**Deliberately not consulted:** the game's own loader, assemblies and decompiled source, and anything under
`unity-merged/` or `decompiled/`. Everything below is file bytes and counts. Key, node, prefab and clip names are data
literals a loader must byte-match and appear in backticks only. Compiled shader programs stay opaque (`27` §7).

---

## 0. Answer first

- A part declares effects in one of two ways, and some parts use both (§4.3):
  1. an **`EFFECTS` node** directly under `PART` — named **groups**, each holding one to four **effect nodes** of six
     kinds (three particle kinds, three audio kinds), whose numeric behaviour is a set of **0..1-domain curves** (§2, §2.4);
  2. **legacy keys on `PART` itself**: `fx_<prefab> = x, y, z, dx, dy, dz, <group>[, true]` and
     `sound_<clip> = <group>` (§4).
- Modules bind to groups **by name**: keys such as `runningEffectName`, `powerEffectName`, `fxDeploy` carry a group name
  (107 of 211 groups are named by such a key on the same part; the other 104 are not — §2.5, §8 Q2).
- Assets come from **three places** (§3): `.mu` particle models under `GameData/Squad/FX` (by `GameData`-relative path
  without extension), `.wav` files under `GameData` (by path, with or without the `.wav` extension), and **objects in the
  player's own SerializedFiles** (by bare object name — `AudioClip` for `sound_*` clips, root `GameObject` for `fx_*`
  prefabs). Nothing in an effect declaration points into an asset bundle.

---

## 1. Placement **[C]**

- `EFFECTS` occurs **only** as a direct child of `PART`: **69 of 69** occurrences (no `MODULE`, `VARIANT` or other
  parent). At most one per part: **69** parts carry exactly one, **496** carry none (**69 of 565** parts).
- `EFFECTS` holds **no pairs**, only child nodes (the groups). Groups hold **no pairs**, only effect nodes. Effect nodes
  hold **no child nodes**, only pairs. Each of these was measured across the whole corpus (0 exceptions each).
- Group names are unique within a part (**0** parts with a duplicate group name).

The three levels therefore form a fixed shape: `PART / EFFECTS / <group> / <KIND> { key = value ... }`.

---

## 2. Grammar

### 2.1 Groups **[C for the census]**

**211** groups, **40** distinct names. The group name is author-chosen data (it is the binding key, §2.5), not
vocabulary: names mix case (`Deploy` ×9 and `deploy` ×7 on different parts). Distribution, top entries:
`engage` 24, `running` 21, `flameout` 19, `disengage` 10, `Deploy` 9, `Retract` 9, `running_closed` 8, `deploy`/`deployed`/
`retract`/`retracted` 7 each, `running_thrust`/`running_turbine` 4 each, then 24 names at 1–3 (full list in
`analysis-tools/effectscensus-output.txt` §B). A loader must treat the name case-sensitively until `01` §9's
case question is settled; folding would merge `Deploy` and `deploy`, which never co-occur on one part but name different
part families.

Effect nodes per group: 1 in **139**, 2 in **65**, 3 in **6**, 4 in **1** (of 211).

### 2.2 Effect-node kinds **[C for the set]**

Exactly six node names occur inside groups (**291** nodes):

| Kind | Count | Class |
|---|---|---|
| `AUDIO` | 204 | audio |
| `PREFAB_PARTICLE` | 38 | particle, asset by prefab name (§3.3) |
| `MODEL_MULTI_PARTICLE` | 29 | particle, asset by `.mu` path (§3.1) |
| `AUDIO_LOOP` | 14 | audio |
| `AUDIO_MULTI_POOL` | 5 | audio |
| `MODEL_PARTICLE` | 1 | particle, asset by `.mu` path |

No other node name occurs; no kind contains a child node.

### 2.3 Keys per kind — the complete vocabulary **[C]**

Value shapes: `numN` = N numbers (space- or comma-separated), `str` = one token, `bool` = `true`/`false`. Every key that
occurs is in this table; nothing else occurs.

| Kind | Key | Occurrences | Shapes |
|---|---|---|---|
| `AUDIO` | `clip` | 204 (1 per node) | str |
| | `channel` | 202 | str — always `Ship` (202 of 202) |
| | `volume` | 233 | num2 ×190, num1 ×43 |
| | `pitch` | 160 | num2 ×89, num1 ×71 |
| | `loop` | 103 | bool (`false` 53, `true` 50) |
| | `maxVolumeDistance` | 82 | num1 |
| `AUDIO_LOOP` | `clip` | 14 | str |
| | `channel` | 14 | `Ship` |
| | `volume` | 28 | num2 |
| | `pitch` | 14 | num1 |
| `AUDIO_MULTI_POOL` | `clip`, `channel` (`Ship`), `transformName`, `loop` (`true`) | 5 each | |
| | `volume` | 20 | num2 |
| | `pitch` | 10 | num2 |
| `MODEL_MULTI_PARTICLE` | `modelName`, `transformName` | 29 each | str |
| | `emission` | 99 | num2 |
| | `speed` | 61 | num2 |
| | `energy` | 3 | num2 |
| | `localPosition` | 12 | num3 |
| | `localRotation` | 10 | **num3** |
| `MODEL_PARTICLE` | `modelName`, `transformName` | 1 each | str |
| | `emission` 4, `speed` 2 | | num2 |
| `PREFAB_PARTICLE` | `prefabName`, `transformName` | 38 each | str |
| | `emission` | 70 | num2 |
| | `speed` | 40 | num2 |
| | `oneShot` | 18 | bool (`true` 18 of 18) |
| | `localOffset` | 15 | num3 |
| | `localRotation` | 6 | **num4** |
| | `localPosition` | 2 | num3 |

Two shape facts a loader must honour:

- **`localRotation` has a different arity per kind** — 3 numbers in `MODEL_MULTI_PARTICLE` (10 of 10), 4 in
  `PREFAB_PARTICLE` (6 of 6). Reading: Euler angles vs. a quaternion **[P]** — the arity is `[C]`, the meaning is not
  settled by data (§8 Q4).
- `PREFAB_PARTICLE` uses `localOffset` (15) and `localPosition` (2) for what reads as the same role; the model kinds use
  only `localPosition`. Whether the two are synonyms is §8 Q4.

One commented-out pair (`//speed = ...`) occurs in the corpus; per `01` §2.2 it is not data and is not counted.

### 2.4 Control curves **[C for form, H for the driving input]**

A key that **repeats** inside one effect node, or that carries two numbers, is a curve: each occurrence is one keyframe
`x y`. Curve keys: `emission`, `speed`, `energy` (particle kinds), `volume`, `pitch` (audio kinds).

- **246** curves. Arity: every keyframe has exactly **2** fields (no 4-field tangent form, contrast `01` §6).
- Points per curve: 2 in **164**, 3 in **42**, 4 in **38**, 5 in **2**.
- First field **strictly increasing** in **246 of 246**; **0** curves with a duplicate `x`.
- First-field domain: **[0, 1]** for every curve key in every kind (min 0.0, max 1.0, all 12 kind/key combinations).
- A single-number `volume`/`pitch` (43 + 71 in `AUDIO`, 14 `pitch` in `AUDIO_LOOP`) is a **constant**, not a one-point
  curve **[P]** — it never co-occurs with a two-number form of the same key in the same node (0 of 274 nodes carrying
  `volume` or `pitch`).

Syntax relative to `01` §6: these curves are **not** `key = ...` lines inside a named curve node — the curve key itself
repeats directly inside the effect node. Fields are space-separated, the same as `01` §6. The interpolation (linear, or
the Hermite form with inferred tangents `01` §6 describes) is not determinable from these files (§8 Q3).

**What drives `x` is not in the data.** Every domain is exactly 0..1, which says the input is a normalised quantity. The
group names suggest which: `running`, `power_*`, `running_thrust` read as throttle/thrust fraction; `running_dry`/`_wet`
(afterburning jet) as a mode-weighted throttle; the RCS parts' `running` (`ModuleRCSFX` names it via
`runningEffectName`) as thruster output. This is `[H]` and belongs to observation (§8 Q1). No curve key names
atmospheric pressure, airspeed, or any other input; there is no per-effect input selector key anywhere in the 291 nodes.

### 2.5 Binding groups to modules **[C for the census]**

Module keys whose value is a group name (`*EffectName`, and `fx*` keys with a string value):

| Module | Keys (occurrences) |
|---|---|
| `ModuleEnginesFX` | `runningEffectName` 14, `powerEffectName` 10, `spoolEffectName` 7, `engageEffectName` 6, `disengageEffectName` 6, `flameoutEffectName` 6 |
| `ModuleRCSFX` | `runningEffectName` 10 |
| `ModuleAnimationGroup` | `deployEffectName` 9, `retractEffectName` 9, `activeEffectName` 3 |
| `ModuleWheelDeployment` | `fxDeploy`, `fxDeployed`, `fxRetract`, `fxRetracted` — 8 each (values `deploy`, `deployed`, `retract`, `retracted`) |
| `ModuleGroundPart` | `fxGroupDeploy` 1 (`deploy`) |
| `ModuleEngines` | `runningEffectName` 1, `directThrottleEffectName` 1 |

Of the 80 `*EffectName` values on parts that have `EFFECTS`, **80 of 80** name a group on the same part. Per part and
group, **107 of 211** groups are named by some module key or legacy value on their part; **104** are not (the largest
unnamed: `engage` 18, `flameout` 13, the EVA groups `golf`/`banana*` 8 each, `running` 5, `disengage` 5). How those 104
get triggered is §8 Q2.

**Dangling references (recorded, not errors in the parse):** `solidBoosterS2-33.cfg` carries
`runningEffectName = powersmoke` and `directThrottleEffectName = powerflame` on a `ModuleEngines` module, but the part has
**no `EFFECTS` node** — the two names resolve to nothing (2 of 82 effect-name keys). The part declares its visuals the
legacy way (§4).

**Not effect references (negative result):** the key `ExperienceEffect` (`ModuleResourceConverter` 8,
`ModuleResourceHarvester` 2, `ModuleAsteroidDrill` 2, `ModuleCometDrill` 2) matches the naming pattern but its values
(`ConverterSkill`, `DrillSkill`) name crew-skill effects, never a group; none of those parts has `EFFECTS`. A loader must
not resolve it against `EFFECTS`.

---

## 3. Asset references

### 3.1 `modelName` → `.mu` under `GameData` **[C]**

`modelName` (`MODEL_MULTI_PARTICLE` 29, `MODEL_PARTICLE` 1) is a `GameData`-relative path **without extension**.
**30 of 30** occurrences (15 distinct values, all under `Squad/FX/`) resolve to an existing `.mu` file by appending `.mu`.
No other extension shares any of these stems. `Squad/FX` holds 18 `.mu` files; 3 are never referenced by any `.cfg`
(`diamondBlue`, `exhaustFlames_blue`, `shockExhaust_blue`).

### 3.2 `clip` → `.wav` under `GameData`, or an `AudioClip` in the player files **[C]**

223 `clip` values (55 distinct) fall in three forms:

| Form | Occurrences (distinct) | Resolution |
|---|---|---|
| path, no extension (`Squad/Sounds/elev_start`, `SquadExpansion/Serenity/Sounds/...`) | 110 (39) | `GameData/<value>.wav` — 39 of 39 exist |
| path **with** `.wav` (`Squad/Sounds/fireworks_whistle.wav`, ...) | 16 (7) | `GameData/<value>` — 7 of 7 exist |
| bare name (`sound_explosion_low`, `sound_vent_soft`, ...) | 97 (9) | `AudioClip` object of that name in `KSP_x64_Data` — 9 of 9 exist |

So both forms of path (with and without the extension) occur and both resolve; a loader must strip a trailing `.wav`
before stem lookup. The bare names resolve as `AudioClip` `m_Name` (class 83, `08` §2.2): `sound_IonEngine` in
`resources.assets`, the other eight in `sharedassets0.assets` (`assetprobe <KSP_x64_Data> names 83 sound_`).

**Ambiguity, recorded:** four bare-name clips also exist as `GameData/Squad/Sounds/<name>.wav`
(`sound_rocket_mini`, `sound_rocket_spurts`, and — for the legacy keys of §4 — `sound_decoupler_fire`,
`sound_click_tick`). A bare name never carries a path in the corpus, so the `GameData` file is not reachable by the
path rule; which copy the original plays is §8 Q5. Every bare name resolves in the player files regardless.

> **Correction (2026-11-02, `analysis-tools/audioref.py`).** The paragraph above counted four collisions. That was
> the count of *config-referenced* names, reached from the config side, and it never listed the loose side. A full
> cross-reference of the 187 embedded `AudioClip` records against the 86 loose `GameData` audio files finds
> **16 names that exist both ways** (`audioref.py <GameData> --audiores <audiores list>`, the lines marked "also embedded"):
> the four above, plus twelve named by no config (among them `sound_click_latch`, `sound_click_tock`,
> `sound_tab_extend`, `sound_ambience_nature`, `sound_explosion_debris1`). Of the 16, **4** are config-referenced
> (`sound_rocket_mini`, `sound_rocket_spurts`, `sound_decoupler_fire`, `sound_click_tick`), so the §8 Q5 question stays
> open for those four and is moot for the rest. Reasoning that failed: a collision count taken from one side of a
> join misses the names only the other side holds.
>
> Also (2026-11-02): the config-referenced bare names resolve to **15 distinct embedded names over 16 records**
> (`sound_vent_large` is named by two records), because the legacy `sound_<clip>` keys of §4 name embedded clips too.
> The `effectscensus.py` §E count that reported the `.wav`-suffixed form as `not-in-GameData` was a stem-lookup bug
> (the suffix was not stripped); fixed 2026-11-02. Its output now matches the table above: 126 clip references to
> `GameData` files and 97 to embedded clips. `analysis-tools/effectscensus-output.txt` predates that fix and still shows
> the old split (110 / 113).

### 3.3 `prefabName` → root `GameObject` in `resources.assets` **[C]**

`prefabName` (38 occurrences, 6 distinct) is a **bare object name** with no path; **0 of 6** exist as any file in
`GameData`. All **6 of 6** are root `GameObject`s (no parent transform) in `KSP_x64_Data/resources.assets`, each found
**exactly once** across all player files (`assetprobe <KSP_x64_Data> fxprefabs <names>`; the substring search
`findgo fx_` confirms no second root of the same name elsewhere). The legacy `fx_*` keys (§4) use the same namespace:
their 21 distinct prefab names resolve the same way, **21 of 21**, and together with `prefabName` the set is **25**
distinct names (two overlap: `fx_exhaustFlame_blue_small`, `fx_smokeTrail_light`), **25 of 25 found, 0 duplicated**.

`resources.assets` also holds root `fx_*` prefabs no part config references (`fx_exhaustLight_yellow`, `fx_gasJet_white`,
`fx_gasJet_tiny`, `fx_reentryTrail`, `fx_exhaustFlare_yellow`, `fx_exhaustFlame_yellow_small`, `fx_waterSurface`,
`fx_splashdown`, `fx_splashdownLarge`) — used, presumably, by non-part systems; out of scope here.

### 3.4 Unresolved references

None among asset references. The only unresolved names in the effect system are the two dangling group names of §2.5
(`powersmoke`, `powerflame`), which are module→group references, not asset references.

---

## 4. Legacy declarations — `fx_*` and `sound_*` keys on `PART` **[C for syntax]**

**97 of 565** parts carry at least one such key, in 97 files.

### 4.1 `fx_<prefab> = x, y, z, dx, dy, dz, <group>[, <flag>]`

**162** keys, **21** distinct suffixes. The key **suffix after `fx_` is not the prefab name — the whole key is**
(`fx_gasBurst_white` names the root `GameObject` `fx_gasBurst_white`, §3.3). Value fields, comma-separated:

- **7 fields** in **158 of 162**, **8 fields** in **4 of 162** (the extra field is `true` in all 4, all on one part,
  `liquidEngineMainsail_v2.cfg`: two mirrored anchor pairs, group `running`).
- Fields 1–3: a position in the part frame; fields 4–6: a direction. Direction is a unit axis in every occurrence
  (`(0,1,0)`, `(0,0,1)`, `(-1,0,0)`, `(1,0,0)`, `(0,0,0)` — the last only on the two drain-valve keys).
- Field 7: a group name, from `running` (the majority), `flameout`, `decouple`, `deploy`, `activate`, `gasDraining`,
  `particlesDraining` (full distribution in the census output §F).

`18` §10.5 already used these anchors as an orientation oracle (`fx_*` exhaust on −Y in 102 of 108).
`fx_exhaustLight_blue` (22 keys) is a `Light` prefab, not particles (§5.2); its anchors commonly carry direction
`(0,0,1)` where the flame at the same position carries `(0,1,0)`. Whether a light's direction is used at all is not
settled by data.

### 4.2 `sound_<clip> = <group>`

**208** keys, **11** distinct clip suffixes. Here too **the whole key is the clip name**: `sound_vent_soft` names the
`AudioClip` `sound_vent_soft`. **11 of 11** resolve as `AudioClip` objects in `sharedassets0.assets` (§3.2).
Values are a single group name, from 9: `decouple` 39, `engage` 34, `disengage` 34, `running` 34, `flameout` 32,
`deploy` 13, `placementNotAllowed` 8, `weldingLaser` 8, `activate` 6.

### 4.3 Which engines use which style **[C]**

Over parts with an engine or RCS module:

| Module | Style | Parts |
|---|---|---|
| `ModuleEngines` | legacy only | 31 |
| `ModuleEngines` | `EFFECTS` + legacy | 2 |
| `ModuleEnginesFX` | `EFFECTS` only | 24 |
| `ModuleEnginesFX` | `EFFECTS` + legacy | 1 |
| `ModuleRCSFX` | `EFFECTS` only | 10 |

**The split is clean:** no `ModuleEnginesFX` part is legacy-only, and every legacy-only engine uses `ModuleEngines`.
12 of 97 legacy parts also have `EFFECTS`. On `ModuleEngines`, the module key `fxOffset = 0, 0, z` (33 occurrences; 21
more on `ModuleEnginesFX`) is a third, per-module positional key; its role is §8 Q4.

Other `fx`-prefixed module keys, for completeness: `ModuleSurfaceFX.fxMax` (45, numeric — a scale, not a reference),
`ModuleScienceExperiment.FxModules` (3, value `0` — a module index, not a group).

---

## 5. What the referenced assets are made of

### 5.1 The `.mu` particle models **[C for the census, P for the shader of 10]**

All 18 `Squad/FX/*.mu` (547–640 bytes each) consume exactly under `muprobe walk` (**36 of 36** spans). Each is one
object carrying a particle-emitter chunk (`02` §5 tag 31) and one material with one texture.

- **Shader:** 8 files use the named form `KSP/Particles/Additive` (`02` §7.1); the other **10 of 10** use old-format
  shader **index 15** (checked byte-wise: the `uint32` after the material name is 15 in every one), which `02` §7.2 maps
  to `KSP/Particles/Additive` at `[P, strong]`. That name is among the 243 player-file shaders (`27` §1.1).
- **Textures:** 9 distinct stems (`plasma2`, `Monoprop`, `FlameBlueOrange`, `FlameRed`, `FlamePurple`, `DiamondBlue`,
  `shockDiamond2`, `rocketplume2`, `smokepuff1`), referenced as `.tga` or `.mbm` fossils; every one resolves by stem
  (`03` §3) to a `.dds` in `GameData/Squad/FX` — **9 of 9**.

### 5.2 The prefabs **[C]**

The 25 referenced prefabs (§3.3) by component set:

| Components on the root | Prefabs |
|---|---|
| `Transform`, `ParticleSystem`, `ParticleSystemRenderer` | 10 |
| … + two `MonoBehaviour` | 8 |
| … + one `MonoBehaviour` | 3 |
| `Transform`, `Light` | 1 (`fx_exhaustLight_blue`) |
| `Transform` only (children carry the content) | 3 (`fx_anchorGround_dustRocks`, `fx_drainValve`, `fx_drainValve_solid`) |

These are the target engine's current particle system (class 198) — **not** the `.mu` format's emitter chunk. A loader
that only reads `.mu` particle chunks cannot render the 38 `PREFAB_PARTICLE` nodes or the 162 `fx_*` keys.
The three `Transform`-only prefabs each have two children (`findgo`); this pass did not follow them, so their
materials are **unresolved by this pass, not missing** (§8 Q6).

Materials, via `ParticleSystemRenderer.m_Materials` (the `Renderer` base layout of `assetprobe/Renderer.cs`):
**42** slots over **21** renderers — **27** resolve to a `Material`, **15** are null (the second slot; reading:
the trail material, unused) — 0 unresolved. Textures (`_MainTex`, all in `resources.assets` except one):
`expl_005` 12, `smoke` 7, `rocketplume2` 5, `cloud4` 2, `Default-Particle` 1 (`sharedassets0.assets`).

### 5.3 Shaders of the prefabs — four outside the 243 **[C]**

| Shader reference | Materials | In `27` §1.1's 243? |
|---|---|---|
| `resources.assets` pathId 249 = `KSP/Particles/Additive (Soft)` (name via `shaderprobe oracle`) | 6 | **yes** |
| `unity_builtin_extra` pathId 200 | 13 | **no** |
| `unity_builtin_extra` pathId 203 | 6 | **no** |
| `unity_builtin_extra` pathId 202 | 1 | **no** |
| `unity_builtin_extra` pathId 207 | 1 | **no** |

**21 of 27** prefab materials use a shader from the original engine's built-in resources, which `27` §3.5 already noted
are referenced 219 times from the 243 and whose path IDs mean nothing to another engine version. Their names cannot be
read from the player files (the built-in file is not one of the seven). Background knowledge of the engine's public
built-in set says these are the legacy particle shaders (additive, alpha-blended, …) **[H]**; a renderer will have to
supply equivalents chosen by material name and observed look (§8 Q7). This is a **named gap**, not an unresolved
reference: the target object is identified (file + pathId), only its name is outside the corpus.

---

## 6. Corpus validation

A parser written from §1–§2 and §4 consumes every effect declaration in the reference install with **zero unknown
constructs**: 69 `EFFECTS` nodes, 211 groups, 291 effect nodes of 6 kinds, every key in §2.3's table and no other,
246 curves all strictly increasing on [0, 1]; 162 `fx_*` keys (7 or 8 fields) and 208 `sound_*` keys. Every asset
reference resolves (§3). Anomalies: the two dangling group names on one part (§2.5), recorded.

---

## 7. Measurements

| Quantity | Value |
|---|---|
| `.cfg` files / `PART` nodes | 753 / 565 |
| parts with `EFFECTS` | 69 of 565 |
| groups / distinct group names | 211 / 40 |
| effect nodes (AUDIO / PREFAB_PARTICLE / MODEL_MULTI_PARTICLE / AUDIO_LOOP / AUDIO_MULTI_POOL / MODEL_PARTICLE) | 291 (204 / 38 / 29 / 14 / 5 / 1) |
| curves; strictly increasing x; x ∈ [0,1] | 246; 246; 246 |
| points per curve 2 / 3 / 4 / 5 | 164 / 42 / 38 / 2 |
| `modelName` → `.mu` | 30 of 30 (15 distinct) |
| `clip` → `.wav` in `GameData` | 126 of 126 (46 distinct; 16 occurrences / 7 distinct carry `.wav`) |
| `clip` → `AudioClip` in player files | 97 of 97 (9 distinct) |
| `prefabName` → root `GameObject` | 38 of 38 (6 distinct) |
| legacy parts / `fx_*` keys / `sound_*` keys | 97 / 162 / 208 |
| `fx_*` value fields 7 / 8 | 158 / 4 |
| `fx_*` + `prefabName` prefab names found, exactly once | 25 of 25 |
| `sound_*` key names → `AudioClip` | 11 of 11 |
| groups named by a module key or legacy value on the part | 107 of 211 |
| `*EffectName` values naming a group, parts with `EFFECTS` | 80 of 80 |
| dangling effect names | 2 (one part, no `EFFECTS`) |
| FX `.mu` spans consumed exactly | 36 of 36 |
| FX `.mu` texture stems resolved | 9 of 9 |
| prefab material slots: material / null / unresolved | 27 / 15 / 0 |
| prefab materials with shader in the 243 / in `unity_builtin_extra` | 6 / 21 |

Tooling (corpus path always an argument):

```
python  analysis-tools/effectscensus.py <GameData> --list-unresolved      # §1-§4; output: analysis-tools/effectscensus-output.txt
dotnet run --project analysis-tools/assetprobe -c Release -- <KSP_x64_Data> names 83 sound_     # §3.2 bare clips
dotnet run --project analysis-tools/assetprobe -c Release -- <KSP_x64_Data> findgo fx_          # §3.3 uniqueness
dotnet run --project analysis-tools/assetprobe -c Release -- <KSP_x64_Data> fxprefabs <names>   # §5.2-5.3; output: analysis-tools/fxprefabs-output.txt
dotnet run --project analysis-tools/shaderprobe -c Release -- <install> oracle                   # §5.3 shader name of pathId 249
dotnet run --project analysis-tools/muprobe -c Release -- <GameData>/Squad/FX walk                # §5.1
```

---

## 8. Open questions

1. **Which quantity drives each curve's x.** Data shows a normalised 0..1 input and no selector key. Group names suggest
   throttle/thrust fraction for `running`/`power*` and something else for `spool*`. *Settles by:* behavioural
   observation — e.g. hold an `EFFECTS` engine at fixed throttle steps and record audio volume / particle emission; repeat
   in vacuum vs. atmosphere to see whether pressure enters. (`11`.)
2. **How the 104 unnamed groups trigger.** `engage`/`disengage`/`flameout`/`running` appear on parts whose module does not
   name them; the EVA and fireworks groups have no naming key at all. Either consumers use fixed default names or some
   other module binds them. *Settles by:* observation (does an engine without `engageEffectName` still play `engage` on
   ignition?) — data cannot.
   > **Implementation default (plan 1552, `[P]`):** an engine part whose engine module names no group for a role plays the group of
   > that role's conventional name (`running`, `power`, `engage`, `disengage`, `flameout`) when the part has one. The stock Spark,
   > Twitch and Cub and B9's engines name none and carry exactly these; without it they were silent. The EVA and fireworks groups stay unplayed.
   > **Data side closed 2026-11-03 (`observations/OBS-2026-11-03-embedded-audio-clip-bindings.md` §3.4) — negative.** No
   > serialized record in the 39 player files names a group: `running`, `disengage` and `bananaOne` occur in no player file;
   > `engage` occurs only inside the clip key `sounds/sound_click_engage`; `flameout` only in the prefab names
   > `fx_exhaustSparks_flameout[_2]` and one UI string. Part modules are configured from `.cfg`, so no prefab could carry a
   > default effect name. Also: no `AudioSource` exists on any EVA or docking-port object (85 sources in the corpus, owners
   > listed in that record). Still observation: `QUEUE.md` Q-29-unnamed-groups and Q-29-clips.
   > **Partly answered by data, 2026-11-02 (`analysis-tools/audioref.py`, `analysis-tools/effectscensus.py` §G–§H).**
   > - **[C] The 104 unnamed groups reproduce:** `effectscensus.py` §H gives 107 named + 104 unnamed = 211 groups.
   > - **[C] No config names a clip for the EVA jetpack, footsteps or docking.** The jetpack part config
   >   (`Squad/Parts/Cargo/Jetpack/Jetpack.cfg`) has no `EFFECTS`, audio or `fx_` key. The EVA module keys carry no sound
   >   key. The 13 configs that contain a `ModuleDockingNode` have 0 `sound`/`clip`/`EFFECTS` keys. The only sound keys on
   >   EVA parts are `sound_click_tick = placementNotAllowed` and `sound_welding_attachment = weldingLaser`. These checks
   >   were grep over the configs; `audioref.py` does not test these keys.
   > - **[C] Clip inventory.** Config: **66** distinct `clip`/`sound_` names over **435** references. Embedded: **187**
   >   `AudioClip` records, **185** distinct names; **16** records (15 names) are config-referenced and **170** names
   >   (171 records) are named by no config. Loose: **86** files (85 `.wav`, 1 `.ogg`); **55** referenced by basename,
   >   **31** not.
   > - **[P] No footstep clip by name.** 0 of 185 embedded and 0 of 86 loose names contain `step`, `foot` or `walk`. A
   >   clip named otherwise is not excluded by this.
   > - **[H] Candidates, unverified in play:** jetpack thrust loop `THRUSTER Weak (loop mono)` (`sharedassets9`, PCM16 mono
   >   44.1 kHz, 1.465 s), `WHOOSH Quick (mono)` (0.279 s) and `WHOOSH Short 02 (mono)` (0.248 s) (`sharedassets6`); docking
   >   latch `sound_click_latch` (embedded PCM16 stereo 48 kHz, 0.100 s; the loose `.wav` has the same length); undock
   >   `sound_release_quick` (Vorbis mono 11 kHz, 6.165 s); `sound_click_engage` (2.142 s); collar motor `sound_servomotor`
   >   (loose only, mono 44.1 kHz, 2.271 s).
   > - **Which clip plays when** (jetpack start, loop and stop; footsteps; docking contact and latch) is not settled by
   >   any config. It needs an in-game recording (`11`), and is pending.
3. **Curve interpolation.** Linear vs. Hermite with inferred tangents (`01` §6). All keyframes are 2-field. *Settles by:*
   observation of a 3+-point curve at intermediate inputs, or a design decision (the difference is small on 2-point
   curves, which are 164 of 246).
4. **Meaning of `localRotation` (3 vs. 4 numbers), `localOffset` vs. `localPosition`, `fxOffset`, `energy`, `speed`, and
   the legacy 8th field `true`.** Arity is fixed by data; semantics are not. *Settles by:* observation, or a design
   decision for an independent renderer.
5. **Which copy plays for a bare clip name that also exists as a `GameData` `.wav`** (4 names, §3.2). *Settles by:*
   comparing the two clips' bytes/lengths (data — if identical, moot) and then observation.
   > **Partly answered 2026-10-16 (plan 315, `AudioTests.InstallClipsDecodeToTheirDeclaredShape`).** The lengths are measured and the two copies are *not* the same clip for the two
   > engine loops: `sound_rocket_mini` is 2.557 s at 48 kHz loose and 7.500 s at 44.1 kHz embedded (PCM16); `sound_rocket_spurts` is 4.564 s (32-bit float) loose and
   > 9.250 s embedded (Vorbis). The other two names are moot: `sound_decoupler_fire` is the same clip loose and embedded (84,860 frames each, **max sample difference 0**, which also checks the PCM16 bank decode against an independent copy), and `sound_click_tick` has the same length (0.031 s). Which copy the original plays for the two engine loops is still observation. Periapsis reads a path-form `clip` as the loose file and a bare name as the
   > embedded clip, which is the only reading the data allows; plan 399 decodes the embedded Vorbis clips (`docs/08` section 2.2.9), so the plan 315 stand-ins (`InstallAudioLoader.Standins`) are gone and the embedded `sound_rocket_hard` and `sound_rocket_spurts` play as themselves.
6. **Contents of the three `Transform`-only prefabs' children** (§5.2). *Settles by:* data — extend `fxprefabs` to walk
   child transforms (layout already validated, `14` §7.5/§7.16).
7. **Names and behaviour of the four `unity_builtin_extra` particle shaders** (§5.3). Not in the corpus. *Settles by:* a
   design decision (choose equivalents) checked against observation of the original's look.
8. **The `ParticleSystem` (class 198) object layout** — emission rates, lifetimes, colour gradients — is not decoded here;
   sizes vary (7,348–7,684 bytes). *Settles by:* data, using the public type tree as a starting hypothesis and the corpus as
   oracle, as `14` §7 did for other engine classes.
