# Moddability — Requirements (Phase 4)

**Status:** requirements skeleton for plan §5 / milestone M6. ~~No plugin host or patcher
implementation is present.~~ *(Correction, 2026-10-02: a config patcher now exists — `data/Patch/PatchEngine.cs`,
`PatchDocument.cs`; there is still no plugin host.)* Decisions that are already settled (ADR-006, ADR-007, Apache-2.0) are
restated; open choices (especially ADR-011 runtime) are framed with options, not silently picked.
**Derived from:** architecture ADRs (`07`), config container facts (`01`), project licence intent
(plan §1.2), and the *player-visible* shape of the existing mod ecosystem (content folders + text
patches + optional code). **Not** derived from any particular patcher or plugin framework’s source.
**Deliberately not consulted:** decompiled original game code; source of third-party patchers or
plugin loaders. Compatibility is with *content shapes* and *author workflows*, not with binary
assemblies (ADR-007).

---

## 0. Goals and non-goals

### Goals

1. **Content as data** — parts, bodies, resources, agencies, contracts-shaped text, etc. loadable from
   user `GameData` without recompiling Periapsis.
2. **Non-destructive patching** — mods can adjust stock or other mods’ text trees without forking whole
   files.
3. **Versioned code plugins** — optional compiled (or scripted) extensions behind a stable API.
4. **Discoverability** — clear load order, clear failure messages, no silent half-loads when a mod is
   broken.
5. **Licence-safe ecosystem** — Apache-2.0 engine; mods choose their own licence; no Lingoona or other
   commercial runtime forced on modders.
6. **Best-effort portability of existing *content* mods** — same `GameData` layout and file formats so
   that parts, configs, models, and textures authored for the reference install often load with little
   or no change; patch ports should be mechanical where possible (see §0.1). *Not* a promise that every
   Steam Workshop folder works unchanged on day one.

### Non-goals

| Non-goal | Why |
|---|---|
| **Binary** compatibility with original-game plugins / injectors | ADR-007; provenance + architecture |
| Guaranteed full load of every existing mod pack | Many mods mix data + plugins + assumptions about original systems |
| Reimplementing any specific third-party patcher byte-for-byte as a legal/maintenance goal | Own design first; optional *text* dialect shims later if clean-room-specifiable (`12` M5) |
| Arbitrary runtime IL weave / method replace as the primary extension model | Fragile; fights AOT; not required if API is designed |
| Shipping or depending on copyrighted stock content | Player-supplied install only |

### 0.1 Compatibility ladder (what “great if possible” means)

Existing mods are **not** expected to be fully compatible. Where effort is low and provenance-safe,
we still optimise for reuse. Rough ladder:

| Layer | Typical mod content | Periapsis stance |
|---|---|---|
| **A. Assets + simple cfgs** | `.mu`, DDS/PNG, `PART` with stock-like modules | **Target: often works** if paths and keys match `01`–`03`; unknown module names degrade gracefully (skip module + warn, part still listed if possible) |
| **B. Text patches** | Rebalance / part edits via patch files | **Target: portable intent** via Periapsis patch language; optional later importer for popular *text* dialects if specified without copying implementations |
| **C. New modules (data only)** | `MODULE { name = Something }` with no DLL | Works only if Periapsis implements that module behaviour or maps the name; otherwise warn + ignore module |
| **D. Plugin DLLs / Harmony / reflection** | Code against original assemblies | **Will not load.** Authors rewrite against Periapsis.Api (ADR-007) |
| **E. Total conversions / custom planets** | Bodies, careers, deep hooks | Needs Periapsis body schema + systems; stock body extract (`09` Q1) helps but packs still port |

**Player-facing message:** *Periapsis uses the same content file family as the reference install. Many
part and texture mods can be tried as-is. Code plugins and anything that patches the original program
need a dedicated port. Full Workshop compatibility is not a release criterion.*

**Engineering bias when two designs are equal:** prefer the one that loads more layer-A/B content
unchanged (e.g. keep stock key names, `GameData` roots, shader name literals, `flowMode` tokens).

---

## 1. I/O boundary — how a mod enters the process

### 1.1 Layout on disk **[C — matches reference install convention]**

