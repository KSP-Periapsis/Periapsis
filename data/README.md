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

```text
CraftDocument.Parse(text | ConfigFile)
  → HeaderPairs, Parts
GetPartName(partValue)   // strip trailing _digits heuristic
BuildLinkGroups()        // index → ordered link tokens
ToConfigFile() / ToConfigString()  // structural emission via ConfigWriter
```

**Supported:** read structure, preserve empty values and duplicate `link`/`attN`, optional write-back.  
**Not supported:** editor UI, attachment snapping, symmetry, spawning flight vessels, running modules.

No game install required for unit tests (string fixtures only).

## Other

- `Texture/` — stem resolve / validation  
- `Model/` — `.mu` structural reader  
