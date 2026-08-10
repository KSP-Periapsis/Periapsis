# Periapsis.Data

Clean-room **format loaders** (config container, textures, `.mu`). No engine types. No sim maths.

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

## Other

- `Texture/` — stem resolve / validation  
- `Model/` — `.mu` structural reader + mesh extract  