```
<reference-install>/
  GameData/
    Squad/                 # stock (player-owned)
    <ModRoot>/             # one folder per mod (convention)
      <ModRoot>.version    # optional metadata [P]
      ... *.cfg, models, textures ...
```

- Periapsis takes the **install root** (or `GameData` path) as a user setting — never hardcoded
  (`CONTRIBUTING.md`).
- Everything under `GameData/**` that the format loaders understand is eligible content.
- Mods are **directories** (and their trees), not a private package format in v1. Optional later:
  zip/pack with the same internal layout.

### 1.2 Load pipeline (abstract)

```
enumerate GameData
    → read all config-container files (01)
    → apply patch pass (this document §2)
    → build typed catalogues (parts, resources, …)
    → resolve models/textures (02, 03)
    → register plugins (§3)
    → sim / presentation consume catalogues
```

**Invariant:** patching runs on **string trees** (`01` abstract model) before domain typing. Domain
loaders never see unpatched stock-only trees if patches are present.

### 1.3 Mod identity metadata **[P]**

Recommended file (name finalised at implementation): JSON or config-container node carrying:

| Field | Purpose |
|---|---|
| `id` | stable string, unique among installed mods |
| `name` | display name |
| `version` | semver-like |
| `periapsis_api` | minimum plugin API level (if code present) |
| `dependencies` | other mod ids + version ranges |
| `conflicts` | hard excludes |

Absence of metadata: mod still loads as loose files; dependency sorting treats it as unordered
**[P]**.

---

## 2. Config patching

### 2.1 Why patches exist

Stock and shared content live in files players must not fork. The original ecosystem’s centre of
gravity is **patch-based** edits (plan §5). Periapsis therefore needs a first-class patch language
whose *capabilities* match that workflow, implemented independently.

### 2.2 Patch document shape **[H — design, not recovered syntax]**

Patches are config-container files (or a dedicated extension that still parses as `01`) discovered
under `GameData`. Each patch is a **directive node** describing a query + an edit.

**Required capabilities** (acceptance: can express common author intents without forking):

| Capability | Meaning |
|---|---|
| **Select** | Match nodes by name, by path, by key equality, by presence of child, by wildcard |
| **Edit values** | Set / multiply / add-to numeric or string fields on matched nodes |
| **Insert** | Add pairs or child nodes |
| **Delete** | Remove pairs or child nodes |
| **Copy / edit-copy** | Clone a node then edit the clone (for variants) |
| **Ordering** | Declare patch pass order: before/after another patch id; named passes |
| **Needs** | Apply only if another mod id is present (or absent) |
| **For** | Restrict to nodes under a path or with a given `name =` |
| **Final / once** | Optional guards against double application |

**Non-requirement for v1:** full Turing-complete scripting inside patches. If an edit cannot be
expressed, authors use a plugin (§3) or ship a full replacement node with a new `name`.

### 2.3 Application semantics **[P — must be frozen before M6 example mod]**

1. **Parse all content and all patches** into trees.
2. **Sort patches** by explicit order keys, then by path for stability.
3. **Apply sequentially** to a working copy of the content database (in memory).
4. **Log** each applied patch id and match count; **fail closed** on syntax errors in patch files
   (refuse boot with a clear report), **[P]** fail or warn on zero matches (configurable).
5. Downstream loaders see only the **patched** database.

Duplicate keys and node order follow `01` §3.4: patches that append values append to the ordered
list; patches that “set” a single-valued key replace the entire value list with one value **[P]**.

### 2.4 Interaction with write path

- Saving **crafts / games** uses `01` §12 and must not bake foreign mods’ patches into stock paths
  unexpectedly — craft files reference part `name`s after patching.
- Exporting a “merged cfg” for debugging is a tools feature, not a player save format.

### 2.5 Compatibility note for authors

Patches written for other engines’ patchers are **not** guaranteed to parse in v1. Still invest in
portability:

| v1 | Later (M5 / post-M6) |
|---|---|
| Document capability mapping (“what you used to write as X becomes Y”) | Consider a **read-only importer** for a popular text patch dialect if it can be specified from public examples without copying code |
| Keep stock **key names and node shapes** so unpatched part cfgs load | Expand module name compatibility shims where behaviour is implemented |
| Clear diagnostics when a patch file is skipped (unknown directive) | Bulk “mod doctor” tool listing which files need attention |

