# Periapsis.Data

Clean-room **format loaders** (config container, textures, `.mu`). No engine types. No sim maths.

## Content roots (U1)

`Content/` — engine-agnostic **content root** service (no Unity references). Policy: ADR-015 / `docs/plans/old-UNITY.md`.

| Type | Role |
|---|---|
| `ContentRootSettings` | Optional install path + schema version; mode = demo-only or install+demo |
| `ContentRootResolver` | Resolve committed `content/` (walk-up); compose roots |
| `InstallValidator` | Read-only structure check (`GameData` present) |
| `ContentRootSettingsStore` | Load/save user settings JSON |

**Read-in-place:** the reference install is **read-only**. This API has no write, copy, or extract helpers into the install.

**Settings file (user-local, not in git):**

| OS | Default path |
|---|---|
| Windows | `%AppData%\Periapsis\content-root.json` |
| Other | `Environment.SpecialFolder.ApplicationData` / `Periapsis/content-root.json` |

Override: env `PERIAPSIS_CONTENT_ROOT_SETTINGS`, or Headless `--settings-path`. Missing file → demo-only.

**Schema (JSON):** `{ "schemaVersion": 1, "installPath": "<optional absolute path>" }`

**Validation:** path exists, is a directory, contains a `GameData` child (empty dir OK this phase). On case-insensitive FS (Windows), casing of `GameData` follows OS rules; on case-sensitive FS prefer exact `GameData`.

**Headless flags:**

```text
dotnet run --project tools/Headless -- --print-content-roots --steps 0
dotnet run --project tools/Headless -- --demo-only --steps 2 --dt 1
dotnet run --project tools/Headless -- --install "C:\path\to\reference-install" --steps 1
dotnet run --project tools/Headless -- --clear-install-settings
```

| Flag | Meaning |
|---|---|
| `--install PATH` | Use install for this run; **saves** path to settings by default |
| `--demo-only` | Ignore saved install for this run |
| `--print-content-roots` | stderr: demo path, install or `(none)`, validation |
| `--clear-install-settings` | Delete saved path |
| `--settings-path PATH` | Override settings file (tests / power users) |

Stock PART/mesh load from install is **U4**, not this module.

## Config

`Config/` — shared parser/writer for `.cfg` / `.craft` / `.sfs` / `.loadmeta` (docs/01).

## Craft (structure only)

`Craft/` — minimal **`.craft` document model** on top of the config tree:

| Type | Role |
|---|---|
| `CraftDocument` | File-scope header pairs + ordered `PART` list |
| `CraftPart` | `part` id, pairs, opaque child nodes, `link` / `attN` lists |
| `CraftMassEstimate` | dry-mass sum; `EstimateWetMass` (+ RESOURCE × density) |
| `CraftCorpus` | walk/parse `*.craft` for CLI reporting |

```text
CraftDocument.Parse(text | ConfigFile)
GetPartName / BuildLinkGroups / ToConfigString
CraftMassEstimate.EstimateDryMass(craft, catalogue)
```

## Part catalogue

`Parts/` — GameData-style `PART { name = …; mass = … }` definitions:

| Type | Role |
|---|---|
| `PartDefinition` | name, optional mass/title/category, full node |
| `PartCatalogue` | FromText / FromConfigFile / FromDirectory (isolates cfg errors) |
| `AttachmentNode` | `node_stack_*` / `node_attach`: pos(3)+dir(3)+optional size |

Missing `name` → skip (not an error). Titles like `#autoLOC_…` kept raw.  
`PartDefinition.GetAttachmentNodes()` parses §7.1 fields (whitespace after commas OK).

**Not supported:** editor UI, attachment snapping, localization expand, flight spawn.

### Install CLI

```text
dotnet run --project tools/Validate -- --root "<install>" --mode craft
dotnet run --project tools/Validate -- --root "<install>" --mode parts
```

Flight-save **VESSEL** extract lives in `sim/Save` (needs `OrbitConfigMap`); this package remains structure-only for craft/cfg.

## Config patches (Periapsis-owned)

`Patch/` — minimal in-memory patch apply (**not** ModuleManager):