Provide Periapsis examples under `examples/mods/` when implementation starts.

---

## 3. Plugin API

### 3.1 What plugins are for

Anything that is not comfortably data: new vessel modules with behaviour, custom UI windows, custom
orbit tools, integration with external apps, etc.

### 3.2 Host guarantees (stability commitment)

The project publishes **API levels** integers (or semver of assembly `Periapsis.Api`).

| Promise | Detail |
|---|---|
| **Semantic versioning of the API assembly** | Breaking changes bump major; mods declare minimum |
| **Documented surface only** | `Periapsis.Api.*` is supported; `Periapsis.Internal.*` may break anytime |
| **Load isolation** | One failing plugin must not crash catalogue load of unrelated content **[P]** — unload that plugin |
| **Lifecycle** | Explicit hooks: `OnLoad`, `OnGameState`, `OnFixedSimStep` (names illustrative), dispose on unload |
| **No engine types in sim plugins** | Plugins that touch simulation use `sim` DTOs; presentation plugins may use engine types only in `unity` extension points |

Written stability commitment (to publish at M6): **“API level N remains loadable for at least one
stable series; deprecations announced one series ahead.”** Exact duration is a release-policy choice.

### 3.3 Extension points (minimum set for example mod)

| Area | Extension |
|---|---|
| Parts | Register a module type name ↔ behaviour class (data `MODULE { name = … }` binds to it) |
| Resources | Optional custom flow or generator behaviour |
| UI | Register a window / app launcher entry |
| Orbits / map | Optional predictors or annotations (read-only sim access first) |
| Events | Subscribe to stage, dock, SOI change, scene change |

v1 example mod must exercise: **one custom module + one patch + one UI affordance** (plan §5).

### 3.4 Embedded scripting (long tail)