```text
@PATCH
{
	id = example
	needsMod = SomeMod          // optional: all required (AND)
	// needsMod = ModA,ModB     // comma-list also accepted
	// needsMod = OtherMod      // repeated keys: all required
	forbidsMod = StockLikePack  // optional: skip if any listed mod is present
	// forbidsMod = A,B         // same comma / repeated-key rules as needsMod
	EDIT
	{
		selectName = PART
		whereKey = name
		whereValue = testPod
		op = set          // set | insertPair | deletePair | deleteNode
		key = mass
		value = 1.25
	}
}
```

- `PatchEngine.Apply(baseTree, patchTexts, presentMods?)` → deep-copied tree + warnings + skipped.  
- Select: depth-first nodes named `selectName`; optional `whereKey`/`whereValue`.  
- Zero matches → warning, no throw.  
- Non-destructive (input tree unchanged).  
- **`needsMod`:** every listed mod must be in `presentMods` (ordinal). Missing any → skip whole patch.  
- **`forbidsMod`:** if any listed mod is in `presentMods` → skip whole patch.  
- **Both:** all needs present **and** no forbid present; else skip.  
- Default / null / empty `presentMods`: `needsMod` patches **skip** (safe); `forbidsMod`-only patches **apply** (nothing present to forbid). Ungated patches always apply.

## Localization

`Localization/` — dictionary load + positional format (docs/01 §4.4–§4.5, docs/10 §1.7):

```text
LocalizationDictionary.Load(text)
TryLookup(lang, key) → found? value : key fallback
Format(template, args…)   // <<1>> = args[0]; leave <<g:…>> unchanged
Resolve(lang, valueOrAutoLoc, args…)
```

- Language nodes may be `en-us` (hyphens). Keys may start with `#`.
- On load: expand `\n`, `\t`, `\"`, `\\`, `\uXXXX`.
- Missing key: `TryLookup` → false + key string; `Lookup` → null.
- **No** Lingoona / gender grammar evaluation.

No game install required for unit tests (string / temp-dir fixtures only).

## Model extract (neutral DTOs)

`Model/MuMeshExtractor` + `ModelExtract` — mesh positions/normals/UVs/indices and materials from `.mu` (docs/02). No Unity types.

```text
MuMeshExtractor.Extract(path|bytes) → ModelExtract
MuMeshExtractor.ParseMeshPayload(reader)  // fixture-friendly
ModelExtract.ResolveTextures(modelDirectory)
```

Bone-weight channels (sub-tag 20) are skipped (not stored). Structural `MuReader` remains the byte-exact corpus path.

## Scene extraction (real stock body data)

`Scene/` — reads Unity `SerializedFile`s directly out of `KSP_x64_Data/*.assets` (per the workshop's
`format-docs/14-planetary-scene-data.md` spec) to pull real per-body data out of a reference install, not
synthetic fixtures:

- `CelestialBodyReader` — real stock `CelestialBody` fields (radius, surface gravity, name, orbital elements).
- Real `Texture2D` pixel extraction, including block-compressed formats (`BlockDecoders`).
- Per-body elevation/colour/index map extraction (the `format-docs` §7.13 map-asset format).
- Mitchell-Netravali bicubic resampling of extracted elevation maps (`docs/plans/008`).
- A stock-catalogue-to-Periapsis-`BODY`-cfg generator, bridging real extracted data into the same config
  shape `sim/Config/BodyCatalogueConfig` already consumes.

No game data is committed — this reads a user-supplied reference install path at runtime, same as every
other loader in this package.

## Geometry

`Geometry/` — `Quadsphere.cs`: an engine-agnostic mesh generator (positions/normals/UVs/indices only, no
Unity types) producing the subdivided-cube-sphere mesh that `unity/…/QuadsphereMeshBuilder.cs` uploads and
regenerates live when subdivision/exaggeration settings change. This is the backbone of the real-terrain
feature described in `docs/plans/006`/`008`/`009`.

## Other

- `Texture/` — stem resolve / validation  
- `Model/` — `.mu` structural reader + mesh extract  
- `Cache/` — engine-agnostic derived-cache manifest/hashing (`CacheManager`, `CacheManifest`,
  `ICachePathProvider`) for imported meshes/textures