| Option | Role |
|---|---|
| **A. None in v1** | C# plugins only |
| **B. Sandboxed script** (e.g. Lua, or C# scripting) | Data-driven behaviours without compile |
| **C. Expression subset in patches only** | Already partly covered by multiply/offset edits |

**Recommendation [P]:** A for M6; design plugin API so B can attach later without breaking A.

---

## 4. Runtime choice (ADR-011) — options

Modern Unity defaults toward **IL2CPP (AOT)**, which blocks classic “drop a DLL and reflection-inject”
workflows.

| Option | Description | Pros | Cons |
|---|---|---|---|
| **R1 — Mono / JIT player** | Prefer editor/player builds that can `Assembly.Load` mod DLLs | Familiar to C# modders; true plugins | Diverges from vendor default; platform store friction |
| **R2 — AOT + interface-only plugins** | Mods ship source or precompiled against API, linked at build, or loaded only if runtime allows | Works with IL2CPP | Weaker “drop in folder” story |
| **R3 — API without runtime codegen** | Plugins are processes/RPC or WASM sandboxes | Strong isolation | Heavier; less “C# community default” |
| **R4 — Hybrid** | Content + patches always work; code plugins require Mono build channel | Matches ADR-006 spirit | Two support matrices |

**Provisional recommendation [H]:** **R4** — never make content mods depend on JIT; ship a **Mono
modding build** (or documented JIT-capable configuration) for DLL plugins; keep IL2CPP as an optional
non-modding or content-only channel if needed for stores.

**Evidence (plan 288, 2026-10-16):** on the Godot head (.NET 8) a plugin built against `Periapsis.Api` (`api/`) loads into a collectible `AssemblyLoadContext` through `modhost/`, runs and unloads with the context collected; failing plugins are isolated; glTF, text shaders and `.pck` packs load from a mod folder at run time. The numbers, API decisions and a proposed ADR-011 text are in `docs/plans/288-godot-moddability-spike.md` (Outcome). The decision stays open until the owner accepts it.

**Decision status:** still **open** (ADR-011). Implementation of M6 example mod must pick R1 or R4
explicitly and record the ADR as accepted.

---

## 5. Content-as-data catalogue

What must be definable **without** plugins (stock parity path):

| Domain | Carrier | Spec |
|---|---|---|
| Parts / modules (data fields) | `PART`, `MODULE`, … | `01` |
| Resources | `RESOURCE_DEFINITION` | `01`, `09` |
| Models / textures | `.mu`, DDS/PNG, paths | `02`, `03` |
| Physics globals | `Physics.cfg` | `09` |
| Localization | dictionaries | `01`, `10` |
| Craft | `.craft` | `01` §10–§12 |
| Agencies, experiments, strategies | depth-0 nodes in `01` census | schemas incremental |

**Planets / bodies:** stock scalars are not in GameData text (`09` Q1). Mod bodies therefore need either:

- a **Periapsis body definition** schema (config-container) that the sim reads, and/or  
- extraction of stock bodies into that schema once Q1 is solved.

Body mods are a **first-class content target** for M4+; schema work can proceed with synthetic bodies
before stock extraction.

---

## 6. Security and safety

| Topic | Rule |
|---|---|
| Plugin code | Runs with player trust (like installing a desktop app). Document that. Optional later: hash pin, disable-all-plugins kill switch |
| Patches | Cannot execute code in v1; only tree edits |
| Paths | Resolve assets only under install / GameData; reject `..` escapes |
| Network | Plugins that want net use explicit capability flags **[H future]** |

---

## 7. Authoring workflow (acceptance story)

**Done for M6 when:**

1. A published **example mod** repository/folder contains:
   - one patch adjusting a stock part field (e.g. mass or description key);
   - one new part cfg + mesh reference (or stock mesh reuse);
   - one plugin module with a trivial behaviour (e.g. log on vessel load or custom resource drain);
   - a README for authors.
2. Clean player install + example mod → boot → part appears → behaviour runs.
3. API level and patch language version numbers appear in docs and logs.
4. ADR-011 recorded as accepted with the chosen runtime option.

---

## 8. Resiliency

| Failure | Behaviour |
|---|---|
| Patch parse error | Abort content load; list file + line |
| Patch matches nothing | Warn by default; optional strict mode |
| Missing dependency mod | Disable dependent mod; explain |
| Plugin throws in `OnLoad` | Disable plugin; continue if possible |
| Plugin API mismatch | Refuse plugin; message shows required vs host level |
| Circular patch order | Detect; abort with cycle report |

---

## 9. Ecosystem dependencies

| Dependency | Purpose |
|---|---|
| Config container `01` | Content + patches as text |
| Apache-2.0 | Engine licence; mods unrestricted by engine copyleft |
| .NET / Unity as per ADR-003/004/011 | Plugin host |
| **Not** original plugin assemblies | ADR-007 |
| **Not** commercial grammar/patch engines | Lingoona already excluded |

---

## 10. Open questions

| # | Question | Blocks | Settlement |
|---|---|---|---|
| M1 | ADR-011 runtime option (R1–R4) | DLL example mod | Product decision + spike |
| M2 | Exact patch file syntax | Patch authoring | Design RFC + fixtures (no game required) |
| M3 | Zero-match patch = warn vs error default | UX | Design |
| M4 | Body definition schema for mods | Planet packs | After/in parallel with `09` Q1 |
| M5 | Whether to accept a *subset* of foreign **text** patch syntax as convenience | Porting cost for layer-B mods | Post-M6 preferred; only if clean-room-specifiable; never DLL plugins |
| M6 | Scripting language choice | Long tail | After M6 |

---

## 11. Implementation order (no game required until integration)

1. In-memory config database + load all `GameData` trees (`01`).
2. Patch language parser + apply engine + golden fixtures under `tools/` / tests.
3. Part catalogue typing from patched trees.
4. Plugin API assembly skeleton + dummy plugin in-repo (`examples/`).
5. Runtime host decision (ADR-011) + load path.
6. Example mod end-to-end on a dev build with player install path.

---

## 12. Summary

| Mechanism | Status in this doc |
|---|---|
| Content as data | Required domains listed; body schema open |
| Patching | Capabilities fixed; concrete syntax open (M2) |
| Plugins | Stability rules + min extension points; runtime open (ADR-011) |
| Binary compat with original mods | Explicitly out |
| Example mod | Acceptance criteria for M6 |

Observation runs are **not** required to implement patch fixtures or API skeletons; they are required
only where stock *consumer* semantics (e.g. unknown-key policy) must match the reference install for
compatibility mode — see `observations/QUEUE.md`.
